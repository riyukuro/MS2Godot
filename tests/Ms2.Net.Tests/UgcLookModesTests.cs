using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>Ugc modes 0x0d-0x10: OnItemLookChanged / OnBlueprintLookChanged (ugcmanager_4.cpp:3638-3694) with the proxy reads of
/// ugcdef.cpp (CUgcItemProxy::Read, CUgcBlueprintImageProxy::Read @0x140892a50) and CUgcItemLook::Read.</summary>
public class UgcLookModesTests {
    static ByteReader Reader(ByteWriter w) => new(w.Buffer.AsSpan(0, w.Length).ToArray());

    static UgcLook Look() => new() { Uid = 900, FileName = "f", ItemName = "Cap", Author = "A", Url = "u", State = 2 };

    [Test]
    public void TheItemLookModesReadTheItemProxyAndTheLook() {
        foreach (byte mode in new byte[] { 0x0d, 0x0e, 0x0f }) {
            var w = new ByteWriter();
            w.WriteByte(mode); w.WriteInt(55);
            w.WriteLong(1234); w.WriteInt(11100001); w.WriteInt(3); w.WriteUnicodeString("Cap"); w.WriteByte(4); w.WriteLong(77); w.WriteBool(true);
            ItemReader.WriteUgcLook(w, Look());
            var r = Reader(w);
            var m = UgcMessage.Read(r) as UgcItemLookChanged;
            Assert.That(m, Is.Not.Null, $"mode 0x{mode:x2}");
            Assert.That((m.Mode, m.ObjectId, m.ItemUid, m.ItemId, m.Count, m.Name, m.Rarity, m.ProxyUid, m.ProxyFlag),
                Is.EqualTo((mode, 55, 1234L, 11100001, 3, "Cap", (byte)4, 77L, true)));
            Assert.That((m.Look.Uid, m.Look.ItemName, m.Look.State), Is.EqualTo((900L, "Cap", (byte)2)));
            Assert.That(r.Available, Is.EqualTo(0));
        }
    }

    [Test]
    public void TheBlueprintLookModeReadsTheBlueprintProxyAndTheLook() {
        var w = new ByteWriter();
        w.WriteByte(0x10); w.WriteInt(55);
        w.WriteLong(4321); w.WriteLong(1234); w.WriteInt(11100001); w.WriteUnicodeString("Plan");
        ItemReader.WriteUgcLook(w, Look());
        var r = Reader(w);
        var m = UgcMessage.Read(r) as UgcBlueprintLookChanged;
        Assert.That(m, Is.Not.Null);
        Assert.That((m.ObjectId, m.BlueprintUid, m.ItemUid, m.ItemId, m.Name), Is.EqualTo((55, 4321L, 1234L, 11100001, "Plan")));
        Assert.That(m.Look.Uid, Is.EqualTo(900L));
        Assert.That(r.Available, Is.EqualTo(0));
    }

    [Test]
    public void TheBagTakesTheLookOfItsOwnItemOnly() {
        var inv = new ItemBook();
        inv.Apply(new ItemMessage.Add(new EquipItem { Uid = 1234, Id = 11100001, Amount = 1 }));
        long changed = -1;
        inv.Changed += uid => changed = uid;
        Assert.That(inv.SetUgcLook(999, Look()), Is.Null);
        var it = inv.SetUgcLook(1234, Look());
        Assert.That(it, Is.Not.Null);
        Assert.That((it.HasUgc, it.Ugc.Uid, changed), Is.EqualTo((true, 900L, 1234L)));
    }
}
