using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>Worldmap (KMS 0x84, GMS2 0x86; UIWorldMapDialog::vfunc_79) and RequestWorldmap (KMS 0x4A, GMS2 0x4B).</summary>
public class WorldmapPacketTests {
    static ByteReader R(Action<ByteWriter> f) { var w = new ByteWriter(); f(w); return new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()); }
    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    static void Boss(ByteWriter w, int npc, int field, short channel, byte type = 1) {
        w.WriteInt(npc); w.WriteInt(field); w.WriteShort(channel); w.WriteLong(1_700_000_000); w.WriteByte(type);
    }

    [Test] public void IconPacketReadsEveryGroupThenTheSecondListThenTheRanks() {
        var r = R(w => {
            w.WriteByte(0);
            w.WriteByte(1); w.WriteInt(2);                                          // type 1, two groups
            w.WriteInt(2); Boss(w, 23000094, 2000062, 3); Boss(w, 23000094, 2000062, 1);
            w.WriteInt(1); Boss(w, 23000013, 2000063, 2);
            w.WriteByte(1);                                                          // a second list
            w.WriteByte(1); w.WriteInt(1); w.WriteInt(1); Boss(w, 23000001, 2000064, 5, 2);
            w.WriteByte(1); w.WriteByte(3); w.WriteInt(1);                           // the ranks
            w.WriteInt(2000062); w.WriteInt(2); w.WriteShort(4);
        });
        var m = Worldmap.Read(r);
        Assert.That(m.Mode, Is.EqualTo(0));
        Assert.That(m.Npcs.Select(n => (n.NpcId, n.FieldId, (int)n.Channel, (int)n.Type)),
            Is.EqualTo(new[] { (23000094, 2000062, 3, 1), (23000094, 2000062, 1, 1), (23000013, 2000063, 2, 1) }), "packet order, groups joined");
        Assert.That(m.Extra.Single().Type, Is.EqualTo(2));
        Assert.That(m.Additional, Is.EqualTo(new[] { new WorldmapRanking(2000062, 2, 4) }));
        Assert.That(r.Available, Is.EqualTo(0));
    }

    [Test] public void TheGms2ServersIconPacketHasNoRanks() {
        // the upstream server's Load: the boss groups, bool false (no second list), then byte 3 where the client reads the
        // ranks flag (3 != 1: no ranks) and an i32 0 the client never reads
        var r = R(w => {
            w.WriteByte(0);
            w.WriteBool(true); w.WriteInt(1); w.WriteInt(1); Boss(w, 23000094, 2000062, 1);
            w.WriteBool(false);
            w.WriteByte(3); w.WriteInt(0);
        });
        var m = Worldmap.Read(r);
        Assert.That(m.Npcs, Has.Count.EqualTo(1));
        Assert.That(m.Extra, Is.Null);
        Assert.That(m.Additional, Is.Null);
    }

    [Test] public void AnotherListTypeHasNoRecords() {
        var m = Worldmap.Read(R(w => { w.WriteByte(0); w.WriteByte(0); w.WriteByte(0); w.WriteByte(0); }));
        Assert.That(m.Npcs, Is.Empty);
        Assert.That(m.Extra, Is.Null);
        Assert.That(m.Additional, Is.Null);
        var a = Worldmap.Read(R(w => { w.WriteByte(1); w.WriteByte(2); }));
        Assert.That(a.Additional, Is.Empty, "only type 3 carries ranks");
    }

    [Test] public void RankPacketIsTheRanksAlone() {
        var r = R(w => { w.WriteByte(1); w.WriteByte(3); w.WriteInt(2); w.WriteInt(1); w.WriteInt(1); w.WriteShort(1); w.WriteInt(2); w.WriteInt(3); w.WriteShort(7); });
        var m = Worldmap.Read(r);
        Assert.That(m.Npcs, Is.Null);
        Assert.That(m.Extra, Is.Null);
        Assert.That(m.Additional, Is.EqualTo(new[] { new WorldmapRanking(1, 1, 1), new WorldmapRanking(2, 3, 7) }));
        Assert.That(r.Available, Is.EqualTo(0));
    }

    [Test] public void OtherModesReadNothingMore() {
        var r = R(w => { w.WriteByte(2); w.WriteByte(9); });
        var m = Worldmap.Read(r);
        Assert.That(m.Mode, Is.EqualTo(2));
        Assert.That(m.Npcs, Is.Null);
        Assert.That(m.Additional, Is.Null);
        Assert.That(r.Available, Is.EqualTo(1));
    }

    [Test] public void RequestsWriteTheClientsLayouts() {
        Assert.That(Bytes(new RequestWorldmapIcons(2, 102)), Is.EqualTo(new byte[] { 0, 2, 102, 0, 0, 0 }));
        Assert.That(Bytes(new RequestWorldmapAdditional(103)), Is.EqualTo(new byte[] { 1, 103, 0, 0, 0 }));
        Assert.That(new RequestWorldmapIcons(0, 0).Op, Is.EqualTo(Outbound.RequestWorldmap));
        Assert.That(new RequestWorldmapAdditional(0).Op, Is.EqualTo(Outbound.RequestWorldmap));
    }

    [Test] public void NumberOnBothProfiles() {
        Assert.That(ProtocolProfile.Kms2525.Number(Inbound.Worldmap), Is.EqualTo((ushort) 0x84));
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.Worldmap), Is.EqualTo((ushort) 0x86));
        Assert.That(ProtocolProfile.Kms2525.Number(Outbound.RequestWorldmap), Is.EqualTo((ushort) 0x4A));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.RequestWorldmap), Is.EqualTo((ushort) 0x4B));
    }
    // the event field: UIEnterEventFieldDialog::OnEnterConfirm (@0x140f40340), UIWorldMapDialog::MoveByPortal (:1510) and vfunc_79 (:413)
    [Test] public void EventFieldRequestsWriteTheClientsLayouts() {
        Assert.That(Bytes(new EnterEventFieldRequest()), Is.Empty, "EnterEventField has no body");
        Assert.That(Bytes(new RequestMoveEventField(63000060)), Is.EqualTo(BitConverter.GetBytes(63000060)));
        Assert.That(new EnterEventFieldRequest().Op, Is.EqualTo(Outbound.EnterEventField));
        Assert.That(new RequestMoveEventField(0).Op, Is.EqualTo(Outbound.RequestMoveEventField));
    }

    [Test] public void MoveEventFieldIsOneByte() {
        var r = R(w => { w.WriteByte(1); w.WriteByte(9); });
        Assert.That(MoveEventField.Read(r).Mode, Is.EqualTo(1));
        Assert.That(r.Available, Is.EqualTo(1));
    }

    [Test] public void EventFieldNumbersOnBothProfiles() {
        Assert.That(ProtocolProfile.Kms2525.Number(Outbound.EnterEventField), Is.EqualTo((ushort) 0x85));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.EnterEventField), Is.EqualTo((ushort) 0x86));
        Assert.That(ProtocolProfile.Kms2525.Number(Outbound.RequestMoveEventField), Is.EqualTo((ushort) 0x54));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.RequestMoveEventField), Is.EqualTo((ushort) 0x55));
        Assert.That(ProtocolProfile.Kms2525.Number(Inbound.MoveEventField), Is.EqualTo((ushort) 0x85));
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.MoveEventField), Is.EqualTo((ushort) 0x87));
    }
}
