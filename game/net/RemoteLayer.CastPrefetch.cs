using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2Godot.Movement;

namespace Ms2Godot.Net;

// Another player's first cast, made ready at its spawn: the casts it can make (CastPrefetch.Casts: its normal attacks and the
// skills its book lists) have their body sequences read on a worker, their effect files queued in the field's effect
// preload and their effect sounds decoded on the pool threads, so the first cast takes them ready instead of reading them in its
// frame.
public sealed partial class RemoteLayer
{
    /// <summary>The (gender, job code, skill, level) casts already made ready, packed by <see cref="CastKey"/> (main thread
    /// only): a plain long key, so the spawn does not compile a tuple set's methods on its first use.</summary>
    readonly HashSet<long> castsPrefetched = new();
    /// <summary>Sequences queued for the worker and effect files handed to the preload and the sounds, by <see cref="PrefetchCasts"/>.</summary>
    public int CastSeqsPrefetched, CastFilesPrefetched;
    /// <summary>Of <see cref="CastFilesPrefetched"/>, the files of the casts' chained skills and additional effects (listed by
    /// <see cref="EffectPreload.AddSkill"/>, not a file of the cast itself).</summary>
    public int CastChainFiles;

    /// <summary>The tab skills one player adds at most (<see cref="PrefetchCasts"/>): those it levelled highest.</summary>
    public const int RemoteSkillsPerPlayer = 8;
    /// <summary>The body sequences and effect files the field's players add at most to the prefetch, the normal attacks
    /// included (<see cref="PrefetchCasts"/>): past them only the normal attacks are added.</summary>
    public const int RemoteSeqBudget = 64, RemoteFileBudget = 128;
    /// <summary>The tab skills left out by the per-player count or the field's budget (for the gate).</summary>
    public int CastSkillsSkipped;

    /// <summary>What one cast asks for: its motions' body sequences and its own effect files. The skills and additional effects it
    /// chains to are read with it, so the preload's walk of them (<see cref="EffectPreload.AddSkill"/>) finds them read.</summary>
    sealed record CastList(List<string> Seqs, List<string> Files);

    /// <summary>One player's casts, listed on a worker, then handed on from <see cref="Next"/> a little a frame.</summary>
    sealed class CastAsk
    {
        public byte Gender;
        public int Job;
        public IReadOnlyList<EquipItem> Equips;
        public List<(int Id, int Level)> Skills;
        public ActionAnims Anims;
        public Task Work;
        /// <summary>The worker's: the casts in their order, the first <see cref="Normal"/> the normal attacks.</summary>
        public List<(int Id, int Level)> Casts;
        public int Normal, Levelled, Next;
        public readonly List<string> Seqs = new(), Files = new();
        public readonly HashSet<string> SeqSet = new(StringComparer.OrdinalIgnoreCase), FileSet = new(StringComparer.OrdinalIgnoreCase);
    }

    readonly Queue<CastAsk> castAsks = new();
    /// <summary>The jobs of the field's players whose skills a worker was asked to read.</summary>
    readonly HashSet<int> jobsAhead = new();
    /// <summary>Each cast listed once per field, however many players can make it (filled by the workers).</summary>
    readonly ConcurrentDictionary<(int Id, int Level), CastList> castLists = new();
    /// <summary>The main thread's time a frame gives to handing listed casts on (at least one cast a frame).</summary>
    public const double CastHandMs = 1;
    /// <summary>Players whose casts are not all handed on yet (the checks wait for them).</summary>
    public int CastsWaiting => castAsks.Count;
    /// <summary>Casts a worker listed (for checks: a cast no player had before).</summary>
    public int CastsListed => castLists.Count;

