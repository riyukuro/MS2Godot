using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// The MesoMarket packet (0x99, CMesoMarketMan::OnMesoMarket and CMesoMarketProduct::Read) and its sends (0x81). The fixtures
/// are written field by field in the client reader's order, which is also the server writer's order for each mode (the
/// listing's five longs and the own flag, the error as an i32).
/// </summary>
public class MesoMarketPacketTests {
    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    static MesoMarketMessage ReadAll(Action<ByteWriter> f) {
        var w = new ByteWriter(); f(w);
        var r = new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray());
        var m = MesoMarketMessage.Read(r);
        r.ExpectEnd("meso market");
        return m;
    }

    static void WriteProduct(ByteWriter w, long id, long meso, long price, long created, long expires, bool own) {
        w.WriteLong(id); w.WriteLong(meso); w.WriteLong(price); w.WriteLong(created); w.WriteLong(expires); w.WriteBool(own);
    }

    static void AssertProduct(MesoMarketProduct p, long id, long meso, long price, long created, long expires, bool own) {
        Assert.That((p.Id, p.Meso, p.Price, p.CreateTime, p.ExpireTime, p.Own), Is.EqualTo((id, meso, price, created, expires, own)));
    }

    [Test]
    public void TheOpcodesAreTheClients() {
        Assert.That((ushort)Inbound.MesoMarket, Is.EqualTo(0x99));
        Assert.That((ushort)Outbound.MesoMarket, Is.EqualTo(0x81));
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.MesoMarket), Is.EqualTo(0x9B));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.MesoMarket), Is.EqualTo(0x82));
    }

    [Test]
    public void TheRequestsWriteTheirModeAndFields() {
        foreach (var p in new IOutPacket[] { new MesoMarketLoadRequest(), new MesoMarketRegisterRequest(1, 2), new MesoMarketCancelRequest(1),
                                             new MesoMarketSearchRequest(1, 2), new MesoMarketBuyRequest(1) })
            Assert.That(p.Op, Is.EqualTo(Outbound.MesoMarket));
        Assert.That(Bytes(new MesoMarketLoadRequest()), Is.EqualTo(new byte[] { 3 }));
        Assert.That(Bytes(new MesoMarketRegisterRequest(0x0102, 0x0304)),
            Is.EqualTo(new byte[] { 5, 2, 1, 0, 0, 0, 0, 0, 0, 4, 3, 0, 0, 0, 0, 0, 0 }));
        Assert.That(Bytes(new MesoMarketCancelRequest(7)), Is.EqualTo(new byte[] { 6, 7, 0, 0, 0, 0, 0, 0, 0 }));
        Assert.That(Bytes(new MesoMarketSearchRequest(0x10, 0x20)),
            Is.EqualTo(new byte[] { 7, 0x10, 0, 0, 0, 0, 0, 0, 0, 0x20, 0, 0, 0, 0, 0, 0, 0 }));
        Assert.That(Bytes(new MesoMarketBuyRequest(9)), Is.EqualTo(new byte[] { 8, 9, 0, 0, 0, 0, 0, 0, 0 }));
    }

    [Test]
    public void Mode0IsAResultCode() {
        var m = ReadAll(w => { w.WriteByte(0); w.WriteInt(0x10); });
        Assert.That(m, Is.EqualTo(new MesoMarketMessage.Result(0x10) { Mode = 0 }));
    }

    [Test]
    public void Mode1IsTheLimitsInTheirOrder() {
        var m = ReadAll(w => {
            w.WriteByte(1); w.WriteFloat(0.1f); w.WriteFloat(0.2f); w.WriteLong(500);
            foreach (var v in new[] { 5, 10, 30, 2, 50, 100, 1000 }) w.WriteInt(v);
        });
        var l = ((MesoMarketMessage.Limits)m).Values;
        Assert.That(m.Mode, Is.EqualTo(1));
        Assert.That(l, Is.EqualTo(new MesoMarketLimits(0.1f, 0.2f, 500, 5, 10, 30, 2, 50, 100, 1000)));
        Assert.That(l.TaxPercent, Is.EqualTo(0.1f * 100.0f));
        Assert.That(l.RangePercent, Is.EqualTo(0.2f * 100.0f));
    }

    [Test]
    public void Mode2IsTheRegisteredThenTheBoughtCount() {
        var m = ReadAll(w => { w.WriteByte(2); w.WriteInt(3); w.WriteInt(4); });
        Assert.That(m, Is.EqualTo(new MesoMarketMessage.Counts(3, 4) { Mode = 2 }));
    }

    [Test]
    public void Mode4IsTheOwnMapWithAKeyBeforeEachProduct() {
        var m = (MesoMarketMessage.OwnList)ReadAll(w => {
            w.WriteByte(4); w.WriteInt(2);
            w.WriteLong(11); WriteProduct(w, 11, 1000, 50, 100, 200, true);
            w.WriteLong(12); WriteProduct(w, 12, 2000, 60, 101, 201, true);
        });
        Assert.That(m.Mode, Is.EqualTo(4));
        Assert.That(m.Products.Select(p => p.Key), Is.EqualTo(new long[] { 11, 12 }));
        AssertProduct(m.Products[0].Product, 11, 1000, 50, 100, 200, true);
        AssertProduct(m.Products[1].Product, 12, 2000, 60, 101, 201, true);
    }

    [Test]
    public void Mode4WithNoProductsIsEmpty() {
        var m = (MesoMarketMessage.OwnList)ReadAll(w => { w.WriteByte(4); w.WriteInt(0); });
        Assert.That(m.Products, Is.Empty);
    }

    [Test]
    public void Mode5IsTheProductThenTheRegisteredCount() {
        var m = (MesoMarketMessage.Registered)ReadAll(w => { w.WriteByte(5); WriteProduct(w, 21, 3000, 70, 5, 6, true); w.WriteInt(2); });
        Assert.That(m.Mode, Is.EqualTo(5));
        AssertProduct(m.Product, 21, 3000, 70, 5, 6, true);
        Assert.That(m.RegisteredToday, Is.EqualTo(2));
    }

    [Test]
    public void Mode6IsTheCodeThenTheId() {
        var m = ReadAll(w => { w.WriteByte(6); w.WriteInt(9); w.WriteLong(31); });
        Assert.That(m, Is.EqualTo(new MesoMarketMessage.OwnRemoved(9, 31) { Mode = 6 }));
    }

    [Test]
    public void Mode7IsTheMarketArrayInTheServersOrder() {
        var m = (MesoMarketMessage.MarketList)ReadAll(w => {
            w.WriteByte(7); w.WriteInt(3);
            WriteProduct(w, 43, 1000, 10, 1, 2, false);
            WriteProduct(w, 41, 1000, 11, 1, 2, true);
            WriteProduct(w, 42, 2000, 12, 1, 2, false);
        });
        Assert.That(m.Mode, Is.EqualTo(7));
        Assert.That(m.Products.Select(p => p.Id), Is.EqualTo(new long[] { 43, 41, 42 }));
        AssertProduct(m.Products[1], 41, 1000, 11, 1, 2, true);
    }

    [Test]
    public void Mode8IsTheCodeTheIdThenTheBoughtCount() {
        var m = ReadAll(w => { w.WriteByte(8); w.WriteInt(0x11); w.WriteLong(51); w.WriteInt(7); });
        Assert.That(m, Is.EqualTo(new MesoMarketMessage.BuyResult(0x11, 51, 7) { Mode = 8 }));
    }

    [TestCase((byte)3)]
    [TestCase((byte)9)]
    [TestCase((byte)0xff)]
    public void OtherModesReadNoTail(byte mode) {
        var r = new ByteReader(new byte[] { mode, 1, 2, 3 });
        var m = MesoMarketMessage.Read(r);
        Assert.That(m, Is.InstanceOf<MesoMarketMessage.Other>());
        Assert.That(m.Mode, Is.EqualTo(mode));
        Assert.That(r.Available, Is.EqualTo(3));
    }

    [Test]
    public void TheProductsUnitPriceIsThePriceOverTheBaseUnits() {
        var p = new MesoMarketProduct { Meso = 30_000_000, Price = 900 };
        Assert.That(p.UnitPrice(10_000_000), Is.EqualTo(300));
        Assert.That(p.RowUnitPrice(10_000_000), Is.EqualTo(300));
        var small = new MesoMarketProduct { Meso = 10_000_000, Price = 900 };
        Assert.That(small.RowUnitPrice(10_000_000), Is.EqualTo(900));          // not above the base: the price as it is
        Assert.That(new MesoMarketProduct { Meso = 25_000_000, Price = 900 }.RowUnitPrice(10_000_000), Is.EqualTo(450));   // integer units
        Assert.That(p.UnitPrice(0), Is.EqualTo(0));
        Assert.That(p.RowUnitPrice(0), Is.EqualTo(900));
    }

    [Test]
    public void AProductIsExpiredFromItsEndTime() {
        var p = new MesoMarketProduct { ExpireTime = 100 };
        Assert.That(p.IsExpired(99), Is.False);
        Assert.That(p.IsExpired(100), Is.True);
    }

    [TestCase("gms2")]
    [TestCase("kms2")]
    public void EveryRecordedMesoMarketPacketDecodes(string set) {
        var profile = set == "gms2" ? ProtocolProfile.Gms2 : ProtocolProfile.Kms2525;
        var all = Gms2Sniffs.Inbound(set, profile.Number(Inbound.MesoMarket));
        if (all.Count == 0) Assert.Ignore($"no MesoMarket packets in the {set} recordings");
        foreach (var (file, data) in all) {
            var r = new ByteReader(data);
            var m = MesoMarketMessage.Read(r, profile);
            Assert.That(m, Is.Not.InstanceOf<MesoMarketMessage.Other>(), file);
            Assert.That(r.Available, Is.EqualTo(0), file);
        }
    }
}
