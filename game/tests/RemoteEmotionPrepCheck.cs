using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Movement;
using Ms2Godot.Net;
using V3 = System.Numerics.Vector3;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/remote_emotion_prep.tscn) of another player's emotions read before it plays one
/// (RemoteLayer.PrefetchEmotions), on a field stub with sound:
/// - nothing is read while the field loads, and the frame that shows the player starts nothing;
/// - after it, the first emotions' sequences are held ready within <see cref="RemoteLayer.EmotionHoldBytes"/> a body, the rest are
///   read through as they lie in the file (none is decoded), and every voice of the player's gender and job was read and none is kept;
/// - the first plays of the first emotions take their sequence from the prefetch, none reads its kf in the frame;
/// - a second player of the same gender, job and face asks for nothing; one of another job reads its voices, no sequence again;
/// - a read that runs when a field loads or casts are waiting stops, and goes on after it;
/// - MS2_FILE_CACHE=0 reads no voices, and the first sequences are held ready all the same;
/// - the own player's are read through, none held ready, and another player of its gender still gets the first ones held ready
///   and reads none of the rest again;
/// - when the field leaves, what is waiting is dropped.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class RemoteEmotionPrepCheck : Node3D
{
    const int Self = 1, First = 8;
    const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
    readonly List<string> fails = new();
    void Check(bool ok, string what) { if (!ok) fails.Add(what); }

    PackSet packs;
    FieldStub field;
    FieldAudio audio;
    RemoteLayer layer;

    static void Loaded(bool on) => typeof(Field).GetProperty(nameof(Field.LoadComplete))!.SetValue(null, on);

    public override void _Ready()
    {
        try { SetUp(); }
        catch (Exception ex) { fails.Add($"set up: {ex.GetType().Name}: {ex.Message}"); Done(); return; }
        _ = Guarded();
    }

    async System.Threading.Tasks.Task Guarded()
    {
        try { await Run(); }
        catch (Exception ex) { fails.Add($"run: {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}"); }
        Done();
    }

    void SetUp()
    {
        Settings.NativePlayerPoses = false;
        packs = PackSet.Shared(Settings.DataDir);
        field = new FieldStub(packs);
        AddChild(field);
        AddChild(new Camera3D { Current = true });
        AddChild(audio = new FieldAudio { Viewer = () => Vector3.Zero });
        if (!audio.Open(Settings.DataDir, packs)) throw new InvalidOperationException("no sound bank");
        NewLayer();
    }

    void NewLayer()
    {
        layer = new RemoteLayer(field, new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs), Self) { ItemExists = _ => true };
        layer.Tracker.Entered(Self);
        layer.Numbered = (_, _, _) => { };
        layer.OwnPosition = () => V3.Zero;
    }

    async System.Threading.Tasks.Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

    async System.Threading.Tasks.Task<bool> Until(Func<bool> done, int ms)
    {
        for (ulong end = Time.GetTicksMsec() + (ulong)ms; Time.GetTicksMsec() < end;) { if (done()) return true; await Frame(); }
        return done();
    }

    async System.Threading.Tasks.Task Enter(int id, int gender, int job)
    {
        var u = new FieldAddUser { ObjectId = id, Position = new V3(id * 300, 0, 0), User = new UserBlock { Name = "r" + id, CharacterId = 1000 + id, Gender = (byte)gender, Job = job, JobCode = job, Level = 50 } };
        u.Stats[0].Health = 100; u.Stats[2].Health = 100;
        var (items, _) = Look.StarterLook.Build(packs, gender, job, new Dictionary<string, int>(), 0);
        for (int i = 0; i < items.Count; i++) if (items[i].Uid == 0) items[i].Uid = id * 100 + i;
        u.Equips.AddRange(items);
        layer.Tracker.AddUser(new UserAddedEvent(0, u, false));
        Check(await Until(() => layer.HasUser(id), 20000), $"player {id} was not shown");
    }

    async System.Threading.Tasks.Task Run()
    {
        const int gender = 1, job = 10;
        Loaded(false);
        await Enter(10, gender, job);
        await Until(() => layer.CastsWaiting == 0, 20000);
        for (int i = 0; i < 30; i++) await Frame();
        Check(layer.EmotionsWaiting == 1 && layer.EmotionSeqsReady == 0 && layer.EmotionSeqsRead == 0 && layer.EmotionVoiceBytes == 0, "emotions were read while the field loads");

        int face = 0;
        foreach (var ask in (System.Collections.IEnumerable)typeof(RemoteLayer).GetField("emotionAsks", Any)!.GetValue(layer)!)
            face = (int)ask.GetType().GetField("Face")!.GetValue(ask)!;
        long held0 = ActionAnims.PrefetchHeldBytes;
        var decoded = new Decoded();
        PackSet.Watch = decoded;
        Loaded(true);
        Check(await Until(() => layer.EmotionsWaiting == 0, 60000), "the emotions were not read within a minute");
        PackSet.Watch = null;
        long held = ActionAnims.PrefetchHeldBytes - held0;
        int ready = layer.EmotionSeqsReady, read = layer.EmotionSeqsRead;
        long voice = layer.EmotionVoiceBytes;
        GD.Print($"remote emotion prep: {ready} sequences held ready ({held / 1024} KB), {read} read through, {voice / 1024} KB of voices");
        Check(ready > First, $"only {ready} sequences are held ready");
        Check(read > ready, $"only {read} sequences were read through");
        Check(decoded.Sequences.Count >= ready && decoded.Sequences.Count <= ready + 2, $"{decoded.Sequences.Count} sequences were decrypted and inflated for {ready} held ready");
        Check(held > 0 && held <= RemoteLayer.EmotionHoldBytes * 5 / 4, $"the ready sequences hold {held} bytes of {RemoteLayer.EmotionHoldBytes}");

        // the emotions as the player's own state looks them up
        var skills = Ms2.Ui.GameTables.Shared(packs, GameOptions.StringLanguage).Skills;
        var group = layer.EmotionGroup(face, gender);
        Check(group != null, $"no emotions for face {face}");
        if (group == null) return;
        var table = EffectTable.For(packs);
        var own = new List<(int Id, string Seq)>();
        long want = 0;
        int kept = 0, clips = 0;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (uint id in skills.Skills.Ids.Where(i => i is >= 90200000 and < 90300000).OrderBy(i => i))
        {
            if (layer.EmotionRow((int)id) is not { MainType: Ms2.Ui.Skills.EmotionCast.MainTypeEmotion } row || group.Find(row.ParamStr) is not { } e) continue;
            if (!string.IsNullOrEmpty(e.Animation(0)) && BodySequences.Exists(packs, "female", e.Animation(0))) own.Add(((int)id, e.Animation(0)));
            var paths = new List<string>();
            table.SoundEvents(e.Effects.Where(f => !string.IsNullOrEmpty(f) && files.Add(f)).ToList(), job, false, paths, seen);
            foreach (var p in paths)
                foreach (var c in audio.Library.ResolveEventClips(p) ?? [])
                {
                    if (c == null) continue;
                    clips++; want += c.PayloadBytes;
                    if ((bool)typeof(Ms2.Audio.SoundClip).GetProperty("PayloadRead", Any)!.GetValue(c)!) kept++;
                }
        }
        Check(clips > 40 && voice >= want * 9 / 10 && voice <= want, $"{voice} bytes of voices read, {want} bytes in {clips} clips");
        Check(kept == 0, $"{kept} of {clips} voices are kept in memory");

        // the first plays
        int taken0 = ActionAnims.PrefetchTaken, late0 = ActionAnims.PrefetchLate, plays = 0;
        var played = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, seq) in own.Take(First))
        {
            layer.Tracker.Events.Enqueue(new UserMovedEvent(0, 10, false, new V3(3000, 0, 0), 0, new StateSync
            {
                State = 0xb, Position = new Vector3S(3000, 0, 0), Unknown1 = 2, SyncNumber = 0x7fffffff, Flags = StateSync.Flag.Flag1, Flag1Value = id,
            }));
            if (played.Add(seq)) plays++;
            for (int i = 0; i < 5; i++) await Frame();
        }
        int taken = ActionAnims.PrefetchTaken - taken0;
        GD.Print($"remote emotion prep: {plays} first emotions, {taken} sequences taken from the prefetch");
        Check(taken >= plays && ActionAnims.PrefetchLate == late0, $"{plays} first emotions took {taken} sequences from the prefetch ({ActionAnims.PrefetchLate - late0} too late)");

        await Enter(11, gender, job);
        Check(layer.EmotionsWaiting == 0, "a second player of the same gender, job and face asked again");
        await Enter(12, gender, 50);
        Check(await Until(() => layer.EmotionsWaiting == 0, 60000), "another job's voices were not read within a minute");
        Check(layer.EmotionSeqsReady == ready && layer.EmotionSeqsRead == read, "another job's player read sequences again");
        Check(layer.EmotionVoiceBytes > voice, "another job's voices were not read");

        // the worker's step itself, begun while the field loads
        Loaded(false);
        await Enter(14, gender, 30);
        voice = layer.EmotionVoiceBytes;
        foreach (var ask in (System.Collections.IEnumerable)typeof(RemoteLayer).GetField("emotionAsks", Any)!.GetValue(layer)!)
        {
            ask.GetType().GetField("Audio")!.SetValue(ask, audio);
            foreach (var step in new[] { "ListEmotions", "ReadEmotions" }) typeof(RemoteLayer).GetMethod(step, Any)!.Invoke(layer, [ask]);
        }
        Check(layer.EmotionVoiceBytes == voice, $"{layer.EmotionVoiceBytes - voice} bytes were read on while a field loads");
        Loaded(true);
        Check(await Until(() => layer.EmotionsWaiting == 0, 60000), "the read that gave way did not end within a minute");
        Check(layer.EmotionVoiceBytes > voice, "the read that gave way did not go on");

        await Off(gender, 40);

        // the own player: a gender nobody in view has, then the other players' of that gender still get theirs held ready
        const int ownGender = 0;
        long held1 = ActionAnims.PrefetchHeldBytes, voice1 = layer.EmotionVoiceBytes;
        var session = BindOwn(ownGender, job);
        Check(layer.EmotionsWaiting == 1, "binding the own player did not ask for its emotions");
        typeof(LiveSession).GetMethod("PrefetchOwnEmotions", Any)!.Invoke(session, null);
        Check(layer.EmotionsWaiting == 1, "the own player's emotions were asked for twice");
        Check(await Until(() => layer.EmotionsWaiting == 0, 60000), "the own player's emotions were not read within a minute");
        GD.Print($"remote emotion prep: own player {layer.EmotionSeqsRead - read} sequences read through, {(layer.EmotionVoiceBytes - voice1) / 1024} KB of voices");
        Check(layer.EmotionSeqsRead - read > ready && layer.EmotionVoiceBytes > voice1, "the own player's sequences and voices were not read");
        Check(layer.EmotionSeqsReady == ready && ActionAnims.PrefetchHeldBytes == held1, "the own player's sequences are held in memory");
        int ownRead = layer.EmotionSeqsRead;
        await Enter(13, ownGender, job);
        Check(await Until(() => layer.EmotionsWaiting == 0, 60000), "the other gender's emotions were not read within a minute");
        Check(layer.EmotionSeqsReady > ready, "after the own player's, another player's sequences are not held ready");
        Check(layer.EmotionSeqsRead == ownRead, $"{layer.EmotionSeqsRead - ownRead} sequences were read through again for a player of the own player's gender");

        Loaded(false);
        await Enter(15, 0, 20);
        Check(layer.EmotionsWaiting == 1, "a player of another job asked for nothing");
        GetNode("Player").Free();   // the own body leaves before the layer, as with a field
        layer.GetParent().RemoveChild(layer);
        Check(layer.EmotionsWaiting == 0, "the field left with players' emotions waiting");
        layer.QueueFree();
        await Frame();
    }

    /// <summary>The bodies' sequences decoded while it watches.</summary>
    sealed class Decoded : PackSet.IReadWatch
    {
        public readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> Sequences = new(StringComparer.OrdinalIgnoreCase);
        public void Begin(string archive, string entry) { if (archive == BodySequences.Archive && entry.EndsWith(".kf", StringComparison.OrdinalIgnoreCase)) Sequences[entry] = true; }
        public void End() { }
    }

    /// <summary>A field of its own with the reading ahead turned off.</summary>
    async System.Threading.Tasks.Task Off(int gender, int job)
    {
        var first = layer;
        System.Environment.SetEnvironmentVariable("MS2_FILE_CACHE", "0");
        try
        {
            NewLayer();
            await Enter(20, gender, job);
            Check(await Until(() => layer.EmotionsWaiting == 0, 60000), "turned off: a player's emotions wait");
            Check(layer.EmotionVoiceBytes == 0 && layer.EmotionSeqsRead == 0, $"turned off: {layer.EmotionVoiceBytes} bytes of voices and {layer.EmotionSeqsRead} sequences were read");
            Check(layer.EmotionSeqsReady > First, $"turned off: only {layer.EmotionSeqsReady} sequences are held ready");
            layer.GetParent().RemoveChild(layer);
            layer.QueueFree();
        }
        finally { System.Environment.SetEnvironmentVariable("MS2_FILE_CACHE", null); layer = first; }
    }

    /// <summary>A session whose field layer is this check's, with an own player bound to it as TryBindPlayer binds it.</summary>
    LiveSession BindOwn(byte gender, int job)
    {
        var session = new LiveSession { Name = "LiveSession", ProcessMode = ProcessModeEnum.Disabled };
        AddChild(session);
        typeof(LiveSession).GetProperty(nameof(LiveSession.Instance))!.SetValue(null, session);
        typeof(LiveSession).GetField("remote", Any)!.SetValue(session, layer);
        session.Me.Apply(new FieldAddUser { ObjectId = Self, User = new UserBlock { Name = "own", CharacterId = 1, Gender = gender, Job = job, JobCode = job, Level = 10 } });
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var (visual, anim, md, bodyDir) = Look.PlayerLook.Build(builder, packs,
            other: new CharacterLook(1, "own", gender, job, Array.Empty<EquipItem>(), default));
        var body = Player.Create(visual, anim, null);
        body.Name = "Player";
        body.Gender = gender;
        body.Anims = ActionAnims.Load(packs, builder, md, anim, bodyDir);
        AddChild(body);
        body.SetProcess(false);
        body.SetPhysicsProcess(false);
        typeof(LiveSession).GetMethod("BindPlayer", Any)!.Invoke(session, [body]);
        return session;
    }

    void Done()
    {
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "remote emotion prep: ALL OK" : $"remote emotion prep: {fails.Count} failed");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
