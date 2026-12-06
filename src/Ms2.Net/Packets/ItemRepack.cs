// Layouts from the restored client: UIItemRePackingScrollDialog::OnRePackingScrollPacket (@0x140f62020, RecvOp ItemRepackage),
// its readers FUN_140f62200 and FUN_140f625e0 (uiitemrepackingscrolldialog.cpp), and the window's vfunc_28 send (@0x140f61b60).
using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// Inbound ItemRepackage (OnRePackingScrollPacket @0x140f62020): u8 type, then
/// 0 (the scroll is used): i64 the scroll's uid;
/// 2 (the item is repacked, FUN_140f62200): read by the open window with <see cref="ReadRepackedHead"/>, the reader sits after the type;
/// 3 (FUN_140f625e0): u8 flag, i32 code.
/// </summary>
public sealed record ItemRepackPacket(byte Type) {
    /// <summary>Type 0: the scroll the window opens for (m_nOwner).</summary>
    public long ScrollUid { get; init; }
    /// <summary>Type 3: the flag and the code (0 shows nothing).</summary>
    public byte Flag { get; init; }
    public int Code { get; init; }

    public static ItemRepackPacket Read(ByteReader r) {
        byte type = r.ReadByte();
        var p = new ItemRepackPacket(type);
        switch (type) {
            case 0: return p with { ScrollUid = r.ReadLong() };
            case 3: return p with { Flag = r.ReadByte(), Code = r.ReadInt() };
            default: return p;
        }
    }

    /// <summary>
    /// FUN_140f62200 (@0x140f62200), type 2's head: i16 the result, and only for result 0 the i64 item uid (any other result
    /// stops there, nothing more is read); the item's body (CItem::ReadFromStream into the held item) follows and is read by
    /// the caller for a held item.
    /// </summary>
    public static (short Result, long Uid) ReadRepackedHead(ByteReader r)
    {
        short result = r.ReadShort();
        return (result, result == 0 ? r.ReadLong() : 0);
    }
}

/// <summary>Outbound ItemRepack (vfunc_28 "onRePacking" @0x140f61b60): u8 1, i64 the scroll (m_nOwner), i64 the item.</summary>
public sealed record ItemRepackRequest(long ScrollUid, long ItemUid) : IOutPacket {
    public Outbound Op => Outbound.ItemRepack;
    public void Write(ByteWriter w) {
        w.WriteByte(1);
        w.WriteLong(ScrollUid);
        w.WriteLong(ItemUid);
    }
}
