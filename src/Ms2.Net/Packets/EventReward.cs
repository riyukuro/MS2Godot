// The EventReward send (SendOp::EventReward 0x97) as UICommunityDialog's OnVIPGMClick (client/ms2/uibuddyeventlistener.cpp,
// vfunc_28 @0x1418d3d70) writes it.
using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>EventReward: u8 mode, u8 value. OnVIPGMClick sends mode 5, value 1; what the server does with it is
/// STILL-OPEN.</summary>
public sealed record EventRewardRequest(byte Mode, byte Value) : IOutPacket {
    public Outbound Op => Outbound.EventReward;
    public void Write(ByteWriter w) { w.WriteByte(Mode); w.WriteByte(Value); }
}

/// <summary>SendOp::EventReward from the event item box dialog's request button (UIItemEventOpenBoxDialog::SendEventReward
/// @0x140e48600, uiitemeventopenboxdialog.cpp:226): u8 2 and nothing else.</summary>
public sealed record EventRewardBoxRequest() : IOutPacket {
    public const byte Mode = 2;
    public Outbound Op => Outbound.EventReward;
    public void Write(ByteWriter w) => w.WriteByte(Mode);
}

/// <summary>SendOp::EventReward from the stamp board's reward button (UIStampEventDialog::SendEventRewardMode0 @0x140ed8e60,
/// uistampeventdialog.cpp): u8 0, i32 the stamp count of the reward, u8 whether it is the special row. STILL-OPEN: the server's answer
/// is not handled by any recovered handler.</summary>
public sealed record StampRewardRequest(int Count, bool Special) : IOutPacket {
    public const byte Mode = 0;
    public Outbound Op => Outbound.EventReward;
    public void Write(ByteWriter w) { w.WriteByte(Mode); w.WriteInt(Count); w.WriteByte((byte)(Special ? 1 : 0)); }
}

/// <summary>SendOp::EventReward from the stamp board's complete reward button (SendEventRewardMode1 @0x140ed8f50): u8 1 and nothing else.</summary>
public sealed record StampCompleteRewardRequest() : IOutPacket {
    public const byte Mode = 1;
    public Outbound Op => Outbound.EventReward;
    public void Write(ByteWriter w) => w.WriteByte(Mode);
}

/// <summary>SendOp::EventReward from the time run dialog's final reward button (UITimeRunEventDialog vfunc_28 "onClickFinalReward" @0x140ee2b30,
/// uitimeruneventdialog.cpp): u8 3 and nothing else; sent only while the event's final reward was not claimed (attend value 0x5dc). The server's
/// answer is the EventReward grant of mode 3.</summary>
public sealed record TimeRunFinalRewardRequest() : IOutPacket {
    public const byte Mode = 3;
    public Outbound Op => Outbound.EventReward;
    public void Write(ByteWriter w) => w.WriteByte(Mode);
}

/// <summary>SendOp::EventReward from the time run dialog's distance reward ("onClickReward"): u8 4, i32 the reward's distance key; sent only for
/// the next unclaimed key (GetNextRewardKey of the claimed value 0x5dd). The server's answer is the EventReward grant of mode 4.</summary>
public sealed record TimeRunRewardRequest(int Key) : IOutPacket {
    public const byte Mode = 4;
    public Outbound Op => Outbound.EventReward;
    public void Write(ByteWriter w) { w.WriteByte(Mode); w.WriteInt(Key); }
}

/// <summary>SendOp::EventReward from the collect item group window's receive button (UICollectItemGroupEventDialog::OnReceive @0x140be8ba0,
/// uicollectitemgroupeventdialog.cpp): u8 0x13, i32 the event id; sent through SendPacketThrottled (key 0x13, 1000 ms) and only while every
/// condition item is held.</summary>
public sealed record CollectItemGroupRewardRequest(int EventId) : IOutPacket {
    public const byte Mode = 0x13;
    public Outbound Op => Outbound.EventReward;
    public void Write(ByteWriter w) { w.WriteByte(Mode); w.WriteInt(EventId); }
}

/// <summary>RecvOp::EventReward (UIItemEventOpenBoxDialog::FUN_140e47f10 @0x140e47f10, :120-): u8 result; result 2 carries a bool
/// (false shows the failure notice) and closes the dialog. Other results are not read.</summary>
public sealed record EventRewardMessage(byte Result, bool Ok) {
    public static EventRewardMessage Read(ByteReader r)
    {
        byte result = r.ReadByte();
        return new(result, result == 2 && r.ReadBool());
    }
}

