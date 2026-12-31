using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Cache;
using Ms2.Formats.Model;
using Ms2.Formats.World;
using Ms2Godot.Movement;

namespace Ms2Godot.Net;

// Another player's first emotion, made ready while it stands in view (and the own player's, read through only): a town's players smile, wave and dance all the time, and
// each emotion that was the first of its kind read its sequence and its voice from the disk in the frame that began it.
public sealed partial class RemoteLayer
{
    /// <summary>The bytes of parsed sequences one body holds ready for emotions nobody has played yet (as
    /// <see cref="KfAnimation.EstimatedBytes"/> counts them; all players of a gender share the body). The emotions are taken in the order of
    /// their ids, which the ones every player has begin.</summary>
    public const long EmotionHoldBytes = 3 << 20;
    /// <summary>What a parsed sequence takes beside its file's size (<see cref="Ms2.Formats.Pack.PackSet.SizeOf"/>): 4.2 on all emotions.</summary>
    const double ParsedPerFile = 4.2;
    /// <summary>The skill ids of the emotions (main type 0xe) in both data sets.</summary>
    const uint FirstEmotion = 90200000, PastEmotions = 90300000;

    /// <summary>The emotions of one gender, job and face: listed by a worker, handed on by the main thread, read by a worker.</summary>
    sealed class EmotionAsk
    {
        public byte Gender;
        public int Job, Face;
        public bool JobSoundOff, Handed, Own;
        public ActionAnims Anims;
        public FieldAudio Audio;
        public Task Work;
        /// <summary>The voices and the sequences that are read and not kept; the worker makes it in its first step.</summary>
        public SparingReads Reads;
        /// <summary>The worker's: the sequences to hold ready, the ones to read through only, and the effect files with the voices.</summary>
        public readonly List<string> Ready = new(), Rest = new(), Files = new();
    }

    readonly Queue<EmotionAsk> emotionAsks = new();
    /// <summary>Gender (3 bits), own player (1), job code (12) and face item (32) of the players asked for already.</summary>
    readonly HashSet<long> emotionsAsked = new();
    // the worker's own, one ask at a time: what is listed for each body, what it holds, and the voices read
    readonly HashSet<string>[] emotionSeqs = { new(StringComparer.OrdinalIgnoreCase), new(StringComparer.OrdinalIgnoreCase) };
    readonly long[] emotionHeld = new long[2];
    // and the ones listed for the own player: it holds none, so another player's can still be held ready, and the rest is not read again
    readonly HashSet<string>[] emotionOwnSeqs = { new(StringComparer.OrdinalIgnoreCase), new(StringComparer.OrdinalIgnoreCase) };
    readonly HashSet<string> emotionVoices = new(StringComparer.OrdinalIgnoreCase);
    readonly byte[] emotionBuffer = GC.AllocateUninitializedArray<byte>(64 << 10);
    List<uint> emotionIds;
    bool emotionsDropped;
    /// <summary>The main thread's word to the worker: others need the drive now.</summary>
    bool emotionsHeld;
    /// <summary>What is known of the drive, and the bytes that may be read and not kept in this field (<see cref="FileCacheStart.Room"/>; -1
    /// before the first player's turn).</summary>
    FileCacheWarmer.Pace emotionPace;
    long emotionRoom = -1;

    /// <summary>Players whose emotions are not all read yet (the checks wait for them).</summary>
    public int EmotionsWaiting => emotionAsks.Count;
    /// <summary>Sequences handed to the bodies' prefetch, sequences read through only and the bytes read of the voices and of both (for checks and logs).</summary>
    public int EmotionSeqsReady, EmotionSeqsRead;
    public long EmotionVoiceBytes, EmotionBytes;

    /// <summary>
    /// The emotions a player of this gender, job and face can play, read before it plays one (main thread, at its spawn; nothing when a
    /// player like it came before). A worker lists each emotion's sequences and effect files (<see cref="ListEmotions"/>) once the field
    /// is shown and the casts are handed on (<see cref="HandEmotions"/>); the first sequences are held ready like a cast's
    /// (<see cref="ActionAnims.Prefetch"/>) up to <see cref="EmotionHoldBytes"/> a body, and the rest and all voices are read once and not
    /// kept (<see cref="ReadEmotions"/>): their first play finds the files in the system's cache. One player's at a time, so at most a
    /// sequence for the skeleton, one for the engine's poses and one other file are read at once. What is read and not kept follows the
    /// rules of the files read ahead at a load (<see cref="FileCacheStart"/>: the free memory, a slow drive, turned off), and stops between two
    /// files for a load or a new player's casts. An emotion that comes before its data plays as it does without this.
    /// </summary>
    void PrefetchEmotions(byte gender, int job, int face, ActionAnims anims, bool own = false)
    {
        if (anims == null || packs == null) return;
        if (!emotionsAsked.Add(((long)(gender & 7) << 60) | (own ? 1L << 63 : 0) | ((long)(job & 0xFFF) << 48) | (uint)face)) return;
        emotionAsks.Enqueue(new EmotionAsk { Gender = gender, Job = job, Face = face, Anims = anims, Own = own });
    }

    /// <summary>The own player's emotions, once the field has its body: its sequences and voices are read through, none is held ready.</summary>
    public void PrefetchOwnEmotions(byte gender, int job, int face, ActionAnims anims) => PrefetchEmotions(gender, job, face, anims, own: true);

