namespace Ms2.Ui.Skills;

/// <summary>
/// The hold attack (feature 0xae, "HoldAttack"): from a hold on an npc the attack key casts Constants HoldAttackSkillID level 1
/// as a record attached to the held npc and node (CSkillRecord m_nB0 / m_strB8). The skill state of an attached record is
/// sub state 0x3b, stands on the node each frame and carries the attach in its sync records; the held key chains the next
/// record the same way, and the state's end goes back to the hold.
/// </summary>
public static class HoldAttack
{
    /// <summary>The feature id (0xae, "HoldAttack") every piece asks first.</summary>
    public const int Feature = 0xae;
    /// <summary>CNpc's class id (GetClassID 0x6200028): the only actor the attack and the chain take.</summary>
    public const int NpcClassId = 0x6200028;
    /// <summary>The team (vfunc_116) an npc never is attacked on: the attack refuses a held npc of team 2.</summary>
    public const int RefusedTeam = 2;

    /// <summary>
    /// StateHold::FUN_1417cce10 (@0x1417cce10, stateholddata.cpp:417-446), asked by StateHold::vfunc_8 when the jump key does not
    /// leave the hold: feature 0xae, the attack key 0x49401 pressed this frame (IsActionKeyPressed), the own pc of job group
    /// 0x46, the held actor found (WorldService::FUN_141bd1200), hostile to the own pc (PC::vfunc_122 on a non-pc is
    /// PCBase::vfunc_122, pc.cpp:3112: the teams differ, the own pc's being its PvP team and an npc's its row friendly),
    /// not of team 2, and a CNpc. True = make the record (<see cref="Attach"/>).
    /// </summary>
    public static bool StartAllowed(bool feature, bool attackPressed, int jobGroup, bool found, int ownTeam, int targetTeam, bool isNpc) =>
        feature && attackPressed && jobGroup == SkillCast.HoldAttackJobGroup && found && ownTeam != targetTeam && targetTeam != RefusedTeam && isNpc;

    /// <summary>
    /// StateSkill::FUN_1417f0230 (@0x1417f0230, stateskill.cpp:2129-2156), in place of the key poll for a running record attached
    /// to an actor (the chain FUN_1417eeb10 :3003 and the end step FUN_1417ee120 :2907): feature 0xae, the attack key held
    /// (IsActionKeyDown, a level), the own pc of job group 0x46, a running record, its attached actor found and a CNpc (no
    /// team test here). True = make the next record attached to the same actor and node.
    /// </summary>
    public static bool ChainAllowed(bool feature, bool attackDown, int jobGroup, bool running, bool found, bool isNpc) =>
        feature && attackDown && jobGroup == SkillCast.HoldAttackJobGroup && running && found && isNpc;

    /// <summary>
    /// StateSkill::vfunc_8 (stateskill.cpp:633-641) runs FUN_1417eeb10(false) and then FUN_1417eeb10(true) each frame
    /// (:2996-3016): the first asks the key poll (MyPC::vfunc_104) for every record, attached or not, and only the second asks
    /// FUN_1417f0230 in its place for an attached one. HoldAttackSkillID is a keyIsDown skill (both data sets), so
    /// FUN_1417eed70 lets the chain's record follow the running one and it overwrites the key poll's m_spNext. False only when
    /// that overwrite is certain this frame: a hold attack is queued already (<paramref name="holdAttackQueued"/>) and the chain
    /// still gives one (<paramref name="chainOpen"/>); else the key poll runs, so another skill key pressed during the attack
    /// becomes the next cast as in the client.
    /// </summary>
    public static bool KeyPollRuns(bool holdAttackQueued, bool chainOpen) => !(holdAttackQueued && chainOpen);

    /// <summary>The record's m_nB0 / m_strB8 (stateholddata.cpp:441-442, stateskill.cpp:2153-2154).</summary>
    public static CastRecord Attach(CastRecord r, int targetId, string node)
    {
        if (r == null) return null;
        r.AttachId = targetId;
        r.AttachNode = node ?? "";
        return r;
    }

    /// <summary>What <see cref="Place"/> tells the skill state to do with the body this frame.</summary>
    public enum Placement { Placed, Fall }

    /// <summary>
    /// StateSkill::FUN_1417efbe0 (@0x1417efbe0, stateskill.cpp:3189-3215) for an attached record: with the node found on the
    /// actor, the actor alive and a CNpc the body stands on the node; else it leaves for StateJump sub 0x22.
    /// </summary>
    public static Placement Place(bool isNpc, bool hasNode, bool dead) => hasNode && !dead && isNpc ? Placement.Placed : Placement.Fall;

    /// <summary>
    /// StateSkill::FUN_1417f0070 (@0x1417f0070, stateskill.cpp:2811-2822), the skill state's end: a record attached to an
    /// actor goes back to StateHold on its actor and node (vfunc_59(0x20) with a new StateHoldData), any other to StateIdle.
    /// True with the hold's target and node.
    /// </summary>
    public static bool BackToHold(CastRecord r, out int targetId, out string node)
    {
        targetId = r?.AttachId ?? 0;
        node = targetId != 0 ? r.AttachNode ?? "" : null;
        return targetId != 0;
    }
}
