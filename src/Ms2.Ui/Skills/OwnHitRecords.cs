using System.Numerics;
using Ms2.Net.Packets;

namespace Ms2.Ui.Skills;

/// <summary>What the own PC's hit records read of the field.</summary>
public interface IOwnHitField
{
    /// <summary>The attack's damage data (SkillAttackData m_damage); null for an unknown skill, level, motion or attack.</summary>
    SkillAttackDamage AttackDamage(int skillId, short level, int motion, int attack);
    /// <summary>The attack's <see cref="SkillAttackData.ArrowRecord"/> (FUN_14175acc0).</summary>
    bool ArrowRecord(int skillId, short level, int motion, int attack);
    /// <summary>The owner's position and forward (FUN_141bd1200), when it is in the field.</summary>
    (Vector3 Pos, Vector3 Forward)? Owner(int objectId);
}

/// <summary>The damage record the client builds for one target of an OnSkillDamage packet that lands on the own PC.</summary>
/// <param name="Attack">GetAttackData's damage.</param>
/// <param name="Pos">m_ptPos.</param>
/// <param name="Dir">m_ptDir.</param>
/// <param name="HitRotZ">m_ptHit z.</param>
/// <param name="OwnerId">m_nOwnerId.</param>
public readonly record struct OwnHitRecord(SkillAttackDamage Attack, Vector3 Pos, Vector3 Dir, float HitRotZ, int OwnerId);

/// <summary>
/// The own PC's hit records of an OnSkillDamage packet (CSceneStateGame::OnSkillDamage @0x14171c0b0) and the reaction each
/// gives. Mode 1 (FUN_14171cdf0, scenestategame.cpp:5607) builds a CDamageRecord for PC::vfunc_33
/// (<see cref="HitReaction.OnSkillHit"/>).
/// </summary>
public static class OwnHitRecords
{
    /// <summary>CDamageRecord::GetTotalDamage (skillrecord.cpp:565): the sum of the record's hits.</summary>
    public static long Total(HitTarget t)
    {
        long total = 0;
        foreach (var h in t.Hits) total += h.Damage;
        return total;
    }

    /// <summary>
    /// The record of target <paramref name="t"/> of <paramref name="d"/>; false when the client builds none that reaches the
    /// PC. Mode 1: the packet's skill, level, motion and attack, its position, its direction only for an arrow record
    /// (FUN_14175acc0, SkillAttackData.ArrowRecord; otherwise FUN_14145e1a0 aims a local copy and the record's stays zero),
    /// its direction short as the hit facing (Init's ptHit, :5624) and its owner.
    /// </summary>
    public static bool TryRecord(SkillDamage d, HitTarget t, IOwnHitField field, out OwnHitRecord record)
    {
        record = default;
        if (d.Mode != 1) return false;
        var attack = field.AttackDamage(d.SkillId, d.Level, d.Motion, d.AttackPoint);
        if (attack == null) return false;   // CDamageRecord::Init failed
        var dir = field.ArrowRecord(d.SkillId, d.Level, d.Motion, d.AttackPoint) ? d.DirectionShort.ToVector3() : Vector3.Zero;
        record = new OwnHitRecord(attack, d.Position.ToVector3(), dir, d.DirectionShort.Z, d.OwnerId);
        return true;
    }

    /// <summary>The reaction of the own PC (<paramref name="body"/>) to <paramref name="record"/>: PC::vfunc_33.</summary>
    public static HitReaction.Change React(in OwnHitRecord record, long total, IHitBody body, IOwnHitField field, uint armor,
        bool invincible, bool ground, int resistLevel, StateHitData data) =>
        HitReaction.OnSkillHit(body, record.Attack, total, armor, invincible, ground, resistLevel, record.Pos, record.Dir,
            record.HitRotZ, field.Owner(record.OwnerId), data);
}
