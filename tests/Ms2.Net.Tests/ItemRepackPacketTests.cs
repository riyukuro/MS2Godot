using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>Layouts from UIItemRePackingScrollDialog::OnRePackingScrollPacket (@0x140f62020) and its readers FUN_140f62200 and
/// FUN_140f625e0 (uiitemrepackingscrolldialog.cpp), and the window's vfunc_28 send (@0x140f61b60).</summary>
public class ItemRepackPacketTests {
    static ByteReader Reader(ByteWriter w) => new(w.Buffer.AsSpan(0, w.Length).ToArray());
    static string Hex(IOutPacket p) {
        var w = new ByteWriter();
        p.Write(w);
        return Convert.ToHexString(w.Buffer.AsSpan(0, w.Length).ToArray());
    }

    [Test] public void OpcodesMatchBothClients() {
        // KMS2 RecvOp 0xe4 / SendOp 0x8c (commonfiles/opcodes.h); GMS2 upstream RecvOp ItemRepackage / SendOp ItemRepack
        Assert.That(((ushort)Inbound.ItemRepackage, (ushort)Outbound.ItemRepack), Is.EqualTo(((ushort)0xE4, (ushort)0x8C)));
        Assert.That((ProtocolProfile.Gms2.Number(Inbound.ItemRepackage), ProtocolProfile.Gms2.Number(Outbound.ItemRepack)),
            Is.EqualTo(((ushort)0xE6, (ushort)0x8D)));
    }

    [Test] public void OpenReadsTheScroll() {
        var w = new ByteWriter(); w.WriteByte(0); w.WriteLong(0x1122334455L);
        var r = Reader(w); var p = ItemRepackPacket.Read(r);
        Assert.That((p.Type, p.ScrollUid, r.Available), Is.EqualTo(((byte)0, 0x1122334455L, 0)));
    }

    [Test] public void ErrorReadsFlagAndCode() {
        var w = new ByteWriter(); w.WriteByte(3); w.WriteByte(1); w.WriteInt(0xb);
        var r = Reader(w); var p = ItemRepackPacket.Read(r);
        Assert.That((p.Type, p.Flag, p.Code, r.Available), Is.EqualTo(((byte)3, (byte)1, 0xb, 0)));
    }

    [Test] public void RepackedLeavesItsHeadForTheWindow() {
        var w = new ByteWriter(); w.WriteByte(2); w.WriteShort(0); w.WriteLong(77); w.WriteByte(9);
        var r = Reader(w); var p = ItemRepackPacket.Read(r);
        Assert.That((p.Type, r.Available), Is.EqualTo(((byte)2, 11)));
        Assert.That((ItemRepackPacket.ReadRepackedHead(r), r.Available), Is.EqualTo((((short)0, 77L), 1)));
    }

    [Test] public void RepackedFailureReadsOnlyTheResult() {
        // FUN_140f62200: a nonzero result returns before the uid is read, so a packet that ends after it is whole
        var w = new ByteWriter(); w.WriteByte(2); w.WriteShort(5);
        var r = Reader(w); ItemRepackPacket.Read(r);
        Assert.That((ItemRepackPacket.ReadRepackedHead(r), r.Available), Is.EqualTo((((short)5, 0L), 0)));
    }

    [Test] public void RequestWritesScrollThenItem() {
        // vfunc_28: Encode1(1), Encode8(m_nOwner), Encode8(the item)
        Assert.That(Hex(new ItemRepackRequest(0x0102, 0x0304)), Is.EqualTo("01" + "0201000000000000" + "0403000000000000"));
        Assert.That(new ItemRepackRequest(1, 2).Op, Is.EqualTo(Outbound.ItemRepack));
    }
}
