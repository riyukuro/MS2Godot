using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>Layouts from UIItemExtractionScrollDialog::vfunc_79 (@0x140e4a010, RecvOp GlamourAnvil) and its
/// SendItemExtractionScroll (@0x140e4a4b0, uiitemextractionscrolldialog.cpp:277-287).</summary>
public class ItemExtractionPacketTests {
    static ByteReader Reader(ByteWriter w) => new(w.Buffer.AsSpan(0, w.Length).ToArray());

    [Test] public void OpcodesMatchBothClients() {
        // KMS2 RecvOp GlamourAnvil 0x107 / SendOp ItemExtractionScroll 0xa0 (commonfiles/opcodes.h); GMS2 upstream 0x109 / 0xa1
        Assert.That(((ushort)Inbound.GlamourAnvil, (ushort)Outbound.ItemExtractionScroll), Is.EqualTo(((ushort)0x107, (ushort)0xA0)));
        Assert.That((ProtocolProfile.Gms2.Number(Inbound.GlamourAnvil), ProtocolProfile.Gms2.Number(Outbound.ItemExtractionScroll)),
            Is.EqualTo(((ushort)0x109, (ushort)0xA1)));
    }

    [Test] public void ExtractedReadsBothItemsTheTriesTheLookAndTheTransfer() {
        var color = new EquipColor(new Rgba(1, 2, 3, 4), new Rgba(5, 6, 7, 8), new Rgba(9, 10, 11, 12), 3, 40);
        var w = new ByteWriter(); w.WriteByte(0); w.WriteLong(11); w.WriteLong(22); w.WriteShort(-2);
        w.WriteEquipColor(color);
        // the transfer block: i32 rule, bool, i32 count, i32 max, u8 break refused, u8 socket transfer, bool binding + i64 + name
        w.WriteInt(5); w.WriteBool(true); w.WriteInt(1); w.WriteInt(2); w.WriteByte(1); w.WriteByte(0);
        w.WriteBool(true); w.WriteLong(77); w.WriteUnicodeString("Ab");
        var r = Reader(w); var p = ItemExtractionPacket.Read(r);
        Assert.That((p.Result, p.ItemUid, p.ResultUid, p.Count, p.Color, r.Available),
            Is.EqualTo(((byte)0, 11L, 22L, (ushort)0xFFFE, color, 0)), "the tries are the unsigned i16");
        var t = p.Transfer;
        Assert.That((t.Rule, t.TransferFlag38, t.Count, t.Max, t.BreakDisabled, t.SocketTransferEnabled, t.HasBinding, t.BindingId, t.BindingName),
            Is.EqualTo((5, true, 1, 2, true, false, true, 77L, "Ab")));
    }

    [TestCase((byte)1)] [TestCase((byte)2)] [TestCase((byte)7)]
    public void OtherResultsHaveNoBody(byte result) {
        var w = new ByteWriter(); w.WriteByte(result);
        var r = Reader(w); var p = ItemExtractionPacket.Read(r);
        Assert.That((p.Result, p.ItemUid, p.Transfer, r.Available), Is.EqualTo((result, 0L, (ItemTransfer)null, 0)));
    }

    [Test] public void RequestWritesTheScrollThenTheItem() {
        var w = new ByteWriter(); new ItemExtractionScrollRequest(0x0102, 0x0304).Write(w);
        Assert.That(Convert.ToHexString(w.Buffer.AsSpan(0, w.Length).ToArray()), Is.EqualTo("02010000000000000403000000000000"));
        Assert.That(new ItemExtractionScrollRequest(1, 2).Op, Is.EqualTo(Outbound.ItemExtractionScroll));
    }
}
