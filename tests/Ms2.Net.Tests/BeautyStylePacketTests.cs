using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The style dialog's own reader of inbound 0x31 (UIBeautyShopStyleDialog::FUN_140f05a80, uibeautyshopstyledialog.cpp:1205).</summary>
public class BeautyStylePacketTests
{
    static BeautyStylePacket Read(ByteWriter w) => BeautyStylePacket.Read(new ByteReader(w.Buffer[..w.Length]));
    static void Payment(ByteWriter w, byte type, int amount) { w.WriteByte(type); w.WriteInt(0); w.WriteInt(amount); w.WriteShort(0); }

    [Test] public void Mode2ReadsTheShopModeAndTheShop() {
        var w = new ByteWriter(); w.WriteByte(2); w.WriteByte(4);
        w.WriteInt(11); w.WriteInt(3); w.WriteInt(5); w.WriteByte(1); w.WriteInt(6); w.WriteInt(7); w.WriteBool(false);
        Payment(w, 1, 900); Payment(w, 1, 90);
        var p = Read(w);
        Assert.That((p.Mode, p.ShopMode, p.Shop.ShopId, p.Shop.Category, p.Shop.Payment.Amount, p.Shop.RecolorPayment.Amount), Is.EqualTo((2, 4, 11, 3, 900L, 90L)));
    }

    [Test] public void CountAndExtendModesReadTheirFields() {
        var w = new ByteWriter(); w.WriteByte(0xe); w.WriteShort(5);
        Assert.That(Read(w).ExpectedStyles, Is.EqualTo(5));
        w = new ByteWriter(); w.WriteByte(0x14); w.WriteByte(2); w.WriteShort(9);
        var e = Read(w);
        Assert.That((e.ExtendType, e.ExtendedSlots), Is.EqualTo((2, 9)));
        w = new ByteWriter(); w.WriteByte(0xd);
        Assert.That(Read(w).Mode, Is.EqualTo(0xd));
        w = new ByteWriter(); w.WriteByte(0x15);
        Assert.That(Read(w).Mode, Is.EqualTo(0x15));
    }

    /// <summary>
    /// Mode 0xf as the server writes it: per style the id, uid, slot and creation time, then only the hair proxy
    /// (CItem::ReadProxyFromPacket, item.cpp:806 -> CHairExtraData::vfunc_6, itemextradata.cpp:659): the colour, then
    /// 2 x (length, two positions). Both profiles read it so; a whole item body read here runs past the end.
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public void Mode0xfReadsEachSavedStyleWithItsHairProxy(bool gms2) {
        var w = new ByteWriter(); w.WriteByte(0xf); w.WriteShort(2);
        for (int i = 0; i < 2; i++) {
            w.WriteInt(10200000 + i); w.WriteLong(100 + i); w.WriteInt(i); w.WriteLong(5000 + i);
            var c = new Rgba((byte) (10 + i), 20, 30, 0xff);
            w.WriteEquipColor(new EquipColor(c, c, c, 3 + i, 100000000 + i));
            for (int f = 0; f < 14; f++) w.WriteFloat(i * 100 + f);
        }
        var r = new ByteReader(w.Buffer[..w.Length]);
        var p = BeautyStylePacket.Read(r, gms2 ? ProtocolProfile.Gms2 : ProtocolProfile.Kms2525);
        Assert.That(r.Available, Is.EqualTo(0), "each style ends after its 76-byte hair proxy");
        Assert.That(p.Styles.Length, Is.EqualTo(2));
        for (int i = 0; i < 2; i++) {
            var s = p.Styles[i];
            Assert.That((s.StyleSlot, s.Item.Id, s.Item.Uid, s.Item.CreationTime, s.Item.Slot),
                Is.EqualTo((i, 10200000 + i, 100L + i, 5000L + i, EquipSlot.HR)));
            Assert.That((s.Item.Color.Primary.B, s.Item.Color.Index, s.Item.Color.PaletteId), Is.EqualTo((10 + i, 3 + i, 100000000 + i)));
            Assert.That(s.Item.Appearance, Is.EqualTo(Enumerable.Range(0, 14).Select(f => (float) (i * 100 + f)).ToArray()));
        }
    }

    [Test] public void SaveRemoveAndResultModesReadTheirFields() {
        var w = new ByteWriter(); w.WriteByte(0x10); w.WriteLong(7); w.WriteLong(8); w.WriteByte(3); w.WriteLong(99);
        var s = Read(w);
        Assert.That((s.Uid, s.NewUid, s.Slot, s.Time), Is.EqualTo((7L, 8L, 3, 99L)));
        w = new ByteWriter(); w.WriteByte(0x12); w.WriteLong(7);
        Assert.That(Read(w).Uid, Is.EqualTo(7L));
        w = new ByteWriter(); w.WriteByte(8); w.WriteInt(0x18);
        Assert.That(Read(w).Result, Is.EqualTo(0x18));
    }
}
