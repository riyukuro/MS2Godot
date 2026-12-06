using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>Layouts from UIItemExchangeScrollDialog::vfunc_79 (@0x140f51360, uiitemexchangescrolldialog.cpp:206), its sends
/// (SendItemExchangeScrollMode1 :575, the debug fills :885-918, ItemExchangeSlot::vfunc_18 itemexchangeslot.cpp) and the
/// ExchangeScrollSale game event (gameevent.cpp:6313-6358).</summary>
public class ItemExchangePacketTests {
    static ByteReader Reader(ByteWriter w) => new(w.Buffer.AsSpan(0, w.Length).ToArray());
    static string Hex(IOutPacket p) {
        var w = new ByteWriter();
        p.Write(w);
        return Convert.ToHexString(w.Buffer.AsSpan(0, w.Length).ToArray());
    }

    [Test] public void OpcodesMatchBothClients() {
        // KMS2 RecvOp 0x102 / SendOp 0x9b (commonfiles/opcodes.h); GMS2 upstream RecvOp ItemExchange / SendOp ItemExchangeScroll
        Assert.That(((ushort)Inbound.ItemExchange, (ushort)Outbound.ItemExchangeScroll), Is.EqualTo(((ushort)0x102, (ushort)0x9B)));
        Assert.That((ProtocolProfile.Gms2.Number(Inbound.ItemExchange), ProtocolProfile.Gms2.Number(Outbound.ItemExchangeScroll)),
            Is.EqualTo(((ushort)0x104, (ushort)0x9C)));
    }

    [Test] public void TargetReadsScrollItemAndIngredients() {
        // kind 0 (FUN_140f52ca0): i64 scroll, i64 target, u8 n x (i32 id, i32 tag, i32 count)
        var w = new ByteWriter(); w.WriteByte(0); w.WriteLong(11); w.WriteLong(22); w.WriteByte(2);
        w.WriteInt(30000575); w.WriteInt(0); w.WriteInt(99);
        w.WriteInt(40100003); w.WriteInt(7); w.WriteInt(5);
        var r = Reader(w); var p = ItemExchangePacket.Read(r);
        Assert.That((p.Kind, p.ScrollUid, p.TargetUid, r.Available), Is.EqualTo(((byte)0, 11L, 22L, 0)));
        Assert.That(p.Ingredients, Is.EqualTo(new[] { new ExchangeIngredient(30000575, 0, 99), new ExchangeIngredient(40100003, 7, 5) }));
    }

    [Test] public void ResultReadsTheCode() {
        // kind 2 (FUN_140f55670): u16 code
        var w = new ByteWriter(); w.WriteByte(2); w.WriteShort(6);
        var r = Reader(w); var p = ItemExchangePacket.Read(r);
        Assert.That((p.Kind, p.Result, r.Available), Is.EqualTo(((byte)2, 6, 0)));
    }

    [Test] public void RefreshHasNoBody() {
        var w = new ByteWriter(); w.WriteByte(3);
        var r = Reader(w); var p = ItemExchangePacket.Read(r);
        Assert.That((p.Kind, r.Available), Is.EqualTo(((byte)3, 0)));
    }

    [Test] public void RequestsWriteTheirModes() {
        Assert.That(Hex(new ItemExchangeTargetRequest(0x11, 0x22)), Is.EqualTo("00" + "1100000000000000" + "2200000000000000"));
        Assert.That(Hex(new ItemExchangeScrollRequest(0x11, 0, 3)), Is.EqualTo("01" + "1100000000000000" + "0000000000000000" + "03000000"));
        Assert.That(Hex(new ItemExchangeFillRequest(0x11, 0x22, 10)), Is.EqualTo("03" + "1100000000000000" + "2200000000000000" + "0A000000"));
        Assert.That(new ItemExchangeScrollRequest(1, 2, 3).Op, Is.EqualTo(Outbound.ItemExchangeScroll));
    }

    [Test] public void SaleEventReadsRateAndIds() {
        // GameEventExchangeScrollSale::vfunc_4 (:6349): id, rate, i32 n x row id
        var w = new ByteWriter(); w.WriteByte(1); w.WriteInt(1);
        w.WriteUnicodeString("ExchangeScrollSale"); w.WriteInt(40); w.WriteInt(2500); w.WriteInt(2); w.WriteInt(30000576); w.WriteInt(30000577);
        var m = GameEventMessage.Read(Reader(w));
        Assert.That(m.Truncated, Is.False);
        Assert.That(m.ExchangeScrollSaleEvents.Single() is { Id: 40, Rate: 2500 } e && e.Ids.SequenceEqual(new[] { 30000576, 30000577 }), Is.True);
    }
}
