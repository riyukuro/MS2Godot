using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>AppendMessageKillBoss (UIMessengerBrowser::FUN_141a22ee0, uimessenger.cpp:2983) and AppendMessageAssistBonus (FUN_141a22fc0, :2994).</summary>
public class BossKillNoticePacketTests {
    static ByteReader Reader(ByteWriter w) => new(w.Buffer.AsSpan(0, w.Length).ToArray());

    [Test] public void TheOpsAreTheClientsRecvOps() {
        Assert.That((ushort)Inbound.AppendMessageKillBoss, Is.EqualTo(0x90));
        Assert.That((ushort)Inbound.AppendMessageAssistBonus, Is.EqualTo(0x92));
        Assert.That(RcLane.Gms2Inbound(Inbound.AppendMessageKillBoss), Is.EqualTo((ushort)0x92));
        Assert.That(RcLane.Gms2Inbound(Inbound.AppendMessageAssistBonus), Is.EqualTo((ushort)0x94));
    }

    /// <summary>Both profiles read the wire numbers as these ops (by name, so the check builds and fails where they are unknown):
    /// KMS 0x90/0x92 (the client's RegisterHandler, uimessenger.cpp:2700-2701), GMS2 0x92/0x94 (the upstream server's SendOp).</summary>
    [Test] public void TheWireNumbersReadAsTheBossNotices() {
        var kill = RcLane.EnumMember<Inbound>("AppendMessageKillBoss");
        var assist = RcLane.EnumMember<Inbound>("AppendMessageAssistBonus");
        Assert.That(ProtocolProfile.Kms2525.TryInbound(0x90, out var k) ? k : default, Is.EqualTo(kill));
        Assert.That(ProtocolProfile.Kms2525.TryInbound(0x92, out var a) ? a : default, Is.EqualTo(assist));
        Assert.That(ProtocolProfile.Gms2.TryInbound(0x92, out var gk) ? gk : default, Is.EqualTo(kill));
        Assert.That(ProtocolProfile.Gms2.TryInbound(0x94, out var ga) ? ga : default, Is.EqualTo(assist));
    }

    [Test] public void AKillIsTheKillersNameAndTheNpcId() {
        var w = new ByteWriter(); w.WriteUnicodeString("Killeré"); w.WriteInt(23000024);
        Assert.That(BossKillNotice.Read(Reader(w)), Is.EqualTo(new BossKillNotice("Killeré", 23000024)));
    }

    [Test] public void AnAssistIsTheNpcId() {
        var w = new ByteWriter(); w.WriteInt(23000024);
        Assert.That(BossAssistNotice.Read(Reader(w)), Is.EqualTo(new BossAssistNotice(23000024)));
    }

    [Test] public void ABodyWithATailIsRefused() {
        var w = new ByteWriter(); w.WriteInt(23000024); w.WriteInt(1);
        Assert.Throws<PacketLayoutException>(() => BossAssistNotice.Read(Reader(w)));
    }
}
