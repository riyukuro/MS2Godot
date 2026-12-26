using System.Linq;
using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The packets only the global client reads or sends: the gift question and its answers. Every
/// one is read to its end, and the byte after it is still there.</summary>
public class GlobalOnlyPacketTests {
    const byte End = 0x5A;

    static ByteReader R(System.Action<ByteWriter> f) { var w = new ByteWriter(); f(w); w.WriteByte(End); return new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()); }
    static byte[] Body(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }
    static void AtEnd(ByteReader r) => Assert.That((r.Available, r.ReadByte()), Is.EqualTo((1, End)), "read to the end");

    [Test]
    public void TheNumbersAreTheGlobalClients() {
        var g = ProtocolProfile.Gms2; var k = ProtocolProfile.Kms2525;
        Assert.That((g.Number(Inbound.MsgBox), g.Number(Outbound.MsgBox)), Is.EqualTo(((ushort) 0x124, (ushort) 0xB5)));
        Assert.That((k.Number(Inbound.MsgBox), k.Number(Outbound.MsgBox)), Is.EqualTo(((ushort) 0x122, (ushort) 0xB3)));
    }

    [Test]
    public void TheGiftQuestionIsReadToTheEnd() {
        var r = R(w => { w.WriteByte(0); w.WriteInt(77); w.WriteUnicodeString("Founder"); });
        Assert.That(GiftAsk.Read(r), Is.EqualTo(new GiftAsk.Merets(77, "Founder")));
        AtEnd(r);
        r = R(w => { w.WriteByte(2); w.WriteInt(78); w.WriteInt(-9); w.WriteInt(20000001); w.WriteUnicodeString("Provider"); });
        Assert.That(GiftAsk.Read(r), Is.EqualTo(new GiftAsk.Item(78, -9, 20000001, "Provider")));
        AtEnd(r);
        foreach (byte mode in new byte[] { 1, 3, 9 }) Assert.That(GiftAsk.Read(R(w => w.WriteByte(mode))), Is.Null, $"mode {mode} is not a question");
    }

    [Test]
    public void TheGiftAnswersAreTheGlobalClients() {
        Assert.That(Body(new MeretGiftAnswer(0x01020304, true)), Is.EqualTo(new byte[] { 1, 4, 3, 2, 1, 1 }));
        Assert.That(Body(new MeretGiftAnswer(5, false)), Is.EqualTo(new byte[] { 1, 5, 0, 0, 0, 0 }));
        Assert.That(Body(new ItemGiftAnswer(5, 0x01020304, true)), Is.EqualTo(new byte[] { 3, 5, 0, 0, 0, 4, 3, 2, 1, 1 }));
        Assert.That(new IOutPacket[] { new MeretGiftAnswer(1, true), new ItemGiftAnswer(1, 2, true) }.Select(p => p.Op), Is.All.EqualTo(Outbound.MsgBox));
    }
}
