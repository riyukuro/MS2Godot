using Ms2.Ui.Skills;

namespace Ms2Godot.Net;

// What the other PCs' hit records read of the field (ReactToHits): PC::vfunc_33 and vfunc_35 run for every PC.
public sealed partial class RemoteLayer : IOwnHitField
{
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

    string IOwnHitField.NearestGrabNode(int ownerId, System.Numerics.Vector3 pos) => NearestGrabNode(ownerId, pos);

    bool IOwnHitField.HolderRidesWithEventBuff2(int holderId) => HolderOf(holderId, 2) is (true, true, true);
}
