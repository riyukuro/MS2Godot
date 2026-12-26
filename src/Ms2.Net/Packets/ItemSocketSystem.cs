// Layouts from the restored client: UIItemSocketSystemDialog's packet handler (@0x140f69b50, RecvOp 0xde) hands the body to
// the open page's reader (uiitemsocketsystemdialog.cpp, each page's vfunc_5), and the page sends go through
// SendItemSocketSystem (@0x14062abb0). The stream codecs are in itemsocketsystemutil.cpp (FUN_1406297e0 / FUN_140628c80 and
// the rest, cited per record below).
using System.Collections.Generic;
using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>The u8 operation ItemSocketSystem packets start with (the page vfunc_5 switch; the sends' first byte).</summary>
public static class ItemSocketSystemOp {
    public const byte Unlock = 0, UnlockResult = 1, StageUnlock = 2, StageUnlockResult = 3, GemUpgrade = 4, GemUpgradeResult = 5,
        StageGemUpgrade = 6, StageGemUpgradeResult = 7, EquipGem = 8, EquipGemResult = 9, UnequipGem = 10, UnequipGemResult = 11,
        Transfer = 12, TransferResult = 13, Refresh = 16, Error = 18;
}

/// <summary>
/// Inbound ItemSocketSystem (0xde), read by the open page's vfunc_5 after the u8 operation:
/// 1 (FUN_140629140): u8 valid, i64 uid; when valid u8 the opened slot, the socket (CItemSocket::ReadFromStream), bool + the
///   item transfer (CItemTransfer::vfunc_2);
/// 3 and 7 (FUN_140629d60): i64 the equipment uid, u8 the slot (0xff: none), i64 the item uid, f32 the success rate;
/// 5 (FUN_140629a30): i64 the equipment uid, u8 slot, u8 success, u8 the grade, i64 the gem uid, bool + the gem;
/// 9 (FUN_140628a00): i64 item uid, u8 slot, bool + the gem;
/// 11 (FUN_140628be0): i64 item uid, u8 slot, i64 the gem item's uid (the GMS2 server's UnequipGemstone writes no gem uid;
///   the gem item comes back through its own item add);
/// 13 (FUN_1406295b0): i64 uid, socket, i64 uid, socket, bool + the second item's transfer;
/// 16: nothing (the pages refresh their ingredient counts);
/// 18 (vfunc_8 @0x140f6c930): u8 the operation, i32 the result code.
/// </summary>
public sealed record ItemSocketSystemPacket(byte Op) {
    /// <summary>1, 3, 5, 7, 9, 11: the equipment uid (3: always 0 from the server, the staged item is <see cref="ItemUid"/>);
    /// 13: the source.</summary>
    public long Uid { get; init; }
    /// <summary>1: m_bValid.</summary>
    public bool Valid { get; init; }
    /// <summary>1: the slot just opened; 3, 5, 7, 9, 11: the gem slot (0xff for a gem in the bag).</summary>
    public byte Slot { get; init; }
    /// <summary>1: the socket after the unlock; 13: the source's socket.</summary>
    public ItemSocket Socket { get; init; }
    /// <summary>1 and 13: the transfer block when present (13: of the target).</summary>
    public ItemTransfer Transfer { get; init; }
    /// <summary>3: the staged item; 5, 7: the gem item; 11: the gem item now in the bag (0 when the server does not name it).</summary>
    public long ItemUid { get; init; }
    /// <summary>3 and 7: the success rate.</summary>
    public float Rate { get; init; }
    /// <summary>5: the upgrade worked.</summary>
    public bool Success { get; init; }
    /// <summary>5: the gem grade byte.</summary>
    public byte Grade { get; init; }
    /// <summary>5 and 9: the gem when present.</summary>
    public SocketGem Gem { get; init; }
    /// <summary>13: the target and its socket.</summary>
    public long TargetUid { get; init; }
    public ItemSocket TargetSocket { get; init; }
    /// <summary>18: the request's operation and the result code.</summary>
    public byte ErrorOp { get; init; }
    public int Result { get; init; }

    public static ItemSocketSystemPacket Read(ByteReader r, ProtocolProfile profile = null) {
        byte op = r.ReadByte();
        var p = new ItemSocketSystemPacket(op);
        switch (op) {
            case ItemSocketSystemOp.UnlockResult: {
                bool valid = r.ReadByte() != 0;
                p = p with { Valid = valid, Uid = r.ReadLong() };
                if (valid) {
                    p = p with { Slot = r.ReadByte(), Socket = ItemReader.ReadSocket(r) };
                    if (r.ReadBool()) { var t = new ItemTransfer(); ItemReader.ReadTransfer(r, t); p = p with { Transfer = t }; }
                }
                break;
            }
            case ItemSocketSystemOp.StageUnlockResult:
            case ItemSocketSystemOp.StageGemUpgradeResult:
                p = p with { Uid = r.ReadLong(), Slot = r.ReadByte(), ItemUid = r.ReadLong(), Rate = r.ReadFloat() };
                break;
            case ItemSocketSystemOp.GemUpgradeResult:
                p = p with { Uid = r.ReadLong(), Slot = r.ReadByte(), Success = r.ReadByte() != 0, Grade = r.ReadByte(), ItemUid = r.ReadLong() };
                if (r.ReadBool()) p = p with { Gem = ItemReader.ReadSocketGem(r) };
                break;
            case ItemSocketSystemOp.EquipGemResult:
                p = p with { Uid = r.ReadLong(), Slot = r.ReadByte() };
                if (r.ReadBool()) p = p with { Gem = ItemReader.ReadSocketGem(r) };
                break;
            case ItemSocketSystemOp.UnequipGemResult:
                p = p with { Uid = r.ReadLong(), Slot = r.ReadByte() };
                // A server may leave the gem out; without this the whole answer was lost.
                if (profile?.IsGms2 != true && r.Available >= sizeof(long)) p = p with { ItemUid = r.ReadLong() };
                break;
            case ItemSocketSystemOp.TransferResult: {
                p = p with { Uid = r.ReadLong(), Socket = ItemReader.ReadSocket(r), TargetUid = r.ReadLong(), TargetSocket = ItemReader.ReadSocket(r) };
                if (r.ReadBool()) { var t = new ItemTransfer(); ItemReader.ReadTransfer(r, t); p = p with { Transfer = t }; }
                break;
            }
            case ItemSocketSystemOp.Refresh:
                break;
            case ItemSocketSystemOp.Error:
                p = p with { ErrorOp = r.ReadByte(), Result = r.ReadInt() };
                break;
            default:
                return p;   // the pages' vfunc_5 switch has no other case and reads nothing more
        }
        r.ExpectEnd("ItemSocketSystem");
        return p;
    }
}

/// <summary>Mode 0, SocketUnlockPage::RequestUnlock (SendItemSocketSystemMode0 @0x140f82f20, FUN_140628c80): i64 the item, u8 the
/// count, then each ingredient equipment's uid (0 for an empty pick). The ingredients go only with an item that takes them
/// (FUN_140627c10); otherwise the count is 0.</summary>
public sealed record ItemSocketUnlockRequest(long ItemUid, IReadOnlyList<long> Ingredients) : IOutPacket {
    public Outbound Op => Outbound.ItemSocketSystem;
    public void Write(ByteWriter w) {
        w.WriteByte(ItemSocketSystemOp.Unlock);
        w.WriteLong(ItemUid);
        int n = Ingredients?.Count ?? 0;
        w.WriteByte((byte) n);
        for (int i = 0; i < n; i++) w.WriteLong(Ingredients[i]);
    }
}

/// <summary>Mode 2, SocketUnlockPage::SelectSourceItem (@0x140f7ef70): i64 0,
/// u8 0xff, i64 the item (the layout FUN_140629d60 reads back).</summary>
public sealed record ItemSocketStageUnlockRequest(long ItemUid) : IOutPacket {
    public Outbound Op => Outbound.ItemSocketSystem;
    public void Write(ByteWriter w) { w.WriteByte(ItemSocketSystemOp.StageUnlock); w.WriteLong(0); w.WriteByte(0xFF); w.WriteLong(ItemUid); }
}

/// <summary>Modes 4 (the upgrade, @0x140f76970, FUN_1406298b0) and 6 (the stage, @0x140f764b0, FUN_140629c50): i64 the
/// equipment holding the gem (0 for a gem in the bag), u8 its slot (0xff in the bag), i64 the gem item.</summary>
public sealed record ItemSocketGemUpgradeRequest(bool Stage, long EquipUid, byte Slot, long GemUid) : IOutPacket {
    public Outbound Op => Outbound.ItemSocketSystem;
    public void Write(ByteWriter w) {
        w.WriteByte(Stage ? ItemSocketSystemOp.StageGemUpgrade : ItemSocketSystemOp.GemUpgrade);
        w.WriteLong(EquipUid); w.WriteByte(Slot); w.WriteLong(GemUid);
    }
}

/// <summary>Mode 8, the manage page's equip and the swap page's re-equip (FUN_140628840): i64 the equipment, i64 the gem item,
/// u8 the slot.</summary>
public sealed record ItemSocketEquipGemRequest(long ItemUid, long GemUid, byte Slot) : IOutPacket {
    public Outbound Op => Outbound.ItemSocketSystem;
    public void Write(ByteWriter w) { w.WriteByte(ItemSocketSystemOp.EquipGem); w.WriteLong(ItemUid); w.WriteLong(GemUid); w.WriteByte(Slot); }
}

/// <summary>Mode 10, the manage page's remove (gem uid 0) and the swap page's per-slot remove (FUN_140628b70): i64 the
/// equipment, u8 the slot, i64 the gem.</summary>
public sealed record ItemSocketUnequipGemRequest(long ItemUid, byte Slot, long GemUid) : IOutPacket {
    public Outbound Op => Outbound.ItemSocketSystem;
    public void Write(ByteWriter w) { w.WriteByte(ItemSocketSystemOp.UnequipGem); w.WriteLong(ItemUid); w.WriteByte(Slot); w.WriteLong(GemUid); }
}

/// <summary>Mode 12, SocketTransferPage::RequestTransfer (@0x140c53fc0, FUN_140629340): i64 the source, i64 the target.</summary>
public sealed record ItemSocketTransferRequest(long SourceUid, long TargetUid) : IOutPacket {
    public Outbound Op => Outbound.ItemSocketSystem;
    public void Write(ByteWriter w) { w.WriteByte(ItemSocketSystemOp.Transfer); w.WriteLong(SourceUid); w.WriteLong(TargetUid); }
}
