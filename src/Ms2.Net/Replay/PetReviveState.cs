namespace Ms2.Net.Replay;

/// <summary>
/// A pet's StateSummonRevive (state 0x30, "gosSummonRevive"; registered by CPet's constructor,
/// unit_140b0f4c0_petactor.cpp:225): its 3000 ms timer and the Revival mode 3 send.
/// Entering the state starts the timer (vfunc_4 @0x1417f9570: m_timer.Start(3000)); the exit resets it (vfunc_5 @0x1417f96c0).
/// The update (vfunc_3 @0x1417f95c0, statesummon.cpp:800-815) resets the timer once it is expired, and sends only if the owner
/// pc is dead and not revival blocked then. Timer::Reset (@0x1408687f0) zeroes the period, which Timer::IsExpired
/// (@0x140868c00) reads as never expired, so the client sends at most once for each entry into the state: the same-state change is
/// refused (State::vfunc_25 returns true, statemanager.cpp:297), so only a leave and a new entry send again.
/// </summary>
public sealed class PetReviveState
{
    /// <summary>StateSummonRevive's m_n40, the timer's period in ms.</summary>
    public const int PeriodMs = 3000;
    /// <summary>The state's id.</summary>
    public const byte StateId = 0x30;

    long startMs;
    bool running;

    /// <summary>Whether the timer is armed (started, not yet reset).</summary>
    public bool Running => running;

    /// <summary>vfunc_4: the state is entered.</summary>
    public void Enter(long nowMs) { startMs = nowMs; running = true; }

    /// <summary>vfunc_5: the state is left.</summary>
    public void Exit() => running = false;

    /// <summary>Whether the pet is in the state as the port last saw it (<see cref="Sync"/>).</summary>
    public bool Entered { get; private set; }

    /// <summary>
    /// The frame's check of the pet's current state id: entering the state starts the timer, leaving it resets the timer.
    /// Returns whether the pet is in the state now.
    /// </summary>
    public bool Sync(bool inState, long nowMs)
    {
        if (inState != Entered)
        {
            Entered = inState;
            if (inState) Enter(nowMs); else Exit();
        }
        return inState;
    }

    /// <summary>
    /// The state change to another state at once (CStateManager::ChangeState runs the old state's vfunc_5 in the call,
    /// statemanager.cpp:301; e.g. OnTombstone's pet part, scenestategame.cpp:9655-9659, or a sync block of another state): a 0x30
    /// control that follows in the same frame enters the state anew at the next <see cref="Sync"/> and sends again, instead of
    /// being taken for the entry that is still on.
    /// </summary>
    public void LeaveNow()
    {
        if (!Entered) return;
        Entered = false;
        Exit();
    }

    /// <summary>
    /// vfunc_3: true when the Revival mode 3 packet goes out now: the timer ran out (and is reset) while the owner is dead and not
    /// revival blocked. An expired timer is reset whether or not the packet goes out.
    /// </summary>
    public bool Update(long nowMs, bool ownerDead, bool ownerRevivalBlocked)
    {
        if (!running || nowMs - startMs < PeriodMs) return false;
        running = false;
        return ownerDead && !ownerRevivalBlocked;
    }
}
