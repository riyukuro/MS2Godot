using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The promotion reward packet (CSceneStateGame::FUN_141736240 @0x141736240, scenestategame.cpp:9280) and the snowman game event
/// whose title the type 4 lines are named by (SnowmanContext::Read @0x1403ffc00).</summary>
public class TaskEventPacketTests {
    static ByteReader Reader(ByteWriter w) => new(w.Buffer.AsSpan(0, w.Length).ToArray());

    [Test] public void TheNumbersFollowTheProfiles() {
        Assert.That(ProtocolProfile.Kms2525.Number(Inbound.TaskEvent), Is.EqualTo(0xF9));
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.TaskEvent), Is.EqualTo(0xFB));
        Assert.That(ProtocolProfile.Gms2.Is(0xFB, Inbound.TaskEvent), Is.True);
        Assert.That(ProtocolProfile.Kms2525.Is(0xFB, Inbound.TaskEvent), Is.False);
    }

    [Test] public void TheMessageReadsTheHeaderThenTheItems() {
        var w = new ByteWriter();
        w.WriteByte(1); w.WriteInt(7); w.WriteShort(3); w.WriteInt(2); w.WriteByte(1);
        w.WriteInt(20000001); w.WriteShort(5);
        w.WriteInt(20000002); w.WriteShort(unchecked((short)65535));
        var r = Reader(w);
        var m = TaskEventMessage.Read(r);
        r.ExpectEnd("taskevent");
        Assert.That((m.Type, m.Id, m.Rank, m.Count, m.Notice), Is.EqualTo(((byte)1, 7, 3, 2, true)));
        Assert.That(m.Items, Is.EqualTo(new[] { new TaskEventItem(20000001, 5), new TaskEventItem(20000002, 65535) }));
    }

    [Test] public void ANoticeByteOtherThanOneIsNoNotice() {
        var w = new ByteWriter();
        w.WriteByte(0); w.WriteInt(0); w.WriteShort(0); w.WriteInt(0); w.WriteByte(2);
        Assert.That(TaskEventMessage.Read(Reader(w)).Notice, Is.False);
    }

    [Test] public void TheSnowmanEventKeepsItsTitle() {
        var w = new ByteWriter();
        w.WriteByte(0); w.WriteInt(1);                  // kind 0, one event
        w.WriteUnicodeString("Snowman");
        w.WriteInt(55); w.WriteInt(9); w.WriteUnicodeString("winter");
        w.WriteShort(0);                                // no snowmen
        w.WriteLong(1234); w.WriteUnicodeString("");    // end time, the context's m_e0
        var r = Reader(w);
        var m = GameEventMessage.Read(r);
        Assert.That(m.Truncated, Is.False);
        var e = (SnowmanEvent)m.EventContexts.Single();
        Assert.That((e.Id, e.EventId, e.Title, e.EndTime, e.Snowmen.Count), Is.EqualTo((55, 9, "winter", 1234L, 0)));
    }
}