/// <summary>RecvOp::EventReward, the item-list modes of CSceneStateGame::OnEventReward (@0x141735dd0, scenestategame.cpp:9025): u8 mode.
/// Modes 0, 1 and 0x17: i32 count, then (i32 item id, u16 value) per entry. Modes 3 and 4: one (i32 item id, u16 value). Each pair is
/// the reward notice's FUN_141abf6e0(itemId, value). The stamp board (0, 1) refreshes after the notices and the time run event (3, 4)
/// opens its reward dialog; the long term attend modes (0x19-0x1b) carry no payload and are an empty grant. The gallery's modes
/// (UIGalleryEventDialog FUN_140c17200 @0x140c17200): 7 and 8 carry the u8 index of the card (<see cref="EventRewardGrant.Index"/>), 9 an item list like mode 0.
/// The snowman's modes (UISnowmanEventDialog FUN_140e96c50 @0x140e96c50) 12 and 13 are item lists like mode 0. Mode 2 is the item box (<see cref="EventRewardMessage"/>); <see cref="Read"/> returns null for it.</summary>
public sealed record EventRewardGrant(byte Mode, IReadOnlyList<(int ItemId, int Value)> Items, int Index = 0) {
    public static EventRewardGrant Read(ByteReader r)
    {
        byte mode = r.ReadByte();
        var items = new List<(int, int)>();
        int index = 0;
        switch (mode)
        {
            case 0: case 1: case 9: case 12: case 13: case 0x17:
            {
                int count = r.ReadInt();
                for (int i = 0; i < count && i < 4096; i++) items.Add((r.ReadInt(), (ushort)r.ReadShort()));
                break;
            }
            case 3: case 4:
                items.Add((r.ReadInt(), (ushort)r.ReadShort()));
                break;
            case 7: case 8:                      // the gallery's card opened / card quest reward claimed: the card's index
                index = r.ReadByte();
                break;
            case 0x19: case 0x1a: case 0x1b:     // the long term attend dialog's modes: no payload is read (FUN_140c6bac0)
                break;
            default: return null;
        }
        return new EventRewardGrant(mode, items, index);
    }
}

/// <summary>SendOp::EventReward from the long term attend dialog's reward button (UILongTermAttendGiftDialog::SendEventRewardMode25,
/// uilongtermattendgiftdialog.cpp): u8 0x19, i32 the attended day of the reward; sent only for a day whose state is 1 (attended, not claimed).</summary>
public sealed record LongTermAttendRewardRequest(int Day) : IOutPacket {
    public const byte Mode = 0x19;
    public Outbound Op => Outbound.EventReward;
    public void Write(ByteWriter w) { w.WriteByte(Mode); w.WriteInt(Day); }
}

/// <summary>SendOp::EventReward from the long term attend dialog's attendance button (OnClickAttendance and SendEventRewardMode26):
/// u8 0x1a, u8 whether the missed day is bought with merat.</summary>
public sealed record LongTermAttendRequest(bool UseMerat) : IOutPacket {
    public const byte Mode = 0x1a;
    public Outbound Op => Outbound.EventReward;
    public void Write(ByteWriter w) { w.WriteByte(Mode); w.WriteByte((byte)(UseMerat ? 1 : 0)); }
}

/// <summary>SendOp::EventReward from the long term attend dialog's game start call (SendEventRewardMode27): u8 0x1b and nothing else; the
/// server answers with the dialog's refresh (mode 0x1b).</summary>
public sealed record LongTermAttendSyncRequest() : IOutPacket {
    public const byte Mode = 0x1b;
    public Outbound Op => Outbound.EventReward;
    public void Write(ByteWriter w) => w.WriteByte(Mode);
}

/// <summary>SendOp::EventReward from the gallery's card (UIGalleryEventDialog::SendEventRewardMode7, uigalleryeventdialog.cpp): u8 7, u8 the index of
/// the card; sent only while an event runs, fewer cards than the event's limit are opened (user value 0x640) and the index is a card.</summary>
public sealed record GalleryCardOpenRequest(byte Index) : IOutPacket {
    public const byte Mode = 7;
    public Outbound Op => Outbound.EventReward;
    public void Write(ByteWriter w) { w.WriteByte(Mode); w.WriteByte(Index); }
}

/// <summary>SendOp::EventReward from the gallery's card quest reward button (SendEventRewardMode8): u8 8, u8 the index of the card.</summary>
public sealed record GalleryQuestRewardRequest(byte Index) : IOutPacket {
    public const byte Mode = 8;
    public Outbound Op => Outbound.EventReward;
    public void Write(ByteWriter w) { w.WriteByte(Mode); w.WriteByte(Index); }
}

/// <summary>SendOp::EventReward from the gallery's board reward button (SendEventRewardMode9): u8 9 and nothing else; sent only once every card's
/// quest is rewarded and the board reward was not received (user value 0x641).</summary>
public sealed record GalleryBoardRewardRequest() : IOutPacket {
    public const byte Mode = 9;
    public Outbound Op => Outbound.EventReward;
    public void Write(ByteWriter w) => w.WriteByte(Mode);
}

/// <summary>SendOp::EventReward from the snowman window's daily complete reward (UISnowmanEventDialog::SendEventRewardMode12 @0x140e95be0,
/// uisnowmaneventdialog.cpp:350): u8 12, u8 the index of the snowman; sent only for an index of the running event.</summary>
public sealed record SnowmanDailyRewardRequest(byte Index) : IOutPacket {
    public const byte Mode = 12;
    public Outbound Op => Outbound.EventReward;
    public void Write(ByteWriter w) { w.WriteByte(Mode); w.WriteByte(Index); }
}

/// <summary>SendOp::EventReward from the snowman window's accumulated complete reward (SendEventRewardMode13 @0x140e95d90, :367): u8 13, u8 the
/// index of the snowman.</summary>
public sealed record SnowmanAccumRewardRequest(byte Index) : IOutPacket {
    public const byte Mode = 13;
    public Outbound Op => Outbound.EventReward;
    public void Write(ByteWriter w) { w.WriteByte(Mode); w.WriteByte(Index); }
}
