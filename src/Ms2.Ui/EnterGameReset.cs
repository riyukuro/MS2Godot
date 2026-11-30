using Ms2.Net.Packets;
using Ms2.Ui.Guide;

namespace Ms2.Ui;

/// <summary>
/// What WorldService FUN_141bca1e0 (@0x141bca1e0, worldservice_1.cpp:794-800) drops before a character's start request:
/// UIServerListDialog::EnterGame (@0x141ad2c50, uiserverlistdialog.cpp:634) runs it before it sends the character
/// management select. Besides m_2b8 (the game start the first own sync waits on, kept by the live session) it clears the
/// guide's saved steps and cleared events (CGuideManager::ClearStates @0x14138b3a0) and stops the individual damage meter's
/// group (CBattleRecordManager::StopGroup(0) @0x140a03fe0). Both managers are process singletons in the client, so without
/// this the next character entered in the same process starts with the last one's tutorial steps (the tutorial field's
/// events up to its saved step count as cleared, and the chain jumps ahead) and with its meter's running time and tallies.
/// </summary>
public static class EnterGameReset
{
    /// <summary>The guide's ClearStates and the record manager's StopGroup(0), in the client's order; a null manager is skipped.</summary>
    public static void Apply(GuideManager guide, BattleRecordManager records)
    {
        guide?.ClearStates();
        records?.StopGroup(BattleRecordGroup.Individual);
    }
}
