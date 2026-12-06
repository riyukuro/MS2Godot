using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// The maid packets: FieldMaid (CFieldMaidManager::OnPacket @0x14127e250), UserMaid (CUserMaidManager::OnPacket @0x14127e550),
/// MaidCraftItem (CManufactureManager::OnPacket, manufacturemanager.cpp:173) and the Maid / MaidCraftItem sends, on both
/// protocol profiles.
/// </summary>
public class MaidPacketTests {
    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }
    static ByteReader R(Action<ByteWriter> f) { var w = new ByteWriter(); f(w); return new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()); }
    static byte[] B(Action<ByteWriter> f) { var w = new ByteWriter(); f(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    static readonly MaidProfile Profile = new("Chef", "Mira", "3/4", "Pisces", "160", "50", "Cook", "Soup", "Tea", "Rain", "Books", "Owner", "Home");

    /// <summary>CMaid::ReadFromPacket's fields in the client order, written by hand.</summary>
    static void WriteMaid(ByteWriter w, byte mode, long uid, int[] list) {
        w.WriteByte(mode);
        w.WriteLong(11); w.WriteLong(uid); w.WriteLong(1_700_000_000); w.WriteLong(1_700_000_100); w.WriteLong(22);
        w.WriteInt(20300001); w.WriteInt(5); w.WriteByte(1); w.WriteInt(45); w.WriteInt(3); w.WriteInt(1200); w.WriteLong(1_800_000_000);
        w.WriteInt(list.Length);
        foreach (int v in list) w.WriteLong(v);
        foreach (var s in new[] { "Chef", "Mira", "3/4", "Pisces", "160", "50", "Cook", "Soup", "Tea", "Rain", "Books", "Owner", "Home" })
            w.WriteUnicodeString(s);
    }

    static MaidRecord Expected(byte mode, long uid, int[] list) =>
        new(mode, 11, uid, 1_700_000_000, 1_700_000_100, 22, 20300001, 5, 1, 45, 3, 1200, 1_800_000_000, list, Profile);

    static void AssertMaid(MaidRecord m, MaidRecord e) {
        Assert.That(m with { List = e.List }, Is.EqualTo(e));
        Assert.That(m.List, Is.EqualTo(e.List));
    }

    static void In(Inbound op, ushort kms, ushort gms) {
        Assert.That((ushort) op, Is.EqualTo(kms), op.ToString());
        Assert.That(ProtocolProfile.Kms2525.TryInbound(kms, out var k) ? k : default, Is.EqualTo(op), op.ToString());
        Assert.That(ProtocolProfile.Gms2.TryInbound(gms, out var g) ? g : default, Is.EqualTo(op), op.ToString());
    }

    static void Out(Outbound op, ushort kms, ushort gms) {
        Assert.That(ProtocolProfile.Kms2525.Number(op), Is.EqualTo(kms), op.ToString());
        Assert.That(ProtocolProfile.Gms2.Number(op), Is.EqualTo(gms), op.ToString());
    }

    [Test] public void TheOpsAreTheClientsOnBothProfiles() {
        In(Inbound.FieldMaid, 0x9D, 0x9F);
        In(Inbound.UserMaid, 0x9E, 0xA0);
        In(Inbound.MaidCraftItem, 0xA9, 0xAB);
        Out(Outbound.Maid, 0x62, 0x63);
        Out(Outbound.MaidCraftItem, 0x68, 0x69);
    }

    [Test] public void FieldMaidAddReadsTheSetModeThenTheWholeMaid() {
        var p = FieldMaidPacket.Read(R(w => { w.WriteByte(0); WriteMaid(w, 2, 0x5566778899L, [7, 8]); }));
        Assert.That(p, Is.InstanceOf<FieldMaidPacket.Add>());
        AssertMaid(((FieldMaidPacket.Add) p).Maid, Expected(2, 0x5566778899L, [7, 8]));
    }

    [Test] public void FieldMaidRemoveIsTheUid() {
        Assert.That(FieldMaidPacket.Read(R(w => { w.WriteByte(1); w.WriteLong(0x5566778899L); })), Is.EqualTo(new FieldMaidPacket.Remove(0x5566778899L)));
        Assert.That(FieldMaidPacket.Read(R(w => w.WriteByte(4))), Is.EqualTo(new FieldMaidPacket.Other(4)));
    }

    [Test] public void UserMaidListReadsEachMaidWithItsModeByte() {
        var p = (UserMaidPacket.List) UserMaidPacket.Read(R(w => {
            w.WriteByte(0); w.WriteInt(2);
            WriteMaid(w, 0, 101, []);
            WriteMaid(w, 1, 102, [9]);
        }));
        Assert.That(p.Maids.Count, Is.EqualTo(2));
        AssertMaid(p.Maids[0], Expected(0, 101, []));
        AssertMaid(p.Maids[1], Expected(1, 102, [9]));
    }

    [Test] public void UserMaidModesAddRemoveUpdateProperty() {
        AssertMaid(((UserMaidPacket.Add) UserMaidPacket.Read(R(w => { w.WriteByte(1); WriteMaid(w, 0, 7, []); }))).Maid, Expected(0, 7, []));
        Assert.That(UserMaidPacket.Read(R(w => { w.WriteByte(2); w.WriteLong(7); })), Is.EqualTo(new UserMaidPacket.Remove(7)));
        AssertMaid(((UserMaidPacket.Update) UserMaidPacket.Read(R(w => { w.WriteByte(3); WriteMaid(w, 0, 7, [1]); }))).Maid, Expected(0, 7, [1]));
        Assert.That(UserMaidPacket.Read(R(w => { w.WriteByte(4); w.WriteInt(0x1234); })), Is.EqualTo(new UserMaidPacket.Property(0x1234)));
        Assert.That(UserMaidPacket.Read(R(w => w.WriteByte(5))), Is.EqualTo(new UserMaidPacket.Other(5)));
    }

    [Test] public void MaidRecordWritesWhatItReads() {
        var e = Expected(3, 0x77, [4, 5, 6]);
        Assert.That(B(e.Write), Is.EqualTo(B(w => WriteMaid(w, 3, 0x77, [4, 5, 6]))));
    }

    [Test] public void MoodGradeAndExpiryFollowCMaid() {
        var m = Expected(0, 1, []);
        Assert.That(new[] { 0, 30, 31, 70, 71, 100 }.Select(v => (m with { Mood = v }).MoodGrade), Is.EqualTo(new[] { 0, 0, 1, 1, 2, 2 }));
        Assert.That((m.IsExpired(1_800_000_000), m.IsExpired(1_800_000_001)), Is.EqualTo((false, true)));
    }

    [Test] public void ProfileSaveIsModeFourUidNpcThenTheThirteenStrings() {
        var p = new MaidProfileRequest(0x1122334455L, 0x2468, Profile);
        Assert.That(p.Op, Is.EqualTo(Outbound.Maid));
        Assert.That(Bytes(p), Is.EqualTo(B(w => {
            w.WriteByte(4); w.WriteLong(0x1122334455L); w.WriteInt(0x2468);
            foreach (var s in new[] { "Chef", "Mira", "3/4", "Pisces", "160", "50", "Cook", "Soup", "Tea", "Rain", "Books", "Owner", "Home" })
                w.WriteUnicodeString(s);
        })));
    }

    [Test] public void DebugRequestsAreTheModeAndUidOrTheExpiryOrder() {
        Assert.That(Bytes(new MaidDebugRequest(MaidDebugRequest.MoodDown, 9)), Is.EqualTo(B(w => { w.WriteByte(9); w.WriteLong(9); })));
        Assert.That(Bytes(new MaidExpiryDebugRequest(9, 3600, 1)), Is.EqualTo(B(w => { w.WriteByte(10); w.WriteLong(9); w.WriteByte(1); w.WriteLong(3600); })));
        Assert.That(new MaidExpiryDebugRequest(9, 60, 0).Op, Is.EqualTo(Outbound.Maid));
    }

    static void WriteCraft(ByteWriter w, long id) {
        w.WriteLong(id + 1); w.WriteLong(id); w.WriteInt(1000301); w.WriteLong(1_800_000_000); w.WriteInt(600); w.WriteInt(700);
    }

    [Test] public void CraftListAndSetReadTheManufacture() {
        var list = (MaidCraftItemPacket.List) MaidCraftItemPacket.Read(R(w => { w.WriteByte(0); w.WriteInt(2); WriteCraft(w, 5); WriteCraft(w, 6); }));
        Assert.That(list.Crafts, Is.EqualTo(new[] { new ManufactureRecord(6, 5, 1000301, 1_800_000_000, 600, 700), new ManufactureRecord(7, 6, 1000301, 1_800_000_000, 600, 700) }));
        Assert.That(list.Crafts[0].ReadyTime, Is.EqualTo(1_800_000_600));
        Assert.That(MaidCraftItemPacket.Read(R(w => { w.WriteByte(2); WriteCraft(w, 5); })),
            Is.EqualTo(new MaidCraftItemPacket.Set(2, new ManufactureRecord(6, 5, 1000301, 1_800_000_000, 600, 700))));
        Assert.That(MaidCraftItemPacket.Read(R(w => { w.WriteByte(3); w.WriteLong(5); })), Is.EqualTo(new MaidCraftItemPacket.Remove(5)));
    }

    [Test] public void CraftResultsAndTheRewardPage() {
        foreach (byte mode in new byte[] { 4, 6, 7, 8, 9, 10 })
            Assert.That(MaidCraftItemPacket.Read(R(w => { w.WriteByte(mode); w.WriteInt(13); })), Is.EqualTo(new MaidCraftItemPacket.Result(mode, 13)));
        Assert.That(MaidCraftItemPacket.Read(R(w => w.WriteByte(5))), Is.EqualTo(new MaidCraftItemPacket.Other(5)));
        var p = MaidCraftItemPacket.Read(R(w => { w.WriteByte(11); w.WriteInt(20000001); w.WriteInt(3); w.WriteByte(4); w.WriteInt(50); w.WriteInt(0); w.WriteByte(1); w.WriteByte(0); }));
        Assert.That(p, Is.EqualTo(new MaidCraftItemPacket.Reward(20000001, 3, 4, 50, 0, 1, 0)));
    }

    [Test] public void CraftRequestsAreTheModeRecipeUidOrTheModeAndKey() {
        var c = new MaidCraftRequest(MaidCraftRequest.Craft, 1000301, 0x99);
        Assert.That(c.Op, Is.EqualTo(Outbound.MaidCraftItem));
        Assert.That(Bytes(c), Is.EqualTo(B(w => { w.WriteByte(4); w.WriteInt(1000301); w.WriteLong(0x99); })));
        Assert.That(Bytes(new MaidCraftIdRequest(10, 0x99)), Is.EqualTo(B(w => { w.WriteByte(10); w.WriteLong(0x99); })));
    }
}
