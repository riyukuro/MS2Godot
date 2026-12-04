using Ms2.Net.Packets;

namespace Ms2.Ui.Hud;

/// <summary>
/// The party rules the dungeon finder's two windows (UIDungeonControlCenter, UIDungeonSearchDialog) share: the level and gear score
/// their room lists are for, and CPartyManager::CanEnterDungeonRoom.
/// </summary>
public static class DungeonPartyRules
{
    /// <summary>The level and gear score the lists are for: in a party the lowest of the online members (GetMinMemberLevel @0x14162c0b0 and
    /// GetMinMemberGearScore @0x14162c1e0, partymanager.cpp:860-888: each loop takes a member's value while the minimum so far is 0, so a
    /// member's 0 only stays when no later member has more), else the player's. Null without a local player.</summary>
    public static (ushort Level, uint GearScore)? ListLevel(PartyBook book, Func<(ushort Level, uint GearScore)?> localPlayer)
    {
        if (localPlayer() is not { } me) return null;
        if (book == null || !book.IsInParty) return me;
        ushort level = 0;
        uint gear = 0;
        foreach (var m in book.Members)
        {
            if (m.Offline) continue;
            ushort l = (ushort)m.User.Level;
            uint gs = (uint)m.User.GearScore;
            if (level == 0) level = l;
            if (level > l) level = l;
            if (gear == 0) gear = gs;
            if (gear > gs) gear = gs;
        }
        return (level, gear);
    }

    /// <summary>CPartyManager::CanEnterDungeonRoom (@0x14162ac70, partymanager.cpp:561): alone the player's enter state is under 10; in a party
    /// every member's is. An unknown state counts as 0.</summary>
    public static bool CanEnterDungeonRoom(PartyBook book, uint roomId, Func<uint, int?> clearState, Func<long, uint, int?> memberClearState)
    {
        if (book == null || !book.IsInParty) return (clearState(roomId) ?? 0) < 10;
        foreach (var m in book.Members)
            if ((memberClearState(m.CharacterId, roomId) ?? 0) >= 10) return false;
        return true;
    }
}
