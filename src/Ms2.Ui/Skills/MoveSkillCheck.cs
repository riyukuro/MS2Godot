namespace Ms2.Ui.Skills;

/// <summary>
/// StateMoveSkill::FUN_1417df6a0 (statemanager.cpp:782-803), the per-frame check a move state with a skill (StateSwimDash,
/// StateClimb) runs in vfunc_3: each second the owner's EP (stat 10, FUN_141670a00(10)) under the skill level's EP sends the
/// state to its fallback; then, for the own pc only, the skill's own use check (CSkillSystem::FUN_141765b80,
/// skillslot.cpp:2200-2216) sends it to the fallback when it refuses. The caller shows reason 7 for the EP case
/// (stateswimdash.cpp:114-118).
/// </summary>
public struct MoveSkillCheck
{
    float tick;

    /// <summary>StateMoveSkill::vfunc_4's m_tick.Init (statemanager.cpp:670-676).</summary>
    public void Init() => tick = 0;

    /// <summary>What a frame of the check found.</summary>
    public enum Result { Continue, LowEp, OwnUseRefused }

    /// <summary>
    /// One frame. <paramref name="ownEp"/> is the own pc's EP, read only on the second's tick; null for a body that is not the
    /// player's own (or a ridee without the own rider): State::FUN_1417b8560 (state.cpp:835) is false and the whole check passes
    /// (statemanager.cpp:785-786). <paramref name="ownUse"/> is the own pc's skill use check (<see cref="OwnUse"/>); null skips it.
    /// </summary>
    public Result Update(float dt, long levelEp, Func<long> ownEp, Func<bool> ownUse)
    {
        if (ownEp == null) return Result.Continue;
        tick += dt;
        if (tick >= 1f)
        {
            tick = 0;
            if (ownEp() < levelEp) return Result.LowEp;
        }
        if (ownUse != null && !ownUse()) return Result.OwnUseRefused;
        return Result.Continue;
    }

    /// <summary>
    /// CSkillSystem::FUN_141765b80: the skill (none: refused), or the running cast's output skill for it when that has a row,
    /// then FUN_14176a8c0's conditions (<see cref="CastGate.Condition"/>) for a request of that skill at level 1 without an item.
    /// </summary>
    public static bool OwnUse(SlotWorld w, uint skillId)
    {
        var d = w.Tables.GetSkillData(skillId);
        if (d == null) return false;
        uint bas = w.OutputSkill(d.Id);
        if (bas != 0 && bas != d.Id && w.Tables.GetSkillData(bas) is { } other) d = other;
        return CastGate.Condition(w, d, d.Id, 0) == 0;
    }
}
