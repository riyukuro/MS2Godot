using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The world champion packets (UIWorldChampionRewardDialog::OnPacket, uiworldchampionrewarddialog.cpp:243-274, and its
/// mode 8 / 9 sends) and the inbound HomeAction's UGC OX stage (CSceneStateGame::OnHomeAction, scenestategame.cpp:8321;
/// FUN_140e00b40, unit_140dfef30_ugcoxevent.cpp:533).</summary>
public class WorldChampionPacketTests {
    static ByteReader R(System.Action<ByteWriter> f) { var w = new ByteWriter(); f(w); return new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()); }

    [Test]
    public void TheOpcodesMatchTheClientAndTheGms2Table() {
        // opcodes.h: RecvOp::HomeAction 0xEA, RecvOp::WorldChampion 0x11E, SendOp::WorldChampion 0xAF; GMS2: recv HomeAction 0xEC
        // (upstream SendOp), recv WorldChampion 0x120 and send WorldChampion 0xB1 (opcodes-kms2.tsv, +2 from KMS)
        Assert.That((ushort)Inbound.HomeAction, Is.EqualTo(0xEA));
        Assert.That((ushort)Inbound.WorldChampion, Is.EqualTo(0x11E));
        Assert.That((ushort)Outbound.WorldChampion, Is.EqualTo(0xAF));
        Assert.That(RcLane.Gms2Inbound(Inbound.HomeAction), Is.EqualTo(0xEC));
        Assert.That(RcLane.Gms2Inbound(Inbound.WorldChampion), Is.EqualTo(0x120));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.WorldChampion), Is.EqualTo(0xB1));
        Assert.That(ProtocolProfile.Kms2525.Number(Outbound.WorldChampion), Is.EqualTo(0xAF));
    }

    [Test]
    public void ModeEightReadsTheSeasonAndItsRewards() {
        var r = R(w => {
            w.WriteByte(8); w.WriteInt(3); w.WriteLong(1700000000); w.WriteLong(1700600000); w.WriteByte(12); w.WriteByte(4);
            w.WriteInt(2000062); w.WriteInt(3);
            w.WriteInt(10); w.WriteInt(unchecked((int)0xF0000001)); w.WriteInt(30);
        });
        var m = WorldChampionMessage.Read(r);
        Assert.That(m, Is.EqualTo(new WorldChampionSeason(3, 1700000000, 1700600000, 12, 4, 2000062, new uint[] { 10, 0xF0000001, 30 })));
        Assert.That(r.Available, Is.EqualTo(0));
    }

    [Test]
    public void ModesTenAndElevenRead() {
        var r = R(w => { w.WriteByte(10); w.WriteLong(1800000000); });
        Assert.That(WorldChampionMessage.Read(r), Is.EqualTo(new WorldChampionNextSeason(1800000000)));
        Assert.That(r.Available, Is.EqualTo(0));
        var m = WorldChampionMessage.Read(R(w => w.WriteByte(11)));
        Assert.That(m.Mode, Is.EqualTo(WorldChampionMessage.NoSeasonMode));
        Assert.That(WorldChampionMessage.Read(R(w => { w.WriteByte(9); w.WriteInt(1); })), Is.EqualTo(new WorldChampionOther(9)));
    }

    [Test]
    public void TheRequestsWriteTheirMode() {
        foreach (byte mode in new byte[] { WorldChampionRequest.Open, WorldChampionRequest.Move }) {
            var w = new ByteWriter();
            var p = new WorldChampionRequest(mode);
            p.Write(w);
            Assert.That(p.Op, Is.EqualTo(Outbound.WorldChampion));
            Assert.That(w.Buffer.AsSpan(0, w.Length).ToArray(), Is.EqualTo(new[] { mode }));
        }
    }

    [Test]
    public void HomeActionReadsTheUgcOxStage() {
        foreach (byte sub in new byte[] { 0xd, 0xe, 0xf }) {
            var r = R(w => { w.WriteByte(10); w.WriteByte(sub); w.WriteLong(55); w.WriteByte(2); w.WriteByte(3); w.WriteLong(1000000); w.WriteLong(250000); });
            Assert.That(HomeActionMessage.Read(r), Is.EqualTo(new UgcOxStage(sub, 55, 2, 3, 1000000, 250000)), $"sub {sub}");
            Assert.That(r.Available, Is.EqualTo(0));
        }
    }

    [Test]
    public void HomeActionKeepsTheOtherKindsAndSubTypes() {
        Assert.That(HomeActionMessage.Read(R(w => { w.WriteByte(10); w.WriteByte(3); w.WriteLong(1); })), Is.EqualTo(new HomeActionOther(10, 3)), "an OX sub type no reader takes");
        foreach (byte kind in new byte[] { 4, 6, 7, 11, 12 })   // kind 5 is the survey (SurveyPacketTests)
            Assert.That(HomeActionMessage.Read(R(w => { w.WriteByte(kind); w.WriteInt(1); })), Is.EqualTo(new HomeActionOther(kind, 0)), $"kind {kind}");
    }
}
