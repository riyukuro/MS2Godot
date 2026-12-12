using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>SurvivalEvent (KMS 0x116, GMS2 0x118): the restored client's CSurvivalStormManager::OnPacket modes
/// (maplesurvival.cpp:687-760), each read in the client's order and to the end.</summary>
public class RcSurvivalEventTests {
    static ByteReader R(Action<ByteWriter> f) { var w = new ByteWriter(); f(w); return new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()); }

    [Test] public void AddZoneIsIdRadiusStepPositionPreviewRadiusAndPreview() {
        var r = R(w => {
            w.WriteByte(0); w.WriteShort(3); w.WriteShort(1500); w.WriteShort(2);
            w.WriteFloat(10f); w.WriteFloat(-20f); w.WriteFloat(30f);
            w.WriteShort(600); w.WriteFloat(1f); w.WriteFloat(2f); w.WriteFloat(3f);
        });
        var p = SurvivalEventPacket.Read(r);
        Assert.That(p.Mode, Is.EqualTo(SurvivalEventPacket.AddZoneMode));
        Assert.That(p.Zone, Is.EqualTo(new SurvivalStormZone(3, 1500, 2, 10f, -20f, 30f, 600, 1f, 2f, 3f)));
        Assert.That(r.Available, Is.Zero);
    }

    [Test] public void UpdateZoneIsIdFloatRadiusAndPosition() {
        var p = SurvivalEventPacket.Read(R(w => { w.WriteByte(1); w.WriteShort(3); w.WriteFloat(812.5f); w.WriteFloat(4f); w.WriteFloat(5f); w.WriteFloat(6f); }));
        Assert.That((p.ZoneId, p.Radius, p.X, p.Y, p.Z), Is.EqualTo(((short)3, 812.5f, 4f, 5f, 6f)));
    }

    [Test] public void RemoveTakesAnIdClearAndShrinkStartNothing() {
        Assert.That(SurvivalEventPacket.Read(R(w => { w.WriteByte(2); w.WriteShort(7); })).ZoneId, Is.EqualTo((short)7));
        Assert.That(SurvivalEventPacket.Read(R(w => w.WriteByte(3))).Mode, Is.EqualTo(SurvivalEventPacket.ClearZonesMode));
        Assert.That(SurvivalEventPacket.Read(R(w => w.WriteByte(5))).Mode, Is.EqualTo(SurvivalEventPacket.ShrinkStartMode));
    }

    /// <summary>Modes 4 and 6: (unsigned short)ReadInt16 (maplesurvival.cpp:741, :752).</summary>
    [Test] public void ShrinkReadyAndCountdownSecondsAreUnsigned() {
        Assert.That(SurvivalEventPacket.Read(R(w => { w.WriteByte(4); w.WriteShort(30); })).Seconds, Is.EqualTo((ushort)30));
        Assert.That(SurvivalEventPacket.Read(R(w => { w.WriteByte(6); w.WriteShort(-1); })).Seconds, Is.EqualTo((ushort)0xFFFF));
    }

    [Test] public void AKnownModeWithBytesLeftFails() {
        Assert.Throws<PacketLayoutException>(() => SurvivalEventPacket.Read(R(w => { w.WriteByte(3); w.WriteByte(0); })));
        Assert.Throws<PacketLayoutException>(() => SurvivalEventPacket.Read(R(w => { w.WriteByte(2); w.WriteShort(1); w.WriteByte(9); })));
    }

    /// <summary>The client's empty default (maplesurvival.cpp:757-758): the body stays unread.</summary>
    [Test] public void AnUnknownModeLeavesTheBodyUnread() {
        var r = R(w => { w.WriteByte(9); w.WriteInt(1); });
        Assert.That(SurvivalEventPacket.Read(r).Mode, Is.EqualTo((byte)9));
        Assert.That(r.Available, Is.EqualTo(4));
    }

    [Test] public void NumberOnBothProfiles() {
        Assert.That(ProtocolProfile.Kms2525.Number(Inbound.SurvivalEvent), Is.EqualTo((ushort) 0x116));
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.SurvivalEvent), Is.EqualTo((ushort) 0x118));
    }

    [Test] public void EveryRecordedGms2PacketReadsToTheEnd() {
        var all = Gms2Sniffs.Inbound("gms2", ProtocolProfile.Gms2.Number(Inbound.SurvivalEvent));
        foreach (var (file, data) in all) {
            var r = new ByteReader(data);
            var m = SurvivalEventPacket.Read(r);
            Assert.That(m.Mode, Is.LessThanOrEqualTo(SurvivalEventPacket.CountdownMode), file);
            Assert.That(r.Available, Is.EqualTo(0), file);
        }
        TestContext.Progress.WriteLine($"SurvivalEvent: {all.Count} recorded GMS2 packets");
    }
}
