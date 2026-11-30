namespace Ms2.Net.Replay;

/// <summary>
/// Which state a riding pc's mount takes. PCBase::vfunc_59 (@0x14166c800, pcbase.cpp:1098-1111) of a pc in StateRide (0x21)
/// with a ridee (m_spB10) hands every state to the ridee's vfunc_59 and returns, so the pc stays in StateRide; the ridee's
/// CStateManager::ChangeState (statemanager.cpp:291-297) takes only the ids Ridee's constructor registers (ridee.cpp:365-374)
/// and StateNone, and returns on any other: the mount stays in the state it is in. This holds for every route that reaches
/// vfunc_59: OnUserState (scenestategame.cpp:5758), the stun buff (AdditionalCliList::FUN_1409713b0,
/// additionalcli_2.cpp:831), the hit reaction (pc.cpp:943), the trigger emotion, the death (MyPC::vfunc_137) and the revival
/// (OnRevival). MyPC::vfunc_59 and PC::vfunc_59 only add the status notice and the dead check (mypc.cpp:1239, pc.cpp:1189).
/// </summary>
public static class RideeState
{
    /// <summary>The ids Ridee's constructor registers (ridee.cpp:365-374: 1, 2, 4, 5, 6, 0x10, 0x1b, 0x16, 0x35, 0x46) and
    /// StateNone 0 (statemanager.cpp:197).</summary>
    public static readonly IReadOnlyList<int> Ids = new[] { 0, 1, 2, 4, 5, 6, 0x10, 0x16, 0x1b, 0x35, 0x46 };

    static readonly bool[] Registered = Make();
    static bool[] Make()
    {
        var r = new bool[256];
        foreach (int id in Ids) r[id] = true;
        return r;
    }

    /// <summary>The ridee's ChangeState takes <paramref name="state"/> (CStateManager m_states.Lookup, statemanager.cpp:295).</summary>
    public static bool Takes(int state) => state >= 0 && state < Registered.Length && Registered[state];

    /// <summary>
    /// The mount's state after the rider is given <paramref name="asked"/>: the asked id when the ridee registers it, else the
    /// state it was in (<paramref name="current"/>).
    /// </summary>
    public static int After(int current, int asked) => Takes(asked) ? asked : current;
}
