using Ms2.Net.Packets;

namespace Ms2.Ui.Items;

/// <summary>
/// CItemSocketScrollData (itemsocketscrolldata.cpp): one &lt;scroll&gt; row of Table/itemSocketScroll.xml as
/// CItemSocketScrollData::Read (@0x140624810) reads it: type (XmlValue, the number), minLv and maxLv (unsigned short), the slot
/// and rank lists (XmlTokenList) and tradableCountDeduction. The row's usePart is read and dropped there: m_nUnk1c keeps the
/// constructor's 1 (<see cref="ItemSocketScroll.UsePart"/>).
/// </summary>
public sealed record ItemSocketScrollData(int Type, int LevelMin, int LevelMax, uint[] Slots, uint[] Ranks, bool TradableCountDeduction);

/// <summary>The socket scroll checks of commonfiles/itemsocketsystemutil.cpp and the CItemSocket counts (itemsocket.cpp).</summary>
public static class ItemSocketScroll
{
    /// <summary>ITEM_SOCKET_SCROLL_TYPE_1: the scroll opens slots.</summary>
    public const int TypeUnlock = 1;
    /// <summary>m_nUnk1c, the parts a row may be used on: 1 the game item, 2 the outfit (skin). Every row holds 1.</summary>
    public const int UsePart = 1;
    /// <summary>The codes of <see cref="Check"/>: no item, no scroll row, the socket is off for the item, every slot open, the
    /// slot, the rank, the level, the part.</summary>
    public const int Ok = 0, InvalidTarget = 1, InvalidScroll = 2, Disabled = 3, AllOpen = 4, WrongSlot = 5, WrongRank = 6,
        WrongLevel = 7, WrongPart = 8;

    /// <summary>
    /// FUN_140627450 (@0x140627450, itemsocketsystemutil.cpp:295): whether the scroll can open slots on the item. In order: no
    /// item 1, no row 2, no data 1; the part (FUN_140627930 :336: HasSkinType 2 else 1, against m_nUnk1c) 8; the equip subtype
    /// not in the slot list 5; the rarity not in the rank list 6; the level limit below minLv (maxLv 0) or outside minLv-maxLv 7;
    /// no socket or <see cref="CanUseSocket"/> false 3; no slot at all 3; no locked slot left (GetLockedSlotCount) 4. Else 0.
    /// </summary>
    public static int Check(Item item, ItemSocketScrollData row, Func<int, bool> featureOn)
    {
        if (item == null) return InvalidTarget;
        if (row == null) return InvalidScroll;
        var d = item.Data;
        if (d == null) return InvalidTarget;
        if ((UsePart & (d.HasSkinType ? 2 : 1)) == 0) return WrongPart;
        if (Array.IndexOf(row.Slots, (uint)d.EquipSubtype) == -1) return WrongSlot;
        if (Array.IndexOf(row.Ranks, (uint)item.Rarity) == -1) return WrongRank;
        int level = d.LevelLimit;
        if (row.LevelMax == 0 ? level < row.LevelMin : level < row.LevelMin || level > row.LevelMax) return WrongLevel;
        var socket = item.Record?.Socket;
        if (socket == null || !CanUseSocket(item, featureOn)) return Disabled;
        if (socket.MaxSlot == 0) return Disabled;
        if (LockedSlotCount(socket) == 0) return AllOpen;
        return Ok;
    }

    /// <summary>
    /// CItem::FUN_140529560 (@0x140529560, item.cpp:2085): feature 0x2e on, the data present, a socket subtype
    /// (CItemData::FUN_14053e940, itemdata.cpp:1468: an equip; a skin item 0xc-0x12, 0x14 or 0x16, else 0xc, 0x13 or 0x14), not an
    /// item with an expiry (FUN_140525c60) unless it has a socketDataId, and m_98 0. m_98 is set only by CItem::FUN_140529210
    /// (item.cpp:898), which nothing calls in the restored client, so it is 0 here.
    /// </summary>
    public static bool CanUseSocket(Item item, Func<int, bool> featureOn)
    {
        if (!featureOn(Feature.ItemSocketSystem)) return false;
        var d = item?.Data;
        if (d == null) return false;
        if (!d.IsEquip) return false;
        bool subtype = d.HasSkinType ? d.EquipSubtype is (>= 0xc and <= 0x12) or 0x14 or 0x16 : d.EquipSubtype is 0xc or 0x13 or 0x14;
        if (!subtype) return false;
        if (item.ExpiryTime > 0 && d.SocketDataId == 0) return false;
        return true;
    }

    /// <summary>CItemSocket::GetLockedSlotCount (itemsocket.cpp:370): the most slots less the open ones, 0 when fewer.</summary>
    public static int LockedSlotCount(ItemSocket socket) => socket.MaxSlot < socket.Gems.Count ? 0 : socket.MaxSlot - socket.Gems.Count;

    /// <summary>CItemSocket::CanExpandSlotsTo (itemsocket.cpp:641): a socket with slots whose open count is below the wanted
    /// count (at most the most slots).</summary>
    public static bool CanExpandSlotsTo(ItemSocket socket, int count)
    {
        if (socket.MaxSlot == 0) return false;
        return Math.Min(socket.MaxSlot, count) > socket.Gems.Count;
    }
}
