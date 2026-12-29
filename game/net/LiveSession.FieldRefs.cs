using Godot;
using Ms2Godot.World;

namespace Ms2Godot.Net;

public partial class LiveSession
{
    /// <summary>The own skill book's skills listed for the field's effect preload, and their effects' sounds, the attack
    /// voice and the hit sounds of their attacks decoded ahead (FieldAudio.PredecodeOwnSounds, PredecodeHitSounds).</summary>
    void ListOwnBook()
    {
        var field = triggerFieldOf(this);
        field?.EffectPreloader?.AddBook(SkillBook);
        PrefetchOwnCasts(field);
        if (field == null || FieldAudio.Instance is not { } audio) return;
        audio.PredecodeHitSounds(field.EffectPreloader);
        if (Me.User is { } me) audio.PredecodeOwnSounds(field.EffectPreloader, me.JobCode, me.Gender);
    }

    /// <summary>The hit sounds of the own attacks on the field's vibrate objects and breakables, decoded ahead
    /// (FieldAudio.PredecodeObjectHitSounds): at the objects' attach and once the field's audio runs, whichever is later.</summary>
    internal void PredecodeObjectSounds()
    {
        if (FieldAudio.Instance is not { } audio) return;
        var vibrates = new HashSet<int>();
        var breakables = new HashSet<int>();
        Vibrates.HitSounds(vibrates);
        Breakables.HitSounds(breakables);
        if (vibrates.Count + breakables.Count != 0) audio.PredecodeObjectHitSounds(vibrates, breakables);
    }

    /// <summary>
    /// The own player's first cast made ready (<see cref="CastPrefetch"/>): its normal attacks' effect files go to the field's
    /// effect preload as the book's do (their sounds with the book's, PredecodeOwnSounds), and the body sequences of those and
    /// of the book's skills, with the skills each turns into (<see cref="CastPrefetch.AddFollowUps"/>), are read on a worker (<see cref="Movement.ActionAnims.Prefetch"/>), taken by the
    /// cast's <see cref="Movement.ActionAnims.Sequence"/>. At the book's listing and when the own player is bound (the
    /// earlier of the two has no body yet); a sequence already queued or built is skipped.
    /// </summary>
    void PrefetchOwnCasts(Field field)
    {
        if (field?.Packs is not { } packs) return;
        var casts = CastPrefetch.Casts(packs, Me.Equips, null);   // the normal attacks, ahead of the book's skills
        CastPrefetch.AddFollowUps(packs, casts);
        foreach (var (id, level) in casts) field.EffectPreloader?.AddSkill(id, level, Ms2.Audio.SoundMusicEffectState.CasterMyPc);
        // the ring of the own water idle, swim and swim dash: a fight or a step into water otherwise reads it in that frame
        for (int action = Ms2.Net.Replay.SwimEffects.IdleAction; action <= Ms2.Net.Replay.SwimEffects.DashAction; action++)
            field.EffectPreloader?.AddFile(SwimEffectName(action), Ms2.Audio.SoundMusicEffectState.CasterMyPc);
        if (SkillBook != null)
        {
            foreach (var s in SkillBook.Skills)
                if (s.Level > 0) casts.Add((s.SkillId, s.Level));
            CastPrefetch.AddFollowUps(packs, casts);
        }
        if (player != null && IsInstanceValid(player) && player.Anims is { } anims)
            OwnCastSeqsPrefetched += anims.Prefetch(CastPrefetch.Sequences(Ms2.Formats.World.SkillTable.For(packs), casts));
    }

    /// <summary>Own sequences queued by <see cref="PrefetchOwnCasts"/>.</summary>
    public int OwnCastSeqsPrefetched;

    static Field triggerFieldOf(LiveSession live) => live.triggerField != null && GodotObject.IsInstanceValid(live.triggerField) ? live.triggerField : null;
}
