using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>Layouts from CSceneStateGame::OnLimitBreak (@0x14173f1a0, scenestategame.cpp:6859), the unlimited enchant window's
/// readers FUN_140fb6310 / OnEnchantResult (@0x140fb6b00) and its sends SendLimitBreakMode0 / SendLimitBreakMode1
/// (uiunlimitedenchantdialog.cpp).</summary>
public class LimitBreakPacketTests {
    static ByteReader Reader(ByteWriter w) => new(w.Buffer.AsSpan(0, w.Length).ToArray());

    [Test] public void OpcodesMatchBothClients() {
        // KMS2 RecvOp LimitBreak 0x12e / SendOp LimitBreak 0xbc (commonfiles/opcodes.h); GMS2 upstream 0x130 / 0xbe
        Assert.That(((ushort)Inbound.LimitBreak, (ushort)Outbound.LimitBreak), Is.EqualTo(((ushort)0x12E, (ushort)0xBC)));
        Assert.That((ProtocolProfile.Gms2.Number(Inbound.LimitBreak), ProtocolProfile.Gms2.Number(Outbound.LimitBreak)),
            Is.EqualTo(((ushort)0x130, (ushort)0xBE)));
    }

    [Test] public void PreviewReadsTheUidAndTheIngredientsAndLeavesTheItemBody() {
        var w = new ByteWriter(); w.WriteByte(0); w.WriteLong(0x1122);
        w.WriteByte(2); w.WriteInt(40100001); w.WriteInt(0); w.WriteInt(3); w.WriteInt(0); w.WriteInt(0x60); w.WriteInt(5000);
        w.WriteInt(0x7777);   // the start of the item body
        var r = Reader(w); var p = LimitBreakPacket.Read(r);
        Assert.That((p.Mode, p.Uid, p.HasBody, r.Available), Is.EqualTo(((byte)0, 0x1122L, true, 4)));
        Assert.That(p.Ingredients, Is.EqualTo(new[] { new EnchantIngredient(40100001, 0, 3), new EnchantIngredient(0, 0x60, 5000) }));
    }

    [Test] public void ResultReadsTheUidAndLeavesTheItemBody() {
        var w = new ByteWriter(); w.WriteByte(1); w.WriteLong(-5); w.WriteInt(9);
        var r = Reader(w); var p = LimitBreakPacket.Read(r);
        Assert.That((p.Mode, p.Uid, p.HasBody, p.Ingredients.Count, r.Available), Is.EqualTo(((byte)1, -5L, true, 0, 4)));
    }

    [Test] public void ErrorReadsTheUnsignedCode() {
        var w = new ByteWriter(); w.WriteByte(2); w.WriteShort(-3);
        var r = Reader(w); var p = LimitBreakPacket.Read(r);
        Assert.That((p.Mode, p.Code, p.HasBody, r.Available), Is.EqualTo(((byte)2, (ushort)0xFFFD, false, 0)));
    }

    [Test] public void RequestWritesTheModeThenTheUid() {
        var w = new ByteWriter(); new LimitBreakRequest(1, 0x0102).Write(w);
        Assert.That(Convert.ToHexString(w.Buffer.AsSpan(0, w.Length).ToArray()), Is.EqualTo("010201000000000000"));
        Assert.That(new LimitBreakRequest(0, 2).Op, Is.EqualTo(Outbound.LimitBreak));
    }
}
