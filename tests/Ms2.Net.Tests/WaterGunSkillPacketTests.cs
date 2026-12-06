using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>CSceneStateGame::OnWaterGunSkill (@0x14173f280, scenestategame.cpp:6884) and WaterGunBattleInfo::Read (@0x1408fdfe0).</summary>
public class WaterGunSkillPacketTests {
    static ByteReader Reader(ByteWriter w) => new(w.Buffer.AsSpan(0, w.Length).ToArray());

    [Test] public void TheNumbersFollowTheProfiles() {
        Assert.That(ProtocolProfile.Kms2525.Number(Inbound.WaterGunSkill), Is.EqualTo(0x12F));
        // opcodes-kms2.tsv: recv 0x12f -> 0x131 WaterGunSkill (confirmed, +2); GMS2 0x12F is Payback
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.WaterGunSkill), Is.EqualTo(0x131));
        Assert.That(ProtocolProfile.Gms2.Is(0x12F, Inbound.WaterGunSkill), Is.False);
    }

    [Test] public void Mode0ReadsTheFlagAndTheValue() {
        var w = new ByteWriter(); w.WriteByte(0); w.WriteInt(77); w.WriteBool(true); w.WriteInt(5);
        var r = Reader(w);
        var m = WaterGunSkillMessage.Read(r);
        r.ExpectEnd("watergun");
        Assert.That(m, Is.EqualTo(new WaterGunInfo(77, true, 5)));
    }

    [Test] public void Modes1And2ReadThePcAndTheSkillSet() {
        foreach (byte mode in new byte[] { 1, 2 }) {
            var w = new ByteWriter(); w.WriteByte(mode); w.WriteInt(9); w.WriteInt(1234);
            var r = Reader(w);
            var m = (WaterGunSkillSet)WaterGunSkillMessage.Read(r);
            r.ExpectEnd("watergun");
            Assert.That((m.ObjectId, m.SkillSetId, m.On), Is.EqualTo((9, 1234, mode == 1)));
        }
    }

    [Test] public void AnotherModeReadsNothingMore() {
        var w = new ByteWriter(); w.WriteByte(3);
        var r = Reader(w);
        Assert.That(WaterGunSkillMessage.Read(r), Is.EqualTo(new WaterGunOther(3)));
        r.ExpectEnd("watergun");
    }
}
