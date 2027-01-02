using System.Linq;
using Godot;
using Ms2.Ui;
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
    /// earlier of the two has no body yet); a sequence already queued or built is skipped, and so is a book with the same learned
    /// skills for the same field, body and weapon (<see cref="Ms2.Ui.Skills.ListedBook"/>).
    /// </summary>
    void PrefetchOwnCasts(Field field)
    {
        if (field?.Packs is not { } packs) return;
        var casts = CastPrefetch.Casts(packs, Me.Equips, null);   // the normal attacks, ahead of the book's skills
        var body = player != null && IsInstanceValid(player) ? player.Anims : null;
        bool sameAttacks = casts.SequenceEqual(listedAttacks);
        if (listedCasts.Same(SkillBook, field, body, body != null ? player.Weapons?.Prefix : null) && sameAttacks) return;   // a level up's book
        listedAttacks.Clear();
        listedAttacks.AddRange(casts);
        CastPrefetch.AddFollowUps(packs, casts);
        foreach (var (id, level) in casts) field.EffectPreloader?.AddSkill(id, level, Ms2.Audio.SoundMusicEffectState.CasterMyPc);
        ListOwnGems(field);
        if (SkillBook != null)
        {
            foreach (var s in SkillBook.Skills)
                if (s.Level > 0) casts.Add((s.SkillId, s.Level));
            CastPrefetch.AddFollowUps(packs, casts);
        }
        if (body is { } anims)
        {
            // the stance and the jumps with the weapon in hand: the first skill that leaps falls and lands with them
            if (player.Weapons?.Prefix is { Length: > 0 } weapon)
                OwnCastSeqsPrefetched += anims.Prefetch(ArmedActs.SelectMany(a => Enumerable.Range(0, anims.Count(a)).Select(i => anims.EntryName(a, i))).Where(static n => n != null).Select(n => weapon + n));
            OwnCastSeqsPrefetched += anims.Prefetch(CastPrefetch.Sequences(Ms2.Formats.World.SkillTable.For(packs), casts));
        }
    }

    /// <summary>The own player's emotions are read on a worker before the first of them (<see cref="RemoteLayer.PrefetchOwnEmotions"/>): asked
    /// for when the field's layer is made and when the own player is bound, whichever comes later has both.</summary>
    void PrefetchOwnEmotions()
    {
        if (remote != null && IsInstanceValid(remote) && player != null && IsInstanceValid(player) && Me.User is { } me)
            remote.PrefetchOwnEmotions((byte)player.Gender, me.JobCode, Look.PlayerLook.FaceItemOn(player.Visual), player.Anims);
    }

    static readonly Movement.ActionAnims.Act[] ArmedActs =
        [Movement.ActionAnims.Act.BattleIdle, Movement.ActionAnims.Act.JumpUp, Movement.ActionAnims.Act.JumpDown, Movement.ActionAnims.Act.JumpFall, Movement.ActionAnims.Act.JumpLand];

    // the normal attacks of the weapons in hand at the last listing
    readonly List<(int Id, int Level)> listedAttacks = new();
    readonly Ms2.Ui.Skills.ListedBook listedCasts = new();

    /// <summary>The worn items changed: another weapon's normal attack is made ready as the ones of the field's load were, over the next
    /// frames.</summary>
    void ListOwnWeapons()
    {
        if (triggerFieldOf(this) is not { Packs: { } packs } field || listedAttacks.Count == 0) return;   // the field's own listing is still to come
        if (!CastPrefetch.Casts(packs, Me.Equips, null).SequenceEqual(listedAttacks)) PrefetchOwnCasts(field);
    }

    /// <summary>What the own PC's gems show: the swim gem in the water, the tomb gem at a death.</summary>
    void ListOwnGems(Field field)
    {
        ListSwimRings(field);
        field?.OwnTombChanged(OwnTombGemWorn(), fieldBuilder);
    }

    /// <summary>The ring of the own water idle, swim and swim dash (the worn swim gem's, else the one everybody has) and the gem's own
    /// sequences: a fight or a step into water otherwise reads them in that frame.</summary>
    void ListSwimRings(Field field)
    {
        var gem = OwnSwimGemWorn();
        for (int action = Ms2.Net.Replay.SwimEffects.IdleAction; action <= Ms2.Net.Replay.SwimEffects.DashAction; action++)
            field?.EffectPreloader?.AddFile(SwimGems.EffectName(action, gem, Me.User?.Gender ?? 0), Ms2.Audio.SoundMusicEffectState.CasterMyPc);
        if (gem != null && field != null && player != null && IsInstanceValid(player) && player.Anims is { } anims)
        {
            var names = new Ms2.Net.Replay.SwimSequences();
            OwnCastSeqsPrefetched += anims.Prefetch(Enumerable.Range(Ms2.Net.Replay.SwimEffects.IdleAction, 3).Select(action => names.Name(gem.Kf, action)));
        }
    }

    /// <summary>Own sequences queued by <see cref="PrefetchOwnCasts"/>.</summary>
    public int OwnCastSeqsPrefetched;

    static Field triggerFieldOf(LiveSession live) => live.triggerField != null && GodotObject.IsInstanceValid(live.triggerField) ? live.triggerField : null;
}
