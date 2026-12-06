using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>Inbound HideAndSeek: CSceneStateGame::OnHideAndSeek (scenestategame.cpp:5208), the record HideAndSeek::Info::FUN_14050a320
/// (commonfiles/hideandseek.cpp:120-131) the watch dialog's mode 7 (:5318-5340) and the result dialog's mode 8 (:5349-5365).</summary>
public class HideAndSeekPacketTests {
    static ByteReader R(System.Action<ByteWriter> f) { var w = new ByteWriter(); f(w); return new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()); }

    [Test]
    public void HideAndSeekHasItsOpcodeOnBothProfiles() {
        Assert.That((ushort)Inbound.HideAndSeek, Is.EqualTo(0x12B), "commonfiles/opcodes.h:296");
        Assert.That(RcLane.Gms2Inbound(Inbound.HideAndSeek), Is.EqualTo(0x12D), "upstream SendOp HideAndSeek");
    }

    [Test]
    public void ModeZeroReadsTheRecordWithTheHiderValueForTeamOne() {
        var r = R(w => {
            w.WriteByte(0); w.WriteInt(77); w.WriteBool(true); w.WriteBool(true); w.WriteBool(false);
            w.WriteLong(12345); w.WriteInt(3); w.WriteByte(1); w.WriteInt(9);
        });
        var m = HideAndSeekMessage.Read(r);
        Assert.That(m, Is.EqualTo(new HideAndSeekInfo(77, true, true, false, 12345, 3, 1, 9)));
        Assert.That(r.Available, Is.EqualTo(0));
    }

    [Test]
    public void ModeZeroOfAnotherTeamHasNoHiderValue() {
        var r = R(w => {
            w.WriteByte(0); w.WriteInt(5); w.WriteBool(false); w.WriteBool(false); w.WriteBool(true);
            w.WriteLong(-1); w.WriteInt(0); w.WriteByte(2); w.WriteInt(0x7777);
        });
        var m = (HideAndSeekInfo)HideAndSeekMessage.Read(r);
        Assert.That((m.Team, m.HiderValue, m.Flag3, m.Exp), Is.EqualTo(((byte)2, 0, true, -1L)));
        Assert.That(r.Available, Is.EqualTo(4), "the trailing int is not part of the record");
    }

    [Test]
    public void ModeSevenReadsTheWatchDialog() {
        var r = R(w => { w.WriteByte(7); w.WriteInt(42); w.WriteInt(-3); w.WriteBool(true); w.WriteBool(true); });
        Assert.That(HideAndSeekMessage.Read(r), Is.EqualTo(new HideAndSeekWatch(42, -3, true, true)));
        Assert.That(r.Available, Is.EqualTo(0));
    }

    [Test]
    public void ModeEightReadsTheResultDialog() {
        var r = R(w => { w.WriteByte(8); w.WriteInt(42); w.WriteInt(3); w.WriteInt(20300001); w.WriteInt(7); w.WriteInt(5); });
        Assert.That(HideAndSeekMessage.Read(r), Is.EqualTo(new HideAndSeekResult(42, 3, 20300001, 7, 5)));
        Assert.That(r.Available, Is.EqualTo(0));
    }

    [Test]
    public void ModeThreeReadsTheEnd() {
        var r = R(w => { w.WriteByte(3); w.WriteInt(42); });
        Assert.That(HideAndSeekMessage.Read(r), Is.EqualTo(new HideAndSeekEnd(42)), "scenestategame.cpp:5274-5287");
        Assert.That(r.Available, Is.EqualTo(0));
    }

    [Test]
    public void OtherModesKeepTheirMode() {
        foreach (byte mode in new byte[] { 1, 2, 4, 5, 6 }) {
            var m = HideAndSeekMessage.Read(R(w => { w.WriteByte(mode); w.WriteInt(1); }));
            Assert.That(m, Is.EqualTo(new HideAndSeekOther(mode)), $"mode {mode}");
        }
    }
}