    /// <summary>The step of the player who came first (main thread, once a frame): it only starts workers and hands their list on.</summary>
    void HandEmotions()
    {
        if (emotionAsks.Count == 0) return;
        // a slow drive is left to the new players' gear too; a fast one has room for both
        bool held = castAsks.Count > 0 || !Field.LoadComplete || (gearPreps.Count > 0 && emotionPace is { Slow: true });
        Volatile.Write(ref emotionsHeld, held);
        if (held) return;
        var ask = emotionAsks.Peek();
        if (ask.Work == null)
        {
            ask.Audio = FieldAudio.Instance;
            ask.JobSoundOff = GameOptions.SoundFlag.DisableJobSound;
            Start(ask, list: true);
            return;
        }
        if (!ask.Work.IsCompleted || !ask.Anims.PrefetchIdle) return;
        if (ask.Work.IsFaulted) GD.PushWarning($"emotion prefetch: {ask.Work.Exception?.InnerException?.Message}");
        if (ask.Handed || ask.Work.IsFaulted)
        {
            if (ask.Work.IsFaulted || ask.Reads.Done) emotionAsks.Dequeue();
            else if (ask.Reads.Due) Start(ask, list: false);     // it gave way
            return;
        }
        ask.Handed = true;
        if (emotionRoom < 0)
        {
            emotionRoom = FileCacheStart.Room;
            emotionPace = new(FileCacheStart.SlowDrive);
        }
        SpawnCost.Enter(SpawnCost.Part.Casts);
        try
        {
            poses?.Expect(ask.Gender, ask.Ready, "");
            EmotionSeqsReady += ask.Anims.Prefetch(ask.Ready);
        }
        finally { SpawnCost.Leave(); }
        Start(ask, list: false);
    }

    /// <summary>Of its own, so that a frame that only looks makes no closure.</summary>
    void Start(EmotionAsk ask, bool list) => ask.Work = list ? Task.Run(() => ListEmotions(ask)) : Task.Run(() => ReadEmotions(ask));

    /// <summary>The worker's part: the sequences and effect files of the face's emotions (GetAnimation 0-4: the emotion, its idle and its
    /// bores), the ones no player before had.</summary>
    void ListEmotions(EmotionAsk ask)
    {
        if (EmotionGroup(ask.Face, ask.Gender) is not { } group) return;
        var skills = Ms2.Ui.GameTables.Shared(packs, GameOptions.StringLanguage).Skills;
        if (emotionIds == null)
        {
            var ids = new List<uint>();
            foreach (uint id in skills.Skills.Ids) if (id is >= FirstEmotion and < PastEmotions) ids.Add(id);
            ids.Sort();
            emotionIds = ids;
        }
        int body = ask.Gender == 0 ? 0 : 1;
        string dir = BodyDir(ask.Gender);
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (uint id in emotionIds)
        {
            if (Volatile.Read(ref emotionsDropped)) return;
            if (EmotionRow((int)id) is not { MainType: Ms2.Ui.Skills.EmotionCast.MainTypeEmotion } row || group.Find(row.ParamStr) is not { } emotion) continue;
            foreach (var f in emotion.Effects) if (!string.IsNullOrEmpty(f) && files.Add(f)) ask.Files.Add(f);
            for (int kind = 0; kind < 5; kind++)
            {
                string seq = emotion.Animation(kind);
                if (string.IsNullOrEmpty(seq)) continue;
                if (ask.Own)
                {
                    if (!emotionSeqs[body].Contains(seq) && emotionOwnSeqs[body].Add(seq) && BodySequences.Exists(packs, dir, seq)) ask.Rest.Add(seq);
                    continue;
                }
                if (!emotionSeqs[body].Add(seq) || !BodySequences.Exists(packs, dir, seq)) continue;
                long parsed = (long)(packs.SizeOf(BodySequences.Archive, BodySequences.Entry(dir, seq)) * ParsedPerFile);
                if (emotionHeld[body] + parsed > EmotionHoldBytes) { if (!emotionOwnSeqs[body].Contains(seq)) ask.Rest.Add(seq); continue; }
                emotionHeld[body] += parsed;
                ask.Ready.Add(seq);
            }
        }
    }

    /// <summary>The worker's second part, a step of it: the voices, then the sequences past the budget, each read once as it lies in the file and let go.</summary>
    void ReadEmotions(EmotionAsk ask)
    {
        ask.Reads ??= ReadsOf(ask);
        ask.Reads.Step(EmotionsGiveWay);
    }

    bool EmotionsGiveWay() => Volatile.Read(ref emotionsDropped) || Volatile.Read(ref emotionsHeld) || !Field.LoadComplete;

    SparingReads ReadsOf(EmotionAsk ask)
    {
        long room = emotionRoom - Volatile.Read(ref EmotionBytes);
        if (room <= 0) return new(0, null, 0, emotionPace);
        var clips = ask.Audio?.EffectSoundClips(EffectTable.For(packs), ask.Files, ask.Job, ask.JobSoundOff, emotionVoices) ?? new();
        string dir = BodyDir(ask.Gender);
        return new(clips.Count + ask.Rest.Count, i =>
        {
            long n;
            if (i < clips.Count)
            {
                n = ask.Audio.ReadThrough(clips[i], emotionBuffer);
                Interlocked.Add(ref EmotionVoiceBytes, n);
            }
            else
            {
                n = packs.ReadThrough(BodySequences.Archive, BodySequences.Entry(dir, ask.Rest[i - clips.Count]), emotionBuffer);
                Interlocked.Increment(ref EmotionSeqsRead);
            }
            Interlocked.Add(ref EmotionBytes, n);
            return n;
        }, room, emotionPace);
    }

    /// <summary>The field left: the workers end after the file they are on.</summary>
    void DropEmotionPrefetch()
    {
        Volatile.Write(ref emotionsDropped, true);
        emotionAsks.Clear();
    }
}