    /// <summary>
    /// The casts <paramref name="u"/> can make, made ready on the worker paths (main thread, at the spawn after the body's
    /// actions are loaded): its normal attacks (<see cref="CastPrefetch.Casts"/>), then at most
    /// <see cref="RemoteSkillsPerPlayer"/> of the skills its tab lists, the highest levelled first (tab order between equal
    /// levels), while the field's <see cref="RemoteSeqBudget"/> sequences and <see cref="RemoteFileBudget"/> files last: a
    /// crowded field's players do not queue every skill of every job. A worker lists them (<see cref="ListCasts"/>), and the
    /// frames after hand them on (<see cref="HandCasts"/>), none of it in the frame that dresses the player. Per cast: each
    /// motion's body sequence goes to <see cref="ActionAnims.Prefetch"/> (read on a worker, taken by <see cref="SkillAnim"/>), the
    /// skill to the field's effect preload as another player's (<see cref="EffectPreload.AddSkill"/>: its effect files and those of
    /// the skills it chains to and the additional effects it gives, their textures and flipbook frames decoded on the
    /// preload's workers and built in its budgeted main-thread step, as for an npc's), and the files' effect sounds to
    /// <see cref="FieldAudio.PredecodeEffectSounds"/> with the player's job code. A cast already made ready for the gender
    /// and job is skipped; a cast that comes before its data is ready plays as it does without this.
    /// </summary>
    void PrefetchCasts(FieldAddUser u, byte gender, ActionAnims anims)
    {
        if (anims == null || u?.User == null) return;
        skillMotions ??= Ms2.Formats.World.SkillTable.For(packs);
        var ask = new CastAsk { Gender = gender, Job = u.User.JobCode, Equips = u.Equips, Anims = anims, Skills = new(u.Skills.Count) };
        foreach (var s in u.Skills) if (s.Level > 0 && s.Id > 0) ask.Skills.Add((s.Id, s.Level));
        castAsks.Enqueue(ask);
        // the first player of a job: its skills' rows, which their hits and casts ask, are read beside the frames
        if (jobsAhead.Add(ask.Job))
        {
            var tables = Ms2.Ui.GameTables.Shared(packs, GameOptions.StringLanguage);
            Task.Run(() => tables.ReadJobAhead(ask.Job));
        }
        // a replayed gate run hands them on here (its frames must not depend on the workers' time)
        if (double.IsPositiveInfinity(DressMs)) { ListCasts(ask); while (castAsks.Count > 0) HandCasts(); }
    }

    /// <summary>The worker's part: which casts the player can make, and each one's list when no player before had it. It makes no
    /// engine object and changes nothing of the main thread's.</summary>
    void ListCasts(CastAsk ask)
    {
        var all = CastPrefetch.Casts(packs, ask.Equips, null);
        ask.Normal = all.Count;
        ask.Levelled = ask.Skills.Count;
        // the highest level first, tab order between equal levels
        for (int n = Math.Min(RemoteSkillsPerPlayer, ask.Skills.Count); n > 0; n--)
        {
            int best = 0;
            for (int i = 1; i < ask.Skills.Count; i++) if (ask.Skills[i].Level > ask.Skills[best].Level) best = i;
            all.Add(ask.Skills[best]);
            ask.Skills.RemoveAt(best);
        }
        // the rows of all of them together: one pass over a file, not one for every cast
        var unread = new List<(int Id, int Level)>(all.Count);
        foreach (var cast in all) if (!castLists.ContainsKey(cast)) unread.Add((cast.Id, Math.Max(1, cast.Level)));
        EffectPreload.ReadChain(packs, skillMotions, unread);
        foreach (var cast in all)
        {
            if (castLists.ContainsKey(cast)) continue;
            int level = Math.Max(1, cast.Level);
            var list = new CastList(CastPrefetch.Sequences(skillMotions, new[] { cast }), new(EffectPreload.SkillFiles(skillMotions, cast.Id, level)));
            castLists.TryAdd(cast, list);
        }
        ask.Casts = all;
    }

    /// <summary>Hands the casts of the player who came first on to the preloads, <see cref="CastHandMs"/> a frame (main thread).</summary>
    void HandCasts()
    {
        if (castAsks.Count == 0) return;
        var ask = castAsks.Peek();
        if (ask.Casts == null)
        {
            if (ask.Work == null) { ask.Work = Task.Run(() => ListCasts(ask)); return; }
            if (!ask.Work.IsCompleted) return;
            if (ask.Work.IsFaulted) GD.PushWarning($"cast prefetch: {ask.Work.Exception?.InnerException?.Message}");
            if (ask.Casts == null || ask.Casts.Count == 0) { castAsks.Dequeue(); return; }
        }
        if (Seen && ArrivalTime.Ms >= DressMs && ++castsPassed < 5) return;   // the frame's time is used
        castsPassed = 0;
        SpawnCost.Enter(SpawnCost.Part.Casts);
        long t0 = Stopwatch.GetTimestamp();
        try { HandSome(ask, t0); }
        catch (Exception ex)
        {
            // these casts play as they do without this; the player's frame and the players behind go on
            if (castAsks.Count > 0 && castAsks.Peek() == ask) castAsks.Dequeue();
            GD.PushWarning($"cast prefetch: {ex.Message}");
        }
        finally { SpawnCost.Leave(); ArrivalTime.Add(t0); }
    }
    int castsPassed;

