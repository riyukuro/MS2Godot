using Ms2.Net.Packets;

namespace Ms2.Ui.Skills;

/// <summary>The own pc's EP as the move states and the mount's dash read it (PCBase::FUN_141670a00(10), statemanager.cpp:788).</summary>
public static class RiderEp
{
    /// <summary>
    /// The own pc's EP as the move states read it: stat 10's current value (FUN_141670a00(10), the Stat packet's third block), not
    /// the HUD gauge, which an EP ball and a state's consume move on their own. Before any Stat has set the total (stat 10's
    /// total is 0) only the HUD's copy exists.
    /// </summary>
    public static long Current(long total, long current, long hud) => total > 0 ? current : hud;

    /// <summary><see cref="Current(long, long, long)"/> of the own character's decoded stat 10 (m_aStats0 / m_aStats2).</summary>
    public static long Of(MyCharacter me, long hud) => Current(me.Stats0[PlayerStat.Stamina], me.Stats2[PlayerStat.Stamina], hud);
}
