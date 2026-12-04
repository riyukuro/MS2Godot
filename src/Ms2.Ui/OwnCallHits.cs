namespace Ms2.Ui;

/// <summary>
/// What a hit on the own pc does to the call states (the air taxi's <see cref="CashCallState"/> 0x2a, the taxi call's
/// <see cref="TaxiCallState"/> 0x25 and the home bank or doctor's <see cref="HomeConvenientState"/> 0x36), one path for all
/// (LiveSession.ReactToHits):
/// - PC::vfunc_33 / vfunc_35 (pc.cpp:943-951, :1067-1072) change the state for a StateHit (0xd), StateIdle (1) or a grab (0x2b);
///   CStateManager::ChangeState runs the left state's vfunc_5 first (<see cref="LeaveByHit"/>).
/// - A damage hit that keeps the state runs its vfunc_6 (pc.cpp:952, :1075, <see cref="Kept"/>): StateCashCall's @0x141023330 and
///   StateTaxiCall's @0x1417fdae0 each go back to StateIdle, the taxi call except in phase 0x69; StateHomeConvenient's @0x140ddd6b0
///   (statehomeconvenient.cpp:342) does in any phase.
/// - A call state is State's ctor m_n14 = 1 (state.cpp:569) and neither overrides vfunc_14, so it takes hits on water, where
///   StateIdle (m_n10 7, stateidle.cpp:493) does not (<see cref="TakesHits"/>).
/// </summary>
public static class OwnCallHits
{
    /// <summary>The state is changed by the hit: the call's vfunc_5 runs and the state is gone (no notice for a taxi call, the
    /// cash call item's notice before its request).</summary>
    public static void LeaveByHit(ref CashCallState cash, ref TaxiCallState taxi, ref HomeConvenientState home)
    {
        if (cash != null) { cash.LeaveState(); cash = null; }
        if (taxi != null) { taxi.LeaveState(); taxi = null; }
        if (home != null) { home.LeaveState(); home = null; }
    }

    /// <summary>A damage hit that keeps the state: vfunc_6 of the call that runs (<see cref="CashCallState.OnHit"/>,
    /// <see cref="TaxiCallState.Cancel"/>, <see cref="HomeConvenientState.Hit"/>); a call that finished with it is dropped.</summary>
    public static void Kept(ref CashCallState cash, ref TaxiCallState taxi, ref HomeConvenientState home)
    {
        if (cash != null) { cash.OnHit(); if (cash.Finished) cash = null; }
        if (taxi != null) { taxi.Cancel(); if (taxi.Finished) taxi = null; }
        if (home != null) { home.Hit(); if (home.Finished) home = null; }
    }

    /// <summary>State::vfunc_14 of an idle body: StateIdle's is 0 on water (stateidle.cpp:493), but a call state, which the body
    /// sees as idle, keeps 1.</summary>
    public static bool TakesHits(bool onWater, bool callRuns) => !onWater || callRuns;
}
