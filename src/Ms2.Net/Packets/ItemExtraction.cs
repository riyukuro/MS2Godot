// Layouts from the restored client: UIItemExtractionScrollDialog::vfunc_79 (@0x140e4a010, RecvOp GlamourAnvil) and its
// SendItemExtractionScroll (@0x140e4a4b0, uiitemextractionscrolldialog.cpp:277-287).
using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// Inbound GlamourAnvil (vfunc_79 @0x140e4a010): u8 result, then for 0 (the item is extracted): i64 the item's uid, i64 the
/// made item's uid, u16 the item's tries left, the made item's look (its proxy's vfunc_8: <see cref="EquipColor"/>) and its
/// transfer block (CItemTransfer::vfunc_2). 1 is a full inventory, 2 too few scrolls; any other result has no body.
/// </summary>
public sealed record ItemExtractionPacket(byte Result) {
    /// <summary>The result codes vfunc_79 tells apart.</summary>
    public const byte Ok = 0, InventoryFull = 1, LackScroll = 2;

    public long ItemUid { get; init; }
    public long ResultUid { get; init; }
    /// <summary>The item's tries left (SetExtractionCount of the unsigned i16).</summary>
    public ushort Count { get; init; }
    public EquipColor Color { get; init; }
    public ItemTransfer Transfer { get; init; }

    public static ItemExtractionPacket Read(ByteReader r) {
        byte result = r.ReadByte();
        if (result != Ok) return new ItemExtractionPacket(result);
        var p = new ItemExtractionPacket(result) { ItemUid = r.ReadLong(), ResultUid = r.ReadLong(), Count = (ushort)r.ReadShort() };
        var color = r.ReadEquipColor();
        var transfer = new ItemTransfer();
        ItemReader.ReadTransfer(r, transfer);
        return p with { Color = color, Transfer = transfer };
    }
}

/// <summary>Outbound ItemExtractionScroll (SendItemExtractionScroll @0x140e4a4b0, the confirm box's yes): i64 the scroll
/// (m_nScrollUid), i64 the item (m_nTargetUid).</summary>
public sealed record ItemExtractionScrollRequest(long ScrollUid, long ItemUid) : IOutPacket {
    public Outbound Op => Outbound.ItemExtractionScroll;
    public void Write(ByteWriter w) {
        w.WriteLong(ScrollUid);
        w.WriteLong(ItemUid);
    }
}
