using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The Microgame packets (OnMicrogamePacket @0x140b73cc0, microgamemanagercli.cpp:122; the rock paper scissors switch FUN_140b73d60
/// and the couple dance switch FUN_140b751b0) and the sends of the banner listeners, the message boxes and the microgame dialogs.</summary>
public class MicrogamePacketTests
{
    static ByteReader R(System.Action<ByteWriter> f) { var w = new ByteWriter(); f(w); return new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()); }
    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.ToArray(); }

    [Test]
    public void TheOpcodesMatchTheClientAndTheGms2Table()
    {
        // opcodes.h: RecvOp::Microgame 0x114, SendOp::Microgame 0xA8; GMS2 0x116 and 0xA9
        Assert.That((ushort)Inbound.Microgame, Is.EqualTo(0x114));
        Assert.That(RcLane.Gms2Inbound(Inbound.Microgame), Is.EqualTo(0x116));
        Assert.That((ushort)Outbound.Microgame, Is.EqualTo(0xA8));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.Microgame), Is.EqualTo(0xA9));
        Assert.That(new RpsPlayCard(1).Op, Is.EqualTo(Outbound.Microgame));
    }

    [Test]
    public void TheRpsSubsReadTheirTarget()
    {
        Assert.That(MicrogameMessage.Read(R(w => w.WriteShort(0))), Is.EqualTo(new RpsBannerMessage()));
        Assert.That(MicrogameMessage.Read(R(w => { w.WriteShort(1); w.WriteLong(77); })), Is.EqualTo(new RpsRequestReceived(77)));
        Assert.That(MicrogameMessage.Read(R(w => { w.WriteShort(2); w.WriteLong(78); })), Is.EqualTo(new RpsAcceptedMessage(78)));
        Assert.That(MicrogameMessage.Read(R(w => { w.WriteShort(3); w.WriteLong(79); })), Is.EqualTo(new RpsDeclinedMessage(79)));
        Assert.That(MicrogameMessage.Read(R(w => w.WriteShort(4))), Is.EqualTo(new RpsResetMessage()));
        Assert.That(MicrogameMessage.Read(R(w => { w.WriteShort(5); w.WriteLong(80); })), Is.EqualTo(new RpsRequestStaleMessage(80)));
        Assert.That(MicrogameMessage.Read(R(w => { w.WriteShort(0xc); w.WriteLong(81); })), Is.EqualTo(new RpsRequestSentMessage(81)));
    }

    [Test]
    public void TheRpsFailureReadsTheActorAndTheReason()
    {
        var r = R(w => { w.WriteShort(6); w.WriteLong(5); w.WriteByte(2); });
        Assert.That(MicrogameMessage.Read(r), Is.EqualTo(new RpsFailedMessage(5, 2)));
        Assert.That(r.Available, Is.EqualTo(0));
    }

    [Test]
    public void TheRpsCardReadsThreeBytes()
    {
        var r = R(w => { w.WriteShort(0xb); w.WriteByte(1); w.WriteByte(2); w.WriteByte(0); });
        Assert.That(MicrogameMessage.Read(r), Is.EqualTo(new RpsCardPlayed(1, 2, 0)));
        Assert.That(r.Available, Is.EqualTo(0));
    }

    [Test]
    public void TheRpsRewardsReadTheItemList()
    {
        var r = R(w => { w.WriteShort(10); w.WriteInt(2); w.WriteInt(100); w.WriteShort(3); w.WriteInt(200); w.WriteShort(4); });
        var m = (RpsRewardList)MicrogameMessage.Read(r);
        Assert.That(m.Items, Is.EqualTo(new[] { (100, (ushort)3), (200, (ushort)4) }));
        Assert.That(r.Available, Is.EqualTo(0));
    }

    [Test]
    public void TheDanceSubsReadTheirValueBeforeTheBody()
    {
        Assert.That(MicrogameMessage.Read(R(w => { w.WriteShort(0xd); w.WriteInt(9); })), Is.EqualTo(new DanceBannerMessage(9)));
        Assert.That(MicrogameMessage.Read(R(w => { w.WriteShort(0xe); w.WriteInt(9); w.WriteLong(3); })), Is.EqualTo(new DanceRequestReceived(9, 3)));
        Assert.That(MicrogameMessage.Read(R(w => { w.WriteShort(0xf); w.WriteInt(9); w.WriteLong(3); })), Is.EqualTo(new DanceAcceptedMessage(9, 3)));
        Assert.That(MicrogameMessage.Read(R(w => { w.WriteShort(0x10); w.WriteInt(9); w.WriteLong(3); })), Is.EqualTo(new DanceRequestSentMessage(9, 3)));
        Assert.That(MicrogameMessage.Read(R(w => { w.WriteShort(0x11); w.WriteInt(9); w.WriteLong(3); })), Is.EqualTo(new DanceDeclinedMessage(9, 3)));
        Assert.That(MicrogameMessage.Read(R(w => { w.WriteShort(0x13); w.WriteInt(9); w.WriteLong(3); })), Is.EqualTo(new DanceCancelledMessage(9, 3)));
        var r = R(w => { w.WriteShort(0x14); w.WriteInt(9); w.WriteLong(3); w.WriteByte(1); });
        Assert.That(MicrogameMessage.Read(r), Is.EqualTo(new DanceFailedMessage(9, 3, 1)));
        Assert.That(r.Available, Is.EqualTo(0));
    }

    [Test]
    public void TheDanceStartReadsOneStagePerRound()
    {
        var r = R(w => { w.WriteShort(0x12); w.WriteInt(9); w.WriteShort(3); w.WriteShort(1); w.WriteShort(2); });
        var m = (DanceStartMessage)MicrogameMessage.Read(r, danceMaxRound: 3);
        Assert.That(m.Value, Is.EqualTo(9));
        Assert.That(m.Stages, Is.EqualTo(new ushort[] { 3, 1, 2 }));
        Assert.That(r.Available, Is.EqualTo(0));
    }

    [Test]
    public void TheDanceAnswerReadsTimeFlagAndTwoValues()
    {
        var r = R(w => { w.WriteShort(0x16); w.WriteInt(9); w.WriteByte(7); w.WriteByte(1); w.WriteShort(4); w.WriteShort(5); });
        Assert.That(MicrogameMessage.Read(r), Is.EqualTo(new DanceAnswerMessage(9, 7, true, 4, 5)));
        Assert.That(r.Available, Is.EqualTo(0));
    }

    [Test]
    public void AnotherSubIsUnknown()
    {
        Assert.That(MicrogameMessage.Read(R(w => w.WriteShort(0x30))), Is.EqualTo(new MicrogameUnknown(0x30)));
    }

    [Test]
    public void TheRpsSendsWriteTheirSub()
    {
        Assert.That(Bytes(new RpsChallenge(0x0102)), Is.EqualTo(new byte[] { 1, 0, 2, 1, 0, 0, 0, 0, 0, 0 }));
        Assert.That(Bytes(new RpsAccept(1)), Is.EqualTo(new byte[] { 2, 0, 1, 0, 0, 0, 0, 0, 0, 0 }));
        Assert.That(Bytes(new RpsDecline(1)), Is.EqualTo(new byte[] { 3, 0, 1, 0, 0, 0, 0, 0, 0, 0 }));
        Assert.That(Bytes(new RpsCancelWaiting(1)), Is.EqualTo(new byte[] { 5, 0, 1, 0, 0, 0, 0, 0, 0, 0 }));
        Assert.That(Bytes(new RpsRefuse(1)), Is.EqualTo(new byte[] { 6, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0 }));
        Assert.That(Bytes(new RpsPlayCard(2)), Is.EqualTo(new byte[] { 7, 0, 2, 0, 0, 0 }));
        Assert.That(Bytes(new RpsRequestAccepted(1)), Is.EqualTo(new byte[] { 0xc, 0, 1, 0, 0, 0, 0, 0, 0, 0 }));
    }

    [Test]
    public void TheDanceSendsWriteTheirSub()
    {
        Assert.That(Bytes(new DanceOpenBanner(5)), Is.EqualTo(new byte[] { 0xd, 0, 5, 0, 0, 0 }));
        Assert.That(Bytes(new DanceChallenge(5, 1)), Is.EqualTo(new byte[] { 0xe, 0, 5, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0 }));
        Assert.That(Bytes(new DanceAccept(5, 1)), Is.EqualTo(new byte[] { 0xf, 0, 5, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0 }));
        Assert.That(Bytes(new DanceRequestAccepted(5, 1)), Is.EqualTo(new byte[] { 0x10, 0, 5, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0 }));
        Assert.That(Bytes(new DanceDecline(5, 1)), Is.EqualTo(new byte[] { 0x11, 0, 5, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0 }));
        Assert.That(Bytes(new DanceCancelWaiting(5, 1)), Is.EqualTo(new byte[] { 0x13, 0, 5, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0 }));
        Assert.That(Bytes(new DanceRefuse(5, 1)), Is.EqualTo(new byte[] { 0x14, 0, 5, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0 }));
        Assert.That(Bytes(new DanceSelect(5, 2, 3)), Is.EqualTo(new byte[] { 0x15, 0, 5, 0, 0, 0, 2, 3, 0 }));
        Assert.That(Bytes(new DanceClaimReward(5, 4)), Is.EqualTo(new byte[] { 0x19, 0, 5, 0, 0, 0, 4, 0, 0, 0 }));
    }
}
