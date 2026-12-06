using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// The SuperWorldChat packet (CNetworkService::FUN_14153f8c0 @0x14153f8c0, networkservice.cpp:1204) and its request (UISelectSuperWorldChatDialog's OK
/// and close button, uisidepopuptalk_2.cpp:139-187). The old code had neither opcode, so these tests do not compile on it.
/// </summary>
public class SuperWorldChatPacketTests
{
    static ByteReader Reader(Action<ByteWriter> write)
    {
        var w = new ByteWriter();
        write(w);
        return new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray());
    }

    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    [Test]
    public void OpcodesMatchTheClientAndUpstreamTables()
    {
        // opcodes.h: RecvOp::SuperWorldChat 0x112 (:274), SendOp::SuperWorldChat 0xA7 (:470); upstream: SendOp 0x114, RecvOp 0xA8
        Assert.That((ushort)Inbound.SuperWorldChat, Is.EqualTo(0x112));
        Assert.That((ushort)Outbound.SuperWorldChat, Is.EqualTo(0xA7));
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.SuperWorldChat), Is.EqualTo(0x114));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.SuperWorldChat), Is.EqualTo(0xA8));
    }

    [Test]
    public void KindZeroSelectsKindOneClears()
    {
        var s = SuperWorldChatMessage.Read(Reader(w => { w.WriteByte(0); w.WriteInt(0x01020304); w.WriteInt(20800001); }));
        Assert.That(s, Is.EqualTo(new SuperWorldChatMessage.Select(0x01020304, 20800001)));
        Assert.That(s.ItemAfter, Is.EqualTo(20800001));
        var d = SuperWorldChatMessage.Read(Reader(w => { w.WriteByte(1); w.WriteInt(7); }));
        Assert.That(d, Is.EqualTo(new SuperWorldChatMessage.Deselect(7)));
        Assert.That(d.ItemAfter, Is.EqualTo(0));
    }

    [Test]
    public void AnotherKindReadsNothingMoreAndSetsNothing()
    {
        var o = SuperWorldChatMessage.Read(Reader(w => { w.WriteByte(2); w.WriteInt(7); w.WriteInt(99); }));
        Assert.That(o, Is.EqualTo(new SuperWorldChatMessage.Other(2, 7)));
        Assert.That(o.ItemAfter, Is.Null);
    }

    [Test]
    public void ALongerBodyIsAProtocolError()
    {
        Assert.That(() => SuperWorldChatMessage.Read(Reader(w => { w.WriteByte(0); w.WriteInt(1); w.WriteInt(2); w.WriteByte(0); })), Throws.Exception);
        Assert.That(() => SuperWorldChatMessage.Read(Reader(w => { w.WriteByte(1); w.WriteInt(1); w.WriteInt(0); })), Throws.Exception);
    }

    [Test]
    public void TheRequestWritesTheItemOrTheClear()
    {
        var sel = SuperWorldChatRequest.Select(20800001);
        Assert.That(sel.Op, Is.EqualTo(Outbound.SuperWorldChat));
        Assert.That(Bytes(sel), Is.EqualTo(new byte[] { 0, 0x01, 0x62, 0x3D, 0x01 }));
        Assert.That(Bytes(SuperWorldChatRequest.Clear()), Is.EqualTo(new byte[] { 1 }));
    }
}
