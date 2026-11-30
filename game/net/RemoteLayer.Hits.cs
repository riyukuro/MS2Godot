using Ms2.Net.Packets;
using Ms2.Ui.Skills;

namespace Ms2Godot.Net;

// The other PCs' reaction to a region (mode 5) or splash (mode 6) damage record: PC::vfunc_35 runs for every PC.
public sealed partial class RemoteLayer : IOwnHitField
{
    readonly StateHitData remoteSplashData = new();

    /// <summary>
    /// OnRegionSkillDamage (mode 5, @0x14171dc40, scenestategame.cpp:7766-7821) and OnSplashDamage (mode 6, @0x14171e440,
    /// :5730-5753) for the records on the other PCs shown here: each builds a CSplashDamageRecord (CSplashDamageRecord::Init,
    /// skillrecord.cpp:677-694) that the magic service hands to its target, and PC::vfunc_35 (@0x141652e20, pc.cpp:1010-1088)
    /// runs for every PC, so a shown player takes it as the own one does (<see cref="OwnHitRecords.TryRecord"/>,
    /// <see cref="OwnHitRecords.React"/>): mode 5 needs the field's region skill object of the packet's id (none: the handler
    /// returns) and takes its skill and level with motion 0, the packet's attack and owner; mode 6 the packet's skill and level
    /// with motion 0, attack 0 and no owner. Both take the target's short vector as the record's position and its float vector
    /// as its direction. Then StateHit with the data (vfunc_59(0xd, data, 0, duration &gt; 0), pc.cpp:1059) or StateIdle.
    /// A record whose Init fails ends the handler for the rest of the packet's targets (:5745, :7788), as here.
    /// STILL-OPEN, as for mode 1 (<see cref="ReactToHits"/>): the PC's buffs' super armor, its invincible buff and its
    /// equipment's push resistance count as none; the magic service's delivery time (FUN_14146bc80) is taken as at once; an
    /// npc target's part anchor (property tag 0x1d, :7801-7817) only moves an npc's record, which no PC reaction reads.
    /// </summary>
    void ReactToSplashHits(SkillDamage d)
    {
        int mapType = HitMapType();
        bool ground = mapType is 9 or 3;
        foreach (var t in d.Targets)
        {
            if (!users.TryGetValue(t.TargetId, out var r) || r.Pc == null) continue;
            if (!OwnHitRecords.TryRecord(d, t, this, out var record)) return;
            uint armor = HitReaction.SuperArmor(r.Pc.ClientStateId, 0, 0);
            remoteSplashData.Clear();
            var change = OwnHitRecords.React(record, OwnHitRecords.Total(t), r.Pc, this, armor, false, ground, 0, remoteSplashData);
            if (change == HitReaction.Change.Hit) r.Pc.EnterHit(remoteSplashData, remoteSplashData.Duration > 0f);
            else if (change == HitReaction.Change.Idle) r.Pc.ReactIdle();
        }
    }

    SkillAttackDamage IOwnHitField.AttackDamage(int skillId, short level, int motion, int attack) =>
        AttackDamage(skillId, level, motion, attack);

    bool IOwnHitField.ArrowRecord(int skillId, short level, int motion, int attack) =>
        AttackData(skillId, level, motion, attack)?.ArrowRecord ?? false;

    (System.Numerics.Vector3 Pos, System.Numerics.Vector3 Forward)? IOwnHitField.Owner(int objectId)
    {
        if (PoseOf(objectId) is not { } pose) return null;
        SkillHit.Axes(pose.RotZ, out var forward, out _);
        return (pose.Pos, forward);
    }

    (int Skill, short Level)? IOwnHitField.RegionSkill(int regionId) => RegionSkillOf?.Invoke(regionId);
}
