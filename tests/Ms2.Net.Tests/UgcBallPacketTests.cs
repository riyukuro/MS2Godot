using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// Wire tests for HomeAction kind 7 (CUGCBallObject; scenestategame.cpp:8376-8378, ugcballobject.cpp:66-370):
/// inbound sub 0 (add), sub 1 (remove), sub 2 (sync), sub 3 (hit) and outbound sync/hit requests.
/// </summary>
public class UgcBallPacketTests
{
    [Test]
    public void InboundHomeActionBallSubModesDecodeCleanly()
    {
        // Sub 0: add
        var w0 = new ByteWriter();
        w0.WriteByte(7);
        w0.WriteByte(0);
        w0.WriteInt(42);
        w0.WriteLong(9001);
        w0.WriteFloat(100f); w0.WriteFloat(200f); w0.WriteFloat(300f);
        w0.WriteFloat(150f);
        var m0 = HomeActionPacket.Read(new ByteReader(w0.ToArray())) as HomeActionPacket.Ball;
        Assert.That(m0, Is.Not.Null);
        Assert.That(m0!.Message, Is.EqualTo(new UgcBallMessage.Add(42, 9001, 100f, 200f, 300f, 150f)));

        // Sub 1: remove
        var w1 = new ByteWriter();
        w1.WriteByte(7);
        w1.WriteByte(1);
        w1.WriteInt(42);
        var m1 = HomeActionPacket.Read(new ByteReader(w1.ToArray())) as HomeActionPacket.Ball;
        Assert.That(m1?.Message, Is.EqualTo(new UgcBallMessage.Remove(42)));

        // Sub 2: update
        var w2 = new ByteWriter();
        w2.WriteByte(7);
        w2.WriteByte(2);
        w2.WriteInt(42);
        w2.WriteLong(9001);
        w2.WriteFloat(1f); w2.WriteFloat(2f); w2.WriteFloat(3f);
        w2.WriteFloat(4f); w2.WriteFloat(5f); w2.WriteFloat(6f);
        w2.WriteFloat(7f); w2.WriteFloat(8f); w2.WriteFloat(9f);
        var m2 = HomeActionPacket.Read(new ByteReader(w2.ToArray())) as HomeActionPacket.Ball;
        Assert.That(m2?.Message, Is.EqualTo(new UgcBallMessage.Update(42, 9001, 1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f, 9f)));

        // Sub 3: hit
        var w3 = new ByteWriter();
        w3.WriteByte(7);
        w3.WriteByte(3);
        w3.WriteInt(42);
        w3.WriteLong(9001);
        w3.WriteFloat(10f); w3.WriteFloat(20f); w3.WriteFloat(30f);
        w3.WriteFloat(0.5f); w3.WriteFloat(0.6f); w3.WriteFloat(0.75f);
        var m3 = HomeActionPacket.Read(new ByteReader(w3.ToArray())) as HomeActionPacket.Ball;
        Assert.That(m3?.Message, Is.EqualTo(new UgcBallMessage.Hit(42, 9001, 10f, 20f, 30f, 0.5f, 0.6f, 0.75f)));
    }

    [Test]
    public void OutboundBallSyncAndHitRequestsMatchWireLayout()
    {
        var ws = new ByteWriter();
        new HomeActionBallSyncRequest(42, 1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f, 9f).Write(ws);
        var rs = new ByteReader(ws.ToArray());
        Assert.That((rs.ReadByte(), rs.ReadByte(), rs.ReadInt()), Is.EqualTo(((byte)7, (byte)2, 42)));
        Assert.That((rs.ReadFloat(), rs.ReadFloat(), rs.ReadFloat()), Is.EqualTo((1f, 2f, 3f)));
        Assert.That((rs.ReadFloat(), rs.ReadFloat(), rs.ReadFloat()), Is.EqualTo((4f, 5f, 6f)));
        Assert.That((rs.ReadFloat(), rs.ReadFloat(), rs.ReadFloat()), Is.EqualTo((7f, 8f, 9f)));
        Assert.That(rs.Available, Is.EqualTo(0));

        var wh = new ByteWriter();
        new HomeActionBallHitRequest(42, 10f, 20f, 30f, 0.5f, 0.6f, 0.75f).Write(wh);
        var rh = new ByteReader(wh.ToArray());
        Assert.That((rh.ReadByte(), rh.ReadByte(), rh.ReadInt()), Is.EqualTo(((byte)7, (byte)3, 42)));
        Assert.That((rh.ReadFloat(), rh.ReadFloat(), rh.ReadFloat()), Is.EqualTo((10f, 20f, 30f)));
        Assert.That((rh.ReadFloat(), rh.ReadFloat(), rh.ReadFloat()), Is.EqualTo((0.5f, 0.6f, 0.75f)));
        Assert.That(rh.Available, Is.EqualTo(0));
    }
}
