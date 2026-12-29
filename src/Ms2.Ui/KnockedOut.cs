namespace Ms2.Ui;

/// <summary>
/// The global client's knocked out player (PCBase::FUN_140bac4d0 @gms 0x140bac4d0, pcbase.cpp:1293): the state manager's current state is 0x42.
/// PCBase::IsDead there is IsDeadState() != 0 || FUN_140bac4d0() != 0 (pcbase.h:396), and the checks that refuse a dead player spell the
/// pair out where the Korean client calls IsDead(): the arcade entry (uiarcademaindialog.cpp:585), the guild pvp entry and mode 3
/// (guildmanager.cpp:1025, :1331) and the rank duel's cancel match (pvprankduelcomponent.cpp:458), all with the notice of common 0x279.
/// The Korean client has no such state: there the answer is the dead flag alone.
/// </summary>
public static class KnockedOut
{
    /// <summary>The state id.</summary>
    public const int StateId = 0x42;

    /// <summary>IsDeadState() != 0 || FUN_140bac4d0() != 0 on the global protocol, IsDead() on the Korean one.</summary>
    public static bool IsDead(bool dead, bool gms2, int curStateId) => dead || gms2 && curStateId == StateId;
}
