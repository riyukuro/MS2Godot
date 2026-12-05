// Layouts from the restored client: UIItemSocketScrollDialog::OnItemSocketScrollPacket (@0x140f64a20, RecvOp 0xe3) and its
// readers FUN_140f67170 / FUN_140f672a0 / FUN_140f67650 (uiitemsocketscrolldialog.cpp:400-560), the stream codecs of
// itemsocketsystemutil.cpp (FUN_140629fa0 :798, FUN_14062a040 :807, FUN_14062a230 :1102) and SendItemSocketScroll (:519).
using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// Inbound ItemSocketScroll (OnItemSocketScrollPacket @0x140f64a20): u8 type, then
/// 0 (the scroll is used, FUN_140629fa0): i64 the scroll's uid, i32 the success chance in hundredths, u8 the slots it opens;
/// 2 (the slots opened): read by the open window with <see cref="ReadUsed"/>, the reader sits after the type;
/// 3 (FUN_140f67650): u8 type, i32 code.
/// </summary>
public sealed record ItemSocketScrollPacket(byte Type) {
    /// <summary>Type 0: Unk_SsdUidIntByte m_nUid.</summary>
    public long ScrollUid { get; init; }
    /// <summary>Type 0: m_nValue (the window keeps it / 100 as m_nProb).</summary>
    public uint Value { get; init; }
    /// <summary>Type 0: m_nByte, the slot count the scroll opens (m_nCount).</summary>
    public byte Count { get; init; }
    /// <summary>Type 3: the error's type and code.</summary>
    public byte ErrorType { get; init; }
    public int Code { get; init; }

    public static ItemSocketScrollPacket Read(ByteReader r) {
        byte type = r.ReadByte();
        var p = new ItemSocketScrollPacket(type);
        switch (type) {
            case 0: return p with { ScrollUid = r.ReadLong(), Value = (uint)r.ReadInt(), Count = r.ReadByte() };
            case 3: return p with { ErrorType = r.ReadByte(), Code = r.ReadInt() };
            default: return p;
        }
    }

    /// <summary>
    /// FUN_14062a230 (@0x14062a230, itemsocketsystemutil.cpp:1102), type 2's body: nothing is read while the window holds no
    /// item or the item has no socket (<paramref name="itemUid"/> 0). Else u8 flag (1 = true), i64 uid, u8 the slot count;
    /// with the flag and the uid the window's item: i32 the transfer count (SetTransferCount) and the socket
    /// (CItemSocket::ReadFromStream).
    /// </summary>
    public static ItemSocketScrollUsed ReadUsed(ByteReader r, long itemUid) {
        if (itemUid == 0) return default;
        bool flag = r.ReadByte() == 1;
        long uid = r.ReadLong();
        byte count = r.ReadByte();
        if (!flag || uid != itemUid) return new ItemSocketScrollUsed(flag, uid, count, false, 0, null);
        int transfer = r.ReadInt();
        return new ItemSocketScrollUsed(flag, uid, count, true, transfer, ItemReader.ReadSocket(r));
    }
}

/// <summary>Unk_SsdItemOne as FUN_14062a230 fills it: the flag, the uid, the byte, and with <see cref="HasSocket"/> the item's
/// new transfer count and socket.</summary>
public readonly record struct ItemSocketScrollUsed(bool Flag, long Uid, byte Count, bool HasSocket, int TransferCount, ItemSocket Socket);

/// <summary>Outbound ItemSocketScroll (SendItemSocketScroll @0x140f670e0): u8 1, then FUN_14062a040: i64 the item, i64 the scroll.</summary>
public sealed record ItemSocketScrollRequest(long ItemUid, long ScrollUid) : IOutPacket {
    public Outbound Op => Outbound.ItemSocketScroll;
    public void Write(ByteWriter w) {
        w.WriteByte(1);
        w.WriteLong(ItemUid);
        w.WriteLong(ScrollUid);
    }
}
