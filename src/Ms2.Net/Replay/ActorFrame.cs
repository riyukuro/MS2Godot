namespace Ms2.Net.Replay;

/// <summary>An actor's (or a group of actors') part of a frame that <see cref="ActorFrame.Run"/> orders.</summary>
public interface IActorFrame
{
    /// <summary>The state manager's Update: the running state's vfunc_3 / vfunc_9 (CStateManager::Update, statemanager.cpp:220-276),
    /// which reads the buff list's stun as its last update left it (StateStun::vfunc_3, statestun.cpp:127-128).</summary>
    void StateFrame();
    /// <summary>The actor's AdditionalCliList::Update (@0x140970420, additionalcli_2.cpp:447-452): its effects, the sum of a
    /// changed list (which clears the stun), then FUN_1409713b0's stun latch and StateStun entry.</summary>
    void BuffUpdate();
}

/// <summary>
/// PCBase::vfunc_53 (@0x141679450, pcbase.cpp:3727-3743), every pc's and npc's frame (PC::vfunc_53 pc.cpp:4436 and CNpc::vfunc_53
/// unit_14108e1e0_npcactorandvibrate.cpp:2349-2352 call it): the state manager's Update (:3730) first, the buff list's
/// (m_unk_748.Update, :3742) last. So a stun the list lets go of in a frame ends the state in the next frame's state frame, and
/// a StateStun that its own frame left (a snare's or vomit's sequence end) is entered again by the buff in the same frame.
/// Only the actor's own list is read by its state, so one pass of every state frame, then one of every list, keeps the order.
/// </summary>
public static class ActorFrame
{
    public static void Run<T>(ref T actor) where T : struct, IActorFrame
    {
        actor.StateFrame();
        actor.BuffUpdate();
    }
}
