using System;
using System.Collections.Generic;
using Ms2.Net.Packets;
using Ms2Godot.Movement;

namespace Ms2Godot.Net;

// Another player's first cast, made ready at its spawn: the casts it can make (CastPrefetch.Casts: its normal attacks and the
// skills its book lists) have their body sequences read and sampled on a worker, their effect files queued in the field's effect
// preload and their effect sounds decoded on the pool threads, so the first cast takes them ready instead of reading them in its
// frame.
public sealed partial class RemoteLayer
{
    /// <summary>The (gender, job code, skill, level) casts already made ready, packed by <see cref="CastKey"/> (main thread
    /// only): a plain long key, so the spawn does not compile a tuple set's methods on its first use.</summary>
    readonly HashSet<long> castsPrefetched = new();
    /// <summary>Sequences queued for the worker and effect files handed to the preload and the sounds, by <see cref="PrefetchCasts"/>.</summary>
    public int CastSeqsPrefetched, CastFilesPrefetched;

    /// <summary>
    /// The casts <paramref name="u"/> can make (<see cref="CastPrefetch.Casts"/>), made ready on the worker paths (main
    /// thread, at the spawn after the body's actions are loaded). Per cast: each motion's body sequence goes to
    /// <see cref="ActionAnims.Prefetch"/> (read, parsed and sampled on a worker, taken by <see cref="SkillAnim"/>), its effect
    /// files (<see cref="EffectPreload.SkillFiles"/>) to the field's effect preload as another player's (its budgeted
    /// main-thread step builds them, as for an npc's), and the files' effect sounds to
    /// <see cref="FieldAudio.PredecodeEffectSounds"/> with the player's job code. A cast already made ready for the gender
    /// and job is skipped; a cast that comes before its data is ready plays as it does without this.
    /// </summary>
    void PrefetchCasts(FieldAddUser u, byte gender, ActionAnims anims)
    {
        if (anims == null || u?.User == null) return;
        skillMotions ??= Ms2.Formats.World.SkillTable.For(packs);
        int job = u.User.JobCode;
        var all = CastPrefetch.Casts(packs, u.Equips, null);
        for (int i = 0; i < u.Skills.Count; i++)
            if (u.Skills[i].Level > 0 && u.Skills[i].Id > 0) all.Add((u.Skills[i].Id, u.Skills[i].Level));
        var casts = new List<(int Id, int Level)>(all.Count);
        var files = new List<string>();
        for (int i = 0; i < all.Count; i++)
        {
            var (id, level) = all[i];
            if (!castsPrefetched.Add(CastKey(gender, job, id, level))) continue;
            casts.Add((id, level));
            files.AddRange(EffectPreload.SkillFiles(skillMotions, id, Math.Max(1, level)));
        }
        if (casts.Count == 0) return;
        var seqs = CastPrefetch.Sequences(skillMotions, casts);
        seqs.RemoveAll(seq => skillAnims.ContainsKey((gender, seq)));
        CastSeqsPrefetched += anims.Prefetch(seqs);
        if (files.Count == 0) return;
        CastFilesPrefetched += files.Count;
        var preload = npcs.Preload;
        foreach (var f in files) preload?.AddFile(f, Ms2.Audio.SoundMusicEffectState.CasterOtherPc);
        if (preload != null) FieldAudio.Instance?.PredecodeEffectSounds(preload.Table, files, job);
    }

    /// <summary>Gender (4 bits), job code (12), skill id (32) and level (16) in one key.</summary>
    static long CastKey(byte gender, int job, int id, int level) =>
        ((long)(gender & 0xF) << 60) | ((long)(job & 0xFFF) << 48) | ((long)(uint)id << 16) | (ushort)level;

    /// <summary>The bodies' queued sequences not read yet are dropped and the ready ones let go (the field left).</summary>
    void DropCastPrefetch()
    {
        foreach (var b in bodies.Values) b.anims?.DropPrefetch();
    }
}
