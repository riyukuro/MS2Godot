using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// The tree watering packets: the TreeWatering answer (CSceneStateGame::OnTreeWatering @0x14173ce30, scenestategame.cpp:6773-6803),
/// the TreeWatering send (StateTreeWatering::vfunc_8 @0x140ad58a0) and GameEventTreeWatering's context (gameevent.cpp:5651), on
/// both protocol profiles.
/// </summary>
public class TreeWateringPacketTests {
    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }
    static byte[] B(Action<ByteWriter> f) { var w = new ByteWriter(); f(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    static (TreeWateringMessage M, int Left) Read(Action<ByteWriter> f) {
        var bytes = B(f);
        var r = new ByteReader(bytes);
        var m = TreeWateringMessage.Read(r);
        return (m, r.Available);
    }

    [Test] public void TheOpsAreTheClientsOnBothProfiles() {
        Assert.That((ushort) Inbound.TreeWatering, Is.EqualTo(0x118));
        Assert.That(ProtocolProfile.Kms2525.TryInbound(0x118, out var k) ? k : default, Is.EqualTo(Inbound.TreeWatering));
        Assert.That(ProtocolProfile.Gms2.TryInbound(0x11A, out var g) ? g : default, Is.EqualTo(Inbound.TreeWatering));
        Assert.That(ProtocolProfile.Kms2525.Number(Outbound.TreeWatering), Is.EqualTo(0xAA));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.TreeWatering), Is.EqualTo(0xAB));
    }

    /// <summary>Mode 2 result 0 reads two ints and formats 0xd1d with them; results 1 and 2 read nothing more.</summary>
    [Test] public void TheWateringAnswerReadsTheTwoIntsOnlyForResultZero() {
        var (m, left) = Read(w => { w.WriteByte(2); w.WriteByte(0); w.WriteInt(3); w.WriteInt(10); });
        Assert.That(m, Is.EqualTo(new TreeWateringMessage(2, 0, 3, 10)));
        Assert.That(left, Is.Zero);
        Assert.That(m.NoticeId(out bool f), Is.EqualTo(0xd1d));
        Assert.That(f, Is.True);
        (m, left) = Read(w => { w.WriteByte(2); w.WriteByte(1); w.WriteInt(-1); });
        Assert.That(m, Is.EqualTo(new TreeWateringMessage(2, 1, 0, 0)));
        Assert.That(left, Is.EqualTo(4), "result 1 reads no ints");
        Assert.That(m.NoticeId(out f), Is.EqualTo(0xd1f));
        Assert.That(f, Is.False);
        (m, _) = Read(w => { w.WriteByte(2); w.WriteByte(2); });
        Assert.That(m.NoticeId(out _), Is.EqualTo(0xd20));
        (m, _) = Read(w => { w.WriteByte(2); w.WriteByte(3); });
        Assert.That(m.NoticeId(out _), Is.Zero, "mode 2 has no result 3");
    }

    /// <summary>Mode 3 result 0 reads two ints for 0xd1e; result 3 shows 0xd21; 1 and 2 show nothing.</summary>
    [Test] public void TheBonusAnswerHasItsOwnNotices() {
        var (m, left) = Read(w => { w.WriteByte(3); w.WriteByte(0); w.WriteInt(1); w.WriteInt(2); });
        Assert.That(m, Is.EqualTo(new TreeWateringMessage(3, 0, 1, 2)));
        Assert.That(left, Is.Zero);
        Assert.That(m.NoticeId(out bool f), Is.EqualTo(0xd1e));
        Assert.That(f, Is.True);
        (m, _) = Read(w => { w.WriteByte(3); w.WriteByte(3); });
        Assert.That(m.NoticeId(out f), Is.EqualTo(0xd21));
        Assert.That(f, Is.False);
        (m, _) = Read(w => { w.WriteByte(3); w.WriteByte(1); });
        Assert.That(m.NoticeId(out _), Is.Zero);
    }

    /// <summary>Any other mode reads only the mode byte and shows nothing.</summary>
    [Test] public void AnUnknownModeReadsOnlyItsByte() {
        var (m, left) = Read(w => { w.WriteByte(1); w.WriteByte(0); w.WriteInt(5); });
        Assert.That(m, Is.EqualTo(new TreeWateringMessage(1, 0, 0, 0)));
        Assert.That(left, Is.EqualTo(5));
        Assert.That(m.NoticeId(out _), Is.Zero);
    }

    /// <summary>The send is one byte: 0 for the watering, 1 for the bonus.</summary>
    [Test] public void TheRequestIsOneByte() {
        Assert.That(Bytes(new TreeWateringRequest(TreeWateringRequest.Water)), Is.EqualTo(new byte[] { 0 }));
        Assert.That(Bytes(new TreeWateringRequest(TreeWateringRequest.Bonus)), Is.EqualTo(new byte[] { 1 }));
        Assert.That(new TreeWateringRequest(0).Op, Is.EqualTo(Outbound.TreeWatering));
    }

    /// <summary>TreeWateringContext::Read keeps every field in the wire order, and IsInEmotionDay is begin &lt; now &lt; end.</summary>
    [Test] public void TheGameEventKeepsTheTreeWateringContext() {
        var bytes = B(w => {
            w.WriteByte(1); w.WriteInt(1);
            w.WriteUnicodeString("TreeWatering"); w.WriteInt(7); w.WriteInt(1500);
            w.WriteInt(2); w.WriteInt(1); w.WriteLong(100); w.WriteLong(200); w.WriteInt(2); w.WriteLong(200); w.WriteLong(300);
            w.WriteInt(1); w.WriteLong(1000); w.WriteLong(2000);
            w.WriteInt(5); w.WriteInt(11); w.WriteByte(1); w.WriteInt(12);
            w.WriteInt(3); w.WriteInt(21); w.WriteByte(0); w.WriteInt(22);
            w.WriteInt(1); w.WriteInt(9); w.WriteString("res");
            w.WriteInt(40); w.WriteString("Tree01"); w.WriteInt(20000123);
            w.WriteString("Water_A"); w.WriteString("Emotion_B"); w.WriteString("x");
        });
        var m = GameEventMessage.Read(new ByteReader(bytes));
        Assert.That(m.Truncated, Is.False);
        Assert.That(m.TreeWateringEvents, Has.Count.EqualTo(1));
        var e = m.TreeWateringEvents[0];
        Assert.That((e.Id, e.EventId), Is.EqualTo((7, 1500)));
        Assert.That(e.Steps, Is.EqualTo(new[] { new TreeWateringStep(1, 100, 200), new TreeWateringStep(2, 200, 300) }));
        Assert.That(e.EmotionDays, Is.EqualTo(new[] { (1000L, 2000L) }));
        Assert.That((e.DailyLimit, e.DailyValue1, e.DailyFlag, e.DailyValue2), Is.EqualTo((5, 11, (byte) 1, 12)));
        Assert.That((e.BonusLimit, e.BonusValue1, e.BonusFlag, e.BonusValue2), Is.EqualTo((3, 21, (byte) 0, 22)));
        Assert.That(e.Resources, Is.EqualTo(new[] { new TreeWateringResource(9, "res") }));
        Assert.That((e.Value, e.TreeName, e.WaterItemId), Is.EqualTo((40, "Tree01", 20000123)));
        Assert.That((e.StateWater, e.StateBonus, e.Extra), Is.EqualTo(("Water_A", "Emotion_B", "x")));
        Assert.That(e.IsInEmotionDay(1500), Is.True);
        Assert.That(e.IsInEmotionDay(1000), Is.False, "the begin is excluded");
        Assert.That(e.IsInEmotionDay(2000), Is.False, "the end is excluded");
    }
}
