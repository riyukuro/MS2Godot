using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The field war announce (CSceneStateGame::OnFieldWar, scenestategame.cpp:9102-9124) and the side popup's
/// onEnterFieldWar send (UISidePopupTalk::vfunc_28, uisidepopuptalk_1.cpp:157-162).</summary>
public class FieldWarPacketTests {
    static ByteReader R(System.Action<ByteWriter> f) { var w = new ByteWriter(); f(w); return new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()); }

    [Test]
    public void TheOpcodesMatchTheClientAndBothProtocols() {
        // opcodes.h: RecvOp::FieldWar 0x11F, SendOp::SidePopup 0xB6; GMS2: recv FieldWar 0x121 (+2 band), send SidePopup 0xB8
        // (upstream RecvOp)
        Assert.That((ushort)Inbound.FieldWar, Is.EqualTo(0x11F));
        Assert.That((ushort)Outbound.SidePopup, Is.EqualTo(0xB6));
        Assert.That(RcLane.Gms2Inbound(Inbound.FieldWar), Is.EqualTo(0x121));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.SidePopup), Is.EqualTo(0xB8));
        Assert.That(ProtocolProfile.Kms2525.Number(Outbound.SidePopup), Is.EqualTo(0xB6));
    }

    [Test]
    public void ModeZeroReadsTheIdAndTheExpireTime() {
        var r = R(w => { w.WriteByte(0); w.WriteInt(10000003); w.WriteLong(1_800_000_123); });
        Assert.That(FieldWarMessage.Read(r), Is.EqualTo(new FieldWarAnnounce(10000003, 1_800_000_123)));
        Assert.That(r.Available, Is.EqualTo(0));
    }

    [Test]
    public void OtherModesAreNotRead() {
        var r = R(w => { w.WriteByte(1); w.WriteInt(7); });
        Assert.That(FieldWarMessage.Read(r), Is.EqualTo(new FieldWarOther(1)));
        Assert.That(r.Available, Is.EqualTo(4), "the client reads nothing past a mode other than 0");
    }

    [Test]
    public void TheEnterWritesModeOne() {
        var w = new ByteWriter();
        var p = new SidePopupRequest(SidePopupRequest.EnterFieldWar);
        p.Write(w);
        Assert.That(p.Op, Is.EqualTo(Outbound.SidePopup));
        Assert.That(w.Buffer.AsSpan(0, w.Length).ToArray(), Is.EqualTo(new byte[] { 1 }));
    }
}
