using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>Inbound RoomStageDungeon (CNetworkService::OnRoomStageDungeon @0x14153e180): the player's dungeon stage is created or cleared.</summary>
public class RoomStageDungeonPacketTests {
    static ByteReader R(Action<ByteWriter> f) { var w = new ByteWriter(); f(w); return new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()); }

    [Test]
    public void TheOpcodesAreTheClientsRecvOpsOfBothProfiles() {
        Assert.That(((ushort)Inbound.RoomStageDungeon, (ushort)Inbound.DungeonMission), Is.EqualTo(((ushort)0xFF, (ushort)0x100)));
        Assert.That((ProtocolProfile.Gms2.Number(Inbound.RoomStageDungeon), ProtocolProfile.Gms2.Number(Inbound.DungeonMission)), Is.EqualTo((0x101, 0x102)));
    }

    [Test]
    public void KindZeroCreatesTheStageWithRoomStageAndFlag() {
        var p = RoomStageDungeonPacket.Read(R(w => { w.WriteByte(0); w.WriteInt(21001001); w.WriteByte(3); w.WriteBool(true); w.WriteByte(9); }), ProtocolProfile.Kms2525);
        Assert.That(p, Is.EqualTo(new RoomStageDungeonPacket(true, 21001001, 3, true)), "bytes left in the body are not looked at");
    }

    [Test]
    public void KindOneClearsTheStageWithoutReadingMore() {
        var p = RoomStageDungeonPacket.Read(R(w => w.WriteByte(1)), ProtocolProfile.Kms2525);
        Assert.That(p, Is.EqualTo(new RoomStageDungeonPacket(false, 0, 0, false)));
    }

    [Test]
    public void AnotherKindDoesNothing() {
        Assert.That(RoomStageDungeonPacket.Read(R(w => { w.WriteByte(2); w.WriteInt(5); }), ProtocolProfile.Kms2525), Is.Null);
    }

    // GMS2 bodies as they were recorded: an i32 follows both kinds.
    [TestCase("0035A56F01000000000000", true, 24094005)]
    [TestCase("0100000000", false, 0)]
    public void TheGlobalPacketIsReadToItsEnd(string hex, bool create, int room) {
        var r = new ByteReader(Convert.FromHexString(hex));
        Assert.That(RoomStageDungeonPacket.Read(r, ProtocolProfile.Gms2), Is.EqualTo(new RoomStageDungeonPacket(create, room, 0, false)));
        Assert.That(r.Available, Is.Zero);
    }

    // The KMS client reads no such i32, and a global server that leaves it out is understood.
    [Test]
    public void TheLastIntIsTheGlobalClientsOnly() {
        var kms = R(w => { w.WriteByte(1); w.WriteInt(0); });
        RoomStageDungeonPacket.Read(kms, ProtocolProfile.Kms2525);
        Assert.That(kms.Available, Is.EqualTo(4));
        Assert.That(RoomStageDungeonPacket.Read(R(w => w.WriteByte(1)), ProtocolProfile.Gms2), Is.EqualTo(new RoomStageDungeonPacket(false, 0, 0, false)));
    }

    [Test]
    public void EveryRecordedGlobalPacketIsReadToItsEnd() {
        var packets = Gms2Sniffs.Inbound("gms2", ProtocolProfile.Gms2.Number(Inbound.RoomStageDungeon));
        Assert.That(packets, Is.Not.Empty);
        foreach (var (file, data) in packets) {
            var r = new ByteReader(data);
            Assert.That(RoomStageDungeonPacket.Read(r, ProtocolProfile.Gms2), Is.Not.Null, file);
            Assert.That(r.Available, Is.Zero, file);
            Assert.That(data[^4..], Is.All.Zero, file);
        }
    }
}
