using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>Layouts from UIItemSocketScrollDialog::OnItemSocketScrollPacket (@0x140f64a20) and its readers FUN_140f67170,
/// FUN_140f672a0 / FUN_14062a230 and FUN_140f67650 (uiitemsocketscrolldialog.cpp:400-600, itemsocketsystemutil.cpp:1102), and
/// SendItemSocketScroll (:519).</summary>
public class ItemSocketScrollPacketTests {
    static ByteReader Reader(ByteWriter w) => new(w.Buffer.AsSpan(0, w.Length).ToArray());
    static string Hex(IOutPacket p) {
        var w = new ByteWriter();
        p.Write(w);
        return Convert.ToHexString(w.Buffer.AsSpan(0, w.Length).ToArray());
    }

    [Test] public void OpcodesMatchBothClients() {
        // KMS2 RecvOp 0xe3 / SendOp 0x8b (commonfiles/opcodes.h); GMS2 upstream RecvOp / SendOp ItemSocketScroll
        Assert.That(((ushort)Inbound.ItemSocketScroll, (ushort)Outbound.ItemSocketScroll), Is.EqualTo(((ushort)0xE3, (ushort)0x8B)));
        Assert.That((ProtocolProfile.Gms2.Number(Inbound.ItemSocketScroll), ProtocolProfile.Gms2.Number(Outbound.ItemSocketScroll)),
            Is.EqualTo(((ushort)0xE5, (ushort)0x8C)));
    }

    [Test] public void UseReadsScrollChanceAndCount() {
        // FUN_140629fa0 (:798): i64 uid, i32 value, u8 byte
        var w = new ByteWriter(); w.WriteByte(0); w.WriteLong(0x1122334455L); w.WriteInt(10000); w.WriteByte(3);
        var r = Reader(w); var p = ItemSocketScrollPacket.Read(r);
        Assert.That((p.Type, p.ScrollUid, p.Value, p.Count, r.Available), Is.EqualTo(((byte)0, 0x1122334455L, 10000u, (byte)3, 0)));
    }

    [Test] public void ErrorReadsTypeAndCode() {
        var w = new ByteWriter(); w.WriteByte(3); w.WriteByte(0); w.WriteInt(9);
        var r = Reader(w); var p = ItemSocketScrollPacket.Read(r);
        Assert.That((p.Type, p.ErrorType, p.Code, r.Available), Is.EqualTo(((byte)3, (byte)0, 9, 0)));
    }

    [Test] public void UsedLeavesItsBodyForTheWindow() {
        var w = new ByteWriter(); w.WriteByte(2); w.WriteByte(1);
        var r = Reader(w); var p = ItemSocketScrollPacket.Read(r);
        Assert.That((p.Type, r.Available), Is.EqualTo(((byte)2, 1)));
    }

    static ByteWriter Used(bool flag, long uid, byte count, bool body) {
        var w = new ByteWriter(); w.WriteBool(flag); w.WriteLong(uid); w.WriteByte(count);
        if (!body) return w;
        w.WriteInt(7);
        w.WriteByte(3); w.WriteByte(2);                                       // CItemSocket: most 3, two open
        w.WriteBool(false);                                                   // slot 1 empty
        w.WriteBool(true); w.WriteInt(40000001);                              // slot 2: a gem, bound and locked
        w.WriteBool(true); w.WriteLong(55); w.WriteUnicodeString("Ab");
        w.WriteBool(true); w.WriteByte(1); w.WriteLong(99);
        return w;
    }

    [Test] public void UsedReadsTheSocketOfTheWindowsItem() {
        var r = Reader(Used(true, 41, 2, body: true));
        var u = ItemSocketScrollPacket.ReadUsed(r, 41);
        Assert.That((u.Flag, u.Uid, u.Count, u.HasSocket, u.TransferCount, r.Available), Is.EqualTo((true, 41L, (byte)2, true, 7, 0)));
        Assert.That((u.Socket.MaxSlot, u.Socket.Gems.Count, u.Socket.Gems[0]), Is.EqualTo((3, 2, (SocketGem)null)));
        var g = u.Socket.Gems[1];
        Assert.That((g.GemId, g.HasBind, g.BindCharacterId, g.BindName, g.HasLock, g.LockState, g.LockExpireTime),
            Is.EqualTo((40000001, true, 55L, "Ab", true, (byte)1, 99L)));
    }

    [Test] public void UsedStopsAfterTheCountForAFailOrAnotherItem() {
        // FUN_14062a230: the rest only with flag 1 and the uid of the window's item
        var fail = Reader(Used(false, 41, 0, body: false));
        Assert.That(ItemSocketScrollPacket.ReadUsed(fail, 41), Is.EqualTo(new ItemSocketScrollUsed(false, 41, 0, false, 0, null)));
        Assert.That(fail.Available, Is.EqualTo(0));
        var other = Reader(Used(true, 42, 1, body: true));
        var u = ItemSocketScrollPacket.ReadUsed(other, 41);
        Assert.That((u.Flag, u.Uid, u.HasSocket), Is.EqualTo((true, 42L, false)));
    }

    [Test] public void UsedReadsNothingWithoutAnItem() {
        var r = Reader(Used(true, 41, 2, body: true));
        int before = r.Available;
        Assert.That((ItemSocketScrollPacket.ReadUsed(r, 0), r.Available), Is.EqualTo((default(ItemSocketScrollUsed), before)));
    }

    [Test] public void RequestWritesOneItemAndScroll() {
        // SendItemSocketScroll (:519): Encode1(1), FUN_14062a040: i64 item, i64 scroll
        Assert.That(Hex(new ItemSocketScrollRequest(0x0102, 0x0304)), Is.EqualTo("01" + "0201000000000000" + "0403000000000000"));
        Assert.That(new ItemSocketScrollRequest(1, 2).Op, Is.EqualTo(Outbound.ItemSocketScroll));
    }
}
