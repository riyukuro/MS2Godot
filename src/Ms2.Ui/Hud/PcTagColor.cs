namespace Ms2.Ui.Hud;

/// <summary>The constant a player's name tag colour comes from (PC::vfunc_53, pc.cpp:4455-4466).</summary>
public enum PcTagColor
{
    /// <summary>NameTagColorPC.</summary>
    Pc,
    /// <summary>NameTagColorMyPC.</summary>
    MyPc,
    /// <summary>NameTagColorPCHostile.</summary>
    Hostile,
    /// <summary>NameTagColorParty.</summary>
    Party,
}

public static class PcTagColors
{
    /// <summary>
    /// PC::vfunc_53's relation colour, set every frame (pc.cpp:4458-4465): the local player's own, else hostile when the local
    /// player's vfunc_122 says so (<see cref="Skills.SkillHit.PcHostile"/>), else party for a member of the local player's party
    /// (FUN_1415278d0), else the plain PC colour. A hostile party member stays hostile: the hostile test comes first.
    /// </summary>
    public static PcTagColor Of(bool self, bool hostile, bool party) =>
        self ? PcTagColor.MyPc : hostile ? PcTagColor.Hostile : party ? PcTagColor.Party : PcTagColor.Pc;
}

public static class PcNameTagRules
{
    /// <summary>
    /// UINameTag::Entity::vfunc_8 (uinametag.cpp:325-335) ends in UIHudEntity::Entity::vfunc_8(IsDead()) (uihudentity.cpp:185-214):
    /// the argument n is the player's death, and the culled (GameObject::FUN_14123c660) and buff-hidden (PCBase::FUN_141674bc0)
    /// tests only count with n 0. A living player's tag hides while culled or hidden by its buffs; a dead one keeps it.
    /// STILL-OPEN: the m_50 override, the state 0x3f test and a ridee that is not culled (the caller's culled input carries it).
    /// </summary>
    public static bool Hidden(bool dead, bool culled, bool buffHidden) => !dead && (culled || buffHidden);
}
