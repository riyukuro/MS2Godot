namespace Ms2.Net.Replay;

/// <summary>
/// PC::GetSwimAnimName (@0x14165e2a0, pc.cpp:3509-3527), which StateIdle's water idle, StateSwim and StateSwimDash ask of any PC
/// (FUN_1417b8370), the own one too: with a swim gem its CGemSwimData name, GetIdleAnimName "SwimIdle_{kf}" for 0x30,
/// GetDashAnimName "SwimDash_{kf}" for 0x32, GetRunAnimName "SwimRun_{kf}" for any other (itemgempropertytable.cpp:193-209); null
/// without one. The names are built once per gem.
/// </summary>
public sealed class SwimSequences
{
    string gem, idle, run, dash;

    /// <summary>The sequence of <paramref name="action"/> with the worn swim gem's "kf" (null: no gem), null for the action table's.</summary>
    public string Name(string kf, int action)
    {
        if (string.IsNullOrEmpty(kf)) return null;
        if (kf != gem)
        {
            gem = kf;
            idle = "SwimIdle_" + kf;
            run = "SwimRun_" + kf;
            dash = "SwimDash_" + kf;
        }
        return action == SwimEffects.IdleAction ? idle : action == SwimEffects.DashAction ? dash : run;
    }
}
