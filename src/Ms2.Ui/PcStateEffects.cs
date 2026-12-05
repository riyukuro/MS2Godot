using System;
using System.Collections.Generic;

namespace Ms2.Ui;

/// <summary>
/// A state's kept effects (State m_ids, the list State::FUN_1417b92a0 fills and State::FUN_1417b9310 empties) for the own PC.
/// Each state keeps its own list, which its entry (State::vfunc_4, state.cpp:601-611) and exit (vfunc_5, :614-619) clear, so
/// only the current state's can hold ids and one list does for all. The kept ids belong to the field's effect layer they were
/// kept in (the scope check of <see cref="FieldScopedEffects"/>): they are stopped only in that layer.
/// </summary>
public sealed class PcStateEffects
{
    readonly List<int> ids = new();
    object scope;

    /// <summary>StateEffectMgr's table (null: none loaded yet, nothing is kept).</summary>
    public Func<StateEffectPcTable> Table;
    /// <summary>FUN_1411a49c0 on the PC with SetActor: the kept effect's id, 0 when nothing spawned.</summary>
    public Func<string, int> Spawn;
    /// <summary>CEffectService::FUN_1411a6060: the kept effect stops at once.</summary>
    public Action<int> Stop;
    /// <summary>The field's effect layer now (null without one).</summary>
    public Func<object> Scope;

    /// <summary>The kept ids, in the table's order (for tests).</summary>
    public IReadOnlyList<int> Ids => ids;

    /// <summary>
    /// State::FUN_1417b92a0 @0x1417b92a0 (state.cpp:934-939): the kept effects stop (<see cref="StopAll"/>), then
    /// StateEffectMgr::GetEffects (@0x140c9fa00, stateeffectmgr.cpp:116-146) for the state's type (vfunc_1), the PC's gender
    /// (PC::GetGender) and its emotion (PCBase::FUN_14166f6d0) keeps each row's effect on the PC, its nonzero id added.
    /// </summary>
    public void Start(int stateType, int gender, int emotionId)
    {
        StopAll();
        var table = Table?.Invoke();
        if (table == null || Spawn == null) return;
        foreach (string fx in table.Effects(stateType, gender, emotionId))
        {
            int id = Spawn(fx);
            if (id != 0) ids.Add(id);
        }
        if (ids.Count != 0) scope = Scope?.Invoke();
    }

    /// <summary>State::FUN_1417b9310 @0x1417b9310 (state.cpp:942-949): each kept effect stops at once, the list cleared.</summary>
    public void StopAll()
    {
        if (ids.Count == 0) return;
        if (Stop != null && ReferenceEquals(scope, Scope?.Invoke()))
            foreach (int id in ids) Stop(id);
        ids.Clear();
        scope = null;
    }
}
