using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The recorded GMS2 ItemEnchant (0x99) packets: the info (mode 5) options carry an f32 each, modes 10, 11 and 15 an item body in the GMS2 layout.</summary>
[DataFixture]
public class Gms2ItemEnchantTests {
    [Test]
    [GameData]
    public void EveryRecordedGms2EnchantPacketReadsToTheEnd() {
        var list = Gms2Sniffs.Inbound("gms2", ProtocolProfile.Gms2.Number(Inbound.ItemEnchant));
        Assert.That(list, Is.Not.Empty);
        int checkedModes = 0;
        Gms2Sniffs.WithGms2ItemData(() => { foreach (var (file, data) in list) {
            int mode = data[0];
            if (mode != 5 && mode != 10 && mode != 11) continue;
            var r = new ByteReader(data);
            Assert.DoesNotThrow(() => ItemEnchantMessage.Read(r, _ => new EquipItem { Id = 20000001 }, ProtocolProfile.Gms2), file);
            Assert.That(r.Available, Is.EqualTo(0), $"{file} mode {mode}");
            checkedModes++;
        } });
        Assert.That(checkedModes, Is.GreaterThan(0));
    }

    /// <summary>Mode 6 (UIItemEnchantDialog, the enchant charge of one item changed): i64 uid, i32 charge, the same on both profiles. All 26 recorded packets.</summary>
    [Test]
    public void EveryRecordedGms2ChargePacketReadsAsAUidAndACharge() {
        var list = Gms2Sniffs.Inbound("gms2", ProtocolProfile.Gms2.Number(Inbound.ItemEnchant));
        int n = 0;
        foreach (var (file, data) in list) {
            if (data[0] != 6) continue;
            var r = new ByteReader(data);
            var m = ItemEnchantMessage.Read(r, _ => null, ProtocolProfile.Gms2);
            Assert.That(m, Is.TypeOf<ItemEnchantMessage.ChargeChanged>(), file);
            Assert.That(((ItemEnchantMessage.ChargeChanged) m).Charge, Is.GreaterThanOrEqualTo(0), file);
            Assert.That(r.Available, Is.EqualTo(0), file);
            n++;
        }
        Assert.That(n, Is.EqualTo(26));
    }

    [Test]
    public void AGms2OptionCarriesATrailingFloat() {
        var w = new ByteWriter(); w.WriteInt(2);
        for (int i = 0; i < 2; i++) { w.WriteShort((short) (10 + i)); w.WriteInt(100 + i); w.WriteFloat(0.5f + i * 0.25f); }
        var r = new ByteReader(w.ToArray());
        var d = ItemEnchantMessage.ReadOptions(r, ProtocolProfile.Gms2, out var rates);
        Assert.That(d[11], Is.EqualTo(101)); Assert.That(r.Available, Is.EqualTo(0));
        Assert.That(rates[10], Is.EqualTo(0.5f)); Assert.That(rates[11], Is.EqualTo(0.75f));
        var w2 = new ByteWriter(); w2.WriteInt(1); w2.WriteShort(10); w2.WriteInt(5);
        var r2 = new ByteReader(w2.ToArray());
        ItemEnchantMessage.ReadOptions(r2, ProtocolProfile.Kms2525, out var kmsRates);
        Assert.That(r2.Available, Is.EqualTo(0));
        Assert.That(kmsRates, Is.Null);
    }

    [Test]
    public void Gms2InfoPreservesOptionRatesWhileKmsLeavesThemEmpty() {
        // Mode 5 (Info) on GMS2: BasicOption(Value=0, Rate=0.05f) for stat 20 (Defense)
        var w = new ByteWriter();
        w.WriteByte(5); w.WriteShort(1); w.WriteLong(42);
        w.WriteByte(1); w.WriteInt(0); w.WriteInt(101); w.WriteInt(137);
        w.WriteShort(0);
        w.WriteInt(1); w.WriteShort(20); w.WriteInt(0); w.WriteFloat(0.05f);
        for (int i = 0; i < 5; i++) w.WriteFloat(i == 0 ? 100f : 0f);
        w.WriteLong(0); w.WriteLong(0); w.WriteByte(1);
        w.WriteInt(0); w.WriteShort(0); w.WriteInt(0);
        var r = new ByteReader(w.ToArray());
        var info = (ItemEnchantMessage.Info)ItemEnchantMessage.Read(r, _ => null, ProtocolProfile.Gms2);
        Assert.That(r.Available, Is.EqualTo(0));
        Assert.That(info.Options[20], Is.EqualTo(0));
        Assert.That(info.OptionRates[20], Is.EqualTo(0.05f));

        // Same mode 5 on KMS: no trailing float, OptionRates empty
        var wk = new ByteWriter();
        wk.WriteByte(5); wk.WriteShort(1); wk.WriteLong(42);
        wk.WriteByte(0); wk.WriteShort(0);
        wk.WriteInt(1); wk.WriteShort(20); wk.WriteInt(50);
        for (int i = 0; i < 5; i++) wk.WriteFloat(i == 0 ? 100f : 0f);
        wk.WriteLong(0); wk.WriteLong(0); wk.WriteByte(1);
        wk.WriteInt(0); wk.WriteShort(0); wk.WriteInt(0);
        var rk = new ByteReader(wk.ToArray());
        var kmsInfo = (ItemEnchantMessage.Info)ItemEnchantMessage.Read(rk, _ => null, ProtocolProfile.Kms2525);
        Assert.That(rk.Available, Is.EqualTo(0));
        Assert.That(kmsInfo.Options[20], Is.EqualTo(50));
        Assert.That(kmsInfo.OptionRates, Is.Empty);
    }
}