    void HandSome(CastAsk ask, long t0)
    {
        do HandCast(ask, ask.Casts[ask.Next], ask.Next < ask.Normal);
        while (++ask.Next < ask.Casts.Count && (double.IsPositiveInfinity(DressMs) || Stopwatch.GetElapsedTime(t0).TotalMilliseconds < CastHandMs));
        if (ask.Next == ask.Casts.Count)
        {
            castAsks.Dequeue();
            CastSkillsSkipped += Math.Max(0, ask.Levelled - RemoteSkillsPerPlayer);
            castSeqsQueued += ask.Seqs.Count;
            CastFilesPrefetched += ask.Files.Count;
            poses?.Expect(ask.Gender, ask.Seqs);   // the engine reads them too (RemotePoses.Expect)
            CastSeqsPrefetched += ask.Anims.Prefetch(ask.Seqs);
            if (npcs.Preload is { } preload && ask.Files.Count > 0) FieldAudio.Instance?.PredecodeEffectSounds(preload.Table, ask.Files, ask.Job);
        }
    }

    void HandCast(CastAsk ask, (int Id, int Level) cast, bool normal)
    {
        long key = CastKey(ask.Gender, ask.Job, cast.Id, cast.Level);
        if (castsPrefetched.Contains(key)) return;
        var list = castLists[cast];
        int newSeqs = 0, newFiles = 0;
        foreach (var seq in list.Seqs) if (!ask.SeqSet.Contains(seq) && !skillAnims.ContainsKey((ask.Gender, seq))) newSeqs++;
        foreach (var f in list.Files) if (!ask.FileSet.Contains(f)) newFiles++;
        // a tab skill past the field's budget is left to its first cast; the normal attacks always go (the files counted
        // include the chained ones the casts picked before listed)
        if (!normal && (castSeqsQueued + ask.Seqs.Count + newSeqs > RemoteSeqBudget
            || CastFilesPrefetched + ask.Files.Count + newFiles > RemoteFileBudget)) { CastSkillsSkipped++; return; }
        castsPrefetched.Add(key);
        foreach (var seq in list.Seqs) if (!skillAnims.ContainsKey((ask.Gender, seq)) && ask.SeqSet.Add(seq)) ask.Seqs.Add(seq);
        foreach (var f in list.Files) if (ask.FileSet.Add(f)) ask.Files.Add(f);
        if (npcs.Preload is not { } preload) return;
        // the cast is listed as the own pc's are (EffectPreload.AddSkill): its files, and the files of the skills its
        // attacks chain to (actionSkill) and of the additional effects they give (actionAdditional, the level's), which a
        // cast plays as its chain fires and its buffs land; each skill and level is walked once per field (AddSkill's own
        // record). The chained files count in the budget before the next cast's check.
        var listedFiles = preload.NpcFiles;
        int from = listedFiles.Count;
        preload.AddSkill(cast.Id, cast.Level, Ms2.Audio.SoundMusicEffectState.CasterOtherPc);
        for (int f = from; f < listedFiles.Count; f++)
            if (ask.FileSet.Add(listedFiles[f])) { ask.Files.Add(listedFiles[f]); CastChainFiles++; }
    }

    /// <summary>The sequences the field's players asked for (the budget's count; a sequence the body had is not queued).</summary>
    int castSeqsQueued;

    /// <summary>Gender (4 bits), job code (12), skill id (32) and level (16) in one key.</summary>
    static long CastKey(byte gender, int job, int id, int level) =>
        ((long)(gender & 0xF) << 60) | ((long)(job & 0xFFF) << 48) | ((long)(uint)id << 16) | (ushort)level;

    /// <summary>The bodies' queued sequences not read yet are dropped and the ready ones let go (the field left).</summary>
    void DropCastPrefetch()
    {
        castAsks.Clear();
        foreach (var b in bodies.Values) b.anims?.DropPrefetch();
    }
}
