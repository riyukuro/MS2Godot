using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// UserConditionEvent (RecvOp 0xBD, GMS2 0xBF): UISystemMailNotifyDialog::FUN_1412a53e0 (uisystemmailnotifydialog.cpp:324) reads u8
/// mode, then an i32 event id for modes 0 and 1; and the GameEvent bodies the system mail and the mentoring read
/// (GameEventUserCondition, GameEventReturnUser).
/// </summary>
public class UserConditionEventPacketTests
{
    static ByteReader Reader(Action<ByteWriter> write)
    {
        var w = new ByteWriter();
        write(w);
        return new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray());
    }

    [Test]
    public void NumbersInBothProfiles()
    {
        // commonfiles/opcodes.h:196 RecvOp::UserConditionEvent = 0x00BD; the GMS2 table puts it two later, as RecallScroll (0xBC/0xBE)
        Assert.That(ProtocolProfile.Kms2525.Number(Inbound.UserConditionEvent), Is.EqualTo((ushort)0xBD));
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.UserConditionEvent), Is.EqualTo((ushort)0xBF));
    }

    [TestCase((byte)0, 1001)]
    [TestCase((byte)1, 2003)]
    public void ModesZeroAndOneReadTheEventId(byte mode, int id)
    {
        var p = UserConditionEventPacket.Read(Reader(w => { w.WriteByte(mode); w.WriteInt(id); }));
        Assert.That(p, Is.EqualTo(new UserConditionEventPacket(mode, id)));
    }

    [Test]
    public void OtherModesReadOnlyTheMode()
    {
        // :349: the handler returns with the rest unread
        var r = Reader(w => { w.WriteByte(2); w.WriteInt(5); });
        Assert.That(UserConditionEventPacket.Read(r), Is.EqualTo(new UserConditionEventPacket(2, 0)));
        Assert.That(r.Available, Is.EqualTo(4));
    }

    [Test]
    public void BytesLeftAfterTheIdAreALayoutError()
    {
        Assert.Throws<PacketLayoutException>(() => UserConditionEventPacket.Read(Reader(w => { w.WriteByte(1); w.WriteInt(5); w.WriteByte(0); })));
    }

    [Test]
    public void GameEventReadsTheUserConditionValueAndText()
    {
        // GameEventUserCondition::vfunc_4 (gameevent.cpp:848): GameEvent id, i32 value, wide text
        var m = GameEventMessage.Read(Reader(w =>
        {
            w.WriteByte(0); w.WriteInt(1);
            w.WriteUnicodeString("UserCondition");
            w.WriteInt(31); w.WriteInt(9001); w.WriteUnicodeString("https://example.invalid/event");
        }));
        Assert.That(m.Truncated, Is.False);
        Assert.That(m.UserConditionEvents, Is.EqualTo(new[] { new UserConditionGameEvent(31, 9001, "https://example.invalid/event") }));
    }

    [Test]
    public void GameEventReadsTheReturnUserMentoringContext()
    {
        // GameEventReturnUser (gameeventreturnuser.cpp:62), MentoringContext::Read (gameeventcontext.cpp:1069): id, I, L, L, u32 n x I
        var m = GameEventMessage.Read(Reader(w =>
        {
            w.WriteByte(1); w.WriteInt(2);
            w.WriteUnicodeString("ReturnUser");
            w.WriteInt(40); w.WriteInt(3); w.WriteLong(1700000000); w.WriteLong(1800000000);
            w.WriteInt(2); w.WriteInt(50300001); w.WriteInt(50300002);
            w.WriteUnicodeString("UserCondition");
            w.WriteInt(41); w.WriteInt(0); w.WriteUnicodeString("");
        }));
        Assert.That(m.Truncated, Is.False);
        Assert.That(m.MentoringEvents.Count, Is.EqualTo(1));
        var e = m.MentoringEvents[0];
        Assert.That((e.Id, e.MentoringId, e.Begin, e.End), Is.EqualTo((40, 3, 1700000000L, 1800000000L)));
        Assert.That(e.QuestIds, Is.EqualTo(new uint[] { 50300001, 50300002 }));
        Assert.That(m.UserConditionEvents.Single().Id, Is.EqualTo(41), "the body after it reads in step");
    }
}
