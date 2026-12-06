using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The closet's Wardrobe packets (UIClosetDialog::OnPacket / SendSave / SendApply / SendClear / SendRename, uiclosetdialog.cpp)
/// and the skin item put on / off (CSceneStateGame::OnItemSkinPutOn @0x141716d10, OnItemSkinPutOff @0x141717000).</summary>
public class WardrobePacketTests {
    static ByteReader Reader(ByteWriter w) => new(w.Buffer.AsSpan(0, w.Length).ToArray());

    [Test] public void TheNumbersFollowTheProfiles() {
        Assert.That(ProtocolProfile.Kms2525.Number(Inbound.Wardrobe), Is.EqualTo(0x123));
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.Wardrobe), Is.EqualTo(0x125));
        Assert.That(ProtocolProfile.Kms2525.Number(Outbound.Wardrobe), Is.EqualTo(0xB4));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.Wardrobe), Is.EqualTo(0xB6));
        Assert.That(ProtocolProfile.Kms2525.Number(Inbound.ItemSkinPutOn), Is.EqualTo(0x27));
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.ItemSkinPutOff), Is.EqualTo(0x28));
    }

    [Test] public void ATabReadsItsSlots() {
        var w = new ByteWriter();
        w.WriteByte(5); w.WriteInt(2); w.WriteInt(1); w.WriteInt(0xdbba3); w.WriteUnicodeString("look");
        w.WriteInt(2);
        w.WriteLong(1001); w.WriteInt(11300001); w.WriteInt(8); w.WriteInt(4);
        w.WriteLong(1002); w.WriteInt(11400002); w.WriteInt(9); w.WriteInt(3);
        var r = Reader(w);
        var m = WardrobeMessage.Read(r);
        r.ExpectEnd("wardrobe");
        Assert.That(m.Type, Is.EqualTo(5));
        Assert.That((m.Tab.Index, m.Tab.Layer, m.Tab.KeyId, m.Tab.Name), Is.EqualTo((2, 1, 0xdbba3, "look")));
        Assert.That(m.Tab.Slots, Is.EqualTo(new[] { new WardrobeSlot(1001, 11300001, 8, 4), new WardrobeSlot(1002, 11400002, 9, 3) }));
    }

    [Test] public void AnotherTypeCarriesNoTab() {
        var w = new ByteWriter(); w.WriteByte(3); w.WriteInt(77);
        Assert.That(WardrobeMessage.Read(Reader(w)).Tab, Is.Null);
    }

    [Test] public void ASlotCountPastTheLimitIsALayoutError() {
        var w = new ByteWriter(); w.WriteByte(5); w.WriteInt(0); w.WriteInt(0); w.WriteInt(0); w.WriteUnicodeString("x"); w.WriteInt(1000);
        Assert.Throws<PacketLayoutException>(() => WardrobeMessage.Read(Reader(w)));
    }

    [Test] public void TheSendsCarryTheirCommandFields() {
        static byte[] Of(WardrobeRequest p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }
        Assert.That(Of(WardrobeRequest.SaveTab(1, 2)), Is.EqualTo(new byte[] { 0, 1, 0, 0, 0, 2, 0, 0, 0 }));
        Assert.That(Of(WardrobeRequest.ApplyTab(3, 0)), Is.EqualTo(new byte[] { 1, 3, 0, 0, 0, 0, 0, 0, 0 }));
        Assert.That(Of(WardrobeRequest.ClearTab(4)), Is.EqualTo(new byte[] { 2, 4, 0, 0, 0 }));
        Assert.That(Of(WardrobeRequest.SetKeyId(0, 0xdbba1)), Is.EqualTo(new byte[] { 4, 0, 0, 0, 0, 0xa1, 0xbb, 0x0d, 0 }));
        var w = new ByteWriter(); WardrobeRequest.RenameTab(2, "ab").Write(w);
        var r = Reader(w);
        Assert.That((r.ReadByte(), r.ReadInt(), r.ReadUnicodeString()), Is.EqualTo(((byte) 6, 2, "ab")));
        r.ExpectEnd("rename");
        Assert.That(WardrobeRequest.ClearTab(0).Op, Is.EqualTo(Outbound.Wardrobe));
    }

    [Test] public void SkinPutOnReadsTheHeaderThenTheItemBody() {
        var w = new ByteWriter();
        w.WriteInt(55); w.WriteInt(11300001); w.WriteLong(9001); w.WriteInt(5); w.WriteInt((int) EquipSlot.CL);
        for (int i = 0; i < 400; i++) w.WriteByte(0);
        var o = ItemSkinPutOn.Read(Reader(w), ProtocolProfile.Kms2525);
        Assert.That((o.ObjectId, o.Item.Id, o.Item.Uid, o.Item.Rarity, o.Item.Slot), Is.EqualTo((55, 11300001, 9001L, 5, EquipSlot.CL)));
    }

    [Test] public void SkinPutOffReadsTheObjectAndUid() {
        var w = new ByteWriter(); w.WriteInt(55); w.WriteLong(9001);
        Assert.That(ItemSkinPutOff.Read(Reader(w)), Is.EqualTo(new ItemSkinPutOff(55, 9001)));
        w.WriteByte(1);
        Assert.Throws<PacketLayoutException>(() => ItemSkinPutOff.Read(Reader(w)));
    }
}
