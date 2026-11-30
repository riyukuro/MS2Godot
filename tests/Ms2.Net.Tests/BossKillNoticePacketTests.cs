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
