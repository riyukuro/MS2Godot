using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The typing game's result (UITypingGameDialog::SuccessGameProgress / FailGameProgress, uitypinggamedialog.cpp:308-325): the
/// Trigger request with the sub 0xc and 1 or 0, the type 9 on KMS2 and 8 on GMS2.</summary>
public class TypingGamePacketTests
{
    static byte[] Bytes(IProfileOutPacket p, ProtocolProfile profile) { var w = new ByteWriter(); p.Write(w, profile); return w.ToArray(); }

    [Test]
    public void TheResultIsATriggerWithSub12AndTheFlag()
    {
        Assert.That(new TypingGameResultTrigger(true).Op, Is.EqualTo(Outbound.Trigger));
        Assert.That(Bytes(new TypingGameResultTrigger(true), ProtocolProfile.Kms2525), Is.EqualTo(new byte[] { 9, 0xC, 1, 0, 0, 0 }));
        Assert.That(Bytes(new TypingGameResultTrigger(false), ProtocolProfile.Kms2525), Is.EqualTo(new byte[] { 9, 0xC, 0, 0, 0, 0 }));
        Assert.That(Bytes(new TypingGameResultTrigger(true), ProtocolProfile.Gms2), Is.EqualTo(new byte[] { 8, 0xC, 1, 0, 0, 0 }));
        Assert.That(Bytes(new TypingGameResultTrigger(false), ProtocolProfile.Gms2), Is.EqualTo(new byte[] { 8, 0xC, 0, 0, 0, 0 }));
    }
}
