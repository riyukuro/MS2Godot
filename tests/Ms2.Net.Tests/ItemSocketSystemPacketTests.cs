using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>Layouts from UIItemSocketSystemDialog's packet handler (@0x140f69b50) and the page readers it hands the body to
/// (FUN_140629140, FUN_140629d60, FUN_140629a30, FUN_140628a00, FUN_140628be0, FUN_1406295b0, the error handler @0x140f6c930),
/// and the page sends (FUN_140628c80, FUN_1406298b0, FUN_140629c50, FUN_140628840, FUN_140628b70, FUN_140629340).</summary>
public class ItemSocketSystemPacketTests {
    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }
    static ByteReader Reader(ByteWriter w) => new(w.Buffer.AsSpan(0, w.Length).ToArray());
    static byte[] L(long v) => BitConverter.GetBytes(v);
    static byte[] Cat(params object[] parts) {
        var list = new List<byte>();
        foreach (var p in parts) {
            if (p is byte b) list.Add(b);
            else if (p is byte[] a) list.AddRange(a);
            else throw new ArgumentException(p?.GetType().Name);
        }
        return list.ToArray();
    }

    [Test] public void OpcodesMatchBothClients() {
        // KMS2 RecvOp 0xde / SendOp 0x88 (commonfiles/opcodes.h); GMS2 upstream RecvOp / SendOp ItemSocketSystem
        Assert.That(((ushort)Inbound.ItemSocketSystem, (ushort)Outbound.ItemSocketSystem), Is.EqualTo(((ushort)0xDE, (ushort)0x88)));
        Assert.That((ProtocolProfile.Gms2.Number(Inbound.ItemSocketSystem), ProtocolProfile.Gms2.Number(Outbound.ItemSocketSystem)),
            Is.EqualTo(((ushort)0xE0, (ushort)0x89)));
    }

    [Test] public void UnlockWritesTheItemAndEachIngredient() {
        Assert.That(Bytes(new ItemSocketUnlockRequest(0x0102030405060708L, new long[] { 9, 0 })),
            Is.EqualTo(Cat((byte)0, L(0x0102030405060708L), (byte)2, L(9), L(0))));
        Assert.That(Bytes(new ItemSocketUnlockRequest(5, System.Array.Empty<long>())), Is.EqualTo(Cat((byte)0, L(5), (byte)0)));
        Assert.That(new ItemSocketUnlockRequest(5, null).Op, Is.EqualTo(Outbound.ItemSocketSystem));
    }

    [Test] public void StageUnlockWritesNoEquipmentAndNoSlot() {
        Assert.That(Bytes(new ItemSocketStageUnlockRequest(77)), Is.EqualTo(Cat((byte)2, L(0), (byte)0xFF, L(77))));
    }

    [Test] public void GemUpgradeWritesItsModeBySending() {
        Assert.That(Bytes(new ItemSocketGemUpgradeRequest(false, 11, 2, 33)), Is.EqualTo(Cat((byte)4, L(11), (byte)2, L(33))));
        Assert.That(Bytes(new ItemSocketGemUpgradeRequest(true, 0, 0xFF, 33)), Is.EqualTo(Cat((byte)6, L(0), (byte)0xFF, L(33))));
    }

    [Test] public void EquipAndUnequipPutTheSlotWhereTheClientDoes() {
        Assert.That(Bytes(new ItemSocketEquipGemRequest(11, 33, 1)), Is.EqualTo(Cat((byte)8, L(11), L(33), (byte)1)));
        Assert.That(Bytes(new ItemSocketUnequipGemRequest(11, 1, 0)), Is.EqualTo(Cat((byte)10, L(11), (byte)1, L(0))));
    }

    [Test] public void TransferWritesSourceThenTarget() {
        Assert.That(Bytes(new ItemSocketTransferRequest(11, 22)), Is.EqualTo(Cat((byte)12, L(11), L(22))));
    }

    static void Socket(ByteWriter w) {
        w.WriteByte(3); w.WriteByte(2);                                       // most 3, two open
        w.WriteBool(false);                                                   // slot 1 empty
        w.WriteBool(true); w.WriteInt(40000001);                              // slot 2: a gem, bound and locked
        w.WriteBool(true); w.WriteLong(55); w.WriteUnicodeString("Ab");
        w.WriteBool(true); w.WriteByte(1); w.WriteLong(99);
    }
    static void Transfer(ByteWriter w) {
        w.WriteInt(4); w.WriteBool(true); w.WriteInt(2); w.WriteInt(5); w.WriteByte(0); w.WriteByte(1); w.WriteBool(false);
    }

    [Test] public void UnlockResultReadsTheNewSocketAndTransfer() {
        var w = new ByteWriter(); w.WriteByte(1); w.WriteByte(1); w.WriteLong(41); w.WriteByte(1); Socket(w); w.WriteBool(true); Transfer(w);
        var r = Reader(w); var p = ItemSocketSystemPacket.Read(r);
        Assert.That((p.Op, p.Valid, p.Uid, p.Slot, p.Socket.MaxSlot, p.Socket.Gems.Count, p.Socket.Gems[0], p.Socket.Gems[1].GemId),
            Is.EqualTo(((byte)1, true, 41L, (byte)1, 3, 2, (SocketGem)null, 40000001)));
        Assert.That((p.Socket.Gems[1].BindName, p.Socket.Gems[1].LockExpireTime, p.Transfer.Count, p.Transfer.Max, p.Transfer.SocketTransferEnabled),
            Is.EqualTo(("Ab", 99L, 2, 5, true)));
        Assert.That(r.Available, Is.Zero);
    }

    [Test] public void FailedUnlockStopsAfterTheUid() {
        var w = new ByteWriter(); w.WriteByte(1); w.WriteByte(0); w.WriteLong(41);
        var p = ItemSocketSystemPacket.Read(Reader(w));
        Assert.That((p.Valid, p.Uid, p.Socket), Is.EqualTo((false, 41L, (ItemSocket)null)));
    }

    [TestCase((byte)3)]
    [TestCase((byte)7)]
    public void StageResultsReadTheRate(byte op) {
        var w = new ByteWriter(); w.WriteByte(op); w.WriteLong(0); w.WriteByte(0xFF); w.WriteLong(41); w.WriteFloat(0.25f);
        var r = Reader(w); var p = ItemSocketSystemPacket.Read(r);
        Assert.That((p.Op, p.Uid, p.Slot, p.ItemUid, p.Rate, r.Available), Is.EqualTo((op, 0L, (byte)0xFF, 41L, 0.25f, 0)));
    }

    [Test] public void UpgradeResultReadsTheNewGem() {
        var w = new ByteWriter(); w.WriteByte(5); w.WriteLong(11); w.WriteByte(1); w.WriteByte(1); w.WriteByte(4); w.WriteLong(33);
        w.WriteBool(true); w.WriteInt(40000002); w.WriteBool(false); w.WriteBool(false);
        var r = Reader(w); var p = ItemSocketSystemPacket.Read(r);
        Assert.That((p.Uid, p.Slot, p.Success, p.Grade, p.ItemUid, p.Gem.GemId, p.Gem.HasBind, r.Available),
            Is.EqualTo((11L, (byte)1, true, (byte)4, 33L, 40000002, false, 0)));
    }

    [Test] public void EquipResultReadsTheGemInTheSlot() {
        var w = new ByteWriter(); w.WriteByte(9); w.WriteLong(11); w.WriteByte(2); w.WriteBool(true); w.WriteInt(40000003); w.WriteBool(false); w.WriteBool(false);
        var r = Reader(w); var p = ItemSocketSystemPacket.Read(r);
        Assert.That((p.Uid, p.Slot, p.Gem.GemId, r.Available), Is.EqualTo((11L, (byte)2, 40000003, 0)));
    }

    [Test] public void UnequipResultReadsTheGemItemBackInTheBag() {
        var w = new ByteWriter(); w.WriteByte(11); w.WriteLong(11); w.WriteByte(2); w.WriteLong(66);
        var r = Reader(w); var p = ItemSocketSystemPacket.Read(r);
        Assert.That((p.Uid, p.Slot, p.ItemUid, r.Available), Is.EqualTo((11L, (byte)2, 66L, 0)));
    }

    [Test] public void Gms2UnequipResultCarriesNoGemItem() {
        var w = new ByteWriter(); w.WriteByte(11); w.WriteLong(11); w.WriteByte(2);
        var r = Reader(w); var p = ItemSocketSystemPacket.Read(r, ProtocolProfile.Gms2);
        Assert.That((p.Op, p.Uid, p.Slot, p.ItemUid, r.Available), Is.EqualTo(((byte)11, 11L, (byte)2, 0L, 0)));
    }

    [Test] public void AnUnequipResultWithoutTheGemStillReads() {
        var w = new ByteWriter(); w.WriteByte(11); w.WriteLong(11); w.WriteByte(2);
        var r = Reader(w); var p = ItemSocketSystemPacket.Read(r);
        Assert.That((p.Op, p.Uid, p.Slot, p.ItemUid, r.Available), Is.EqualTo(((byte)11, 11L, (byte)2, 0L, 0)));
    }

    [Test] public void TransferResultReadsBothSockets() {
        var w = new ByteWriter(); w.WriteByte(13); w.WriteLong(11); Socket(w); w.WriteLong(22); Socket(w); w.WriteBool(true); Transfer(w);
        var r = Reader(w); var p = ItemSocketSystemPacket.Read(r);
        Assert.That((p.Uid, p.Socket.Gems.Count, p.TargetUid, p.TargetSocket.Gems[1].GemId, p.Transfer.Rule, r.Available),
            Is.EqualTo((11L, 2, 22L, 40000001, 4, 0)));
    }

    [Test] public void ErrorAndRefreshRead() {
        var w = new ByteWriter(); w.WriteByte(18); w.WriteByte(8); w.WriteInt(21);
        var p = ItemSocketSystemPacket.Read(Reader(w));
        Assert.That((p.Op, p.ErrorOp, p.Result), Is.EqualTo(((byte)18, (byte)8, 21)));
        var w2 = new ByteWriter(); w2.WriteByte(16);
        Assert.That(ItemSocketSystemPacket.Read(Reader(w2)).Op, Is.EqualTo((byte)16));
    }

    [Test] public void ExtraBytesAreAnError() {
        var w = new ByteWriter(); w.WriteByte(11); w.WriteLong(11); w.WriteByte(2); w.WriteLong(66); w.WriteByte(0);
        Assert.That(() => ItemSocketSystemPacket.Read(Reader(w)), Throws.Exception);
    }

    // CItemSocket::SetGemInfo / RemoveGem (itemsocket.cpp:532, :564), what the scene state's op 9 / 11 does to the item
    [Test] public void SocketGemPutInAndTakenOut() {
        var s = new ItemSocket { MaxSlot = 3 };
        s.Gems.Add(new SocketGem()); s.Gems.Add(new SocketGem());
        Assert.That(s.SetGemInfo(2, new SocketGem { GemId = 40200001 }), Is.False);      // past the open slots
        Assert.That(s.SetGemInfo(0, null), Is.False);
        Assert.That(s.SetGemInfo(1, new SocketGem { GemId = 40200001 }), Is.True);
        Assert.That(s.Gems[1].GemId, Is.EqualTo(40200001));
        Assert.That(s.RemoveGem(1)?.GemId, Is.EqualTo(40200001));
        Assert.That((s.Gems.Count, s.Gems[1]?.GemId), Is.EqualTo((2, (int?)0)));
        Assert.That(s.RemoveGem(5), Is.Null);
    }
}
