using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Ui;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Cash modes 0xC9 / 0xCA (CCashMarketMan::OnCash, cashinventorybag.cpp:325-327; FUN_140b06bd0 :528,
/// OnBuyLimitHistoryUpdate :547, GetBuyLimitCount :569, CMarketBuyLimitHistory::Read / Merge) into the cash market state.
/// The KMS2 (0xAD) and GMS2 (0xAF) Cash opcodes carry the same body.
/// </summary>
public class CashBuyLimitHistoryTests
{
    static byte[] History(long account, long character, byte type, int product, int count, params long[] uids)
    {
        var b = new List<byte>();
        b.AddRange(BitConverter.GetBytes(account));
        b.AddRange(BitConverter.GetBytes(character));
        b.Add(type);
        b.AddRange(BitConverter.GetBytes(product));
        b.AddRange(BitConverter.GetBytes(count));
        b.AddRange(BitConverter.GetBytes(uids.Length));
        foreach (long u in uids) b.AddRange(BitConverter.GetBytes(u));
        return b.ToArray();
    }

    static byte[] Row(long account, long character, byte type, int product, int count, long uid)
    {
        var b = new List<byte> { 0xCA };
        b.AddRange(BitConverter.GetBytes(account));
        b.AddRange(BitConverter.GetBytes(character));
        b.Add(type);
        b.AddRange(BitConverter.GetBytes(product));
        b.AddRange(BitConverter.GetBytes(count));
        b.AddRange(BitConverter.GetBytes(uid));
        return b.ToArray();
    }

    static byte[] FullHistory()
    {
        var b = new List<byte> { 0xC9 };
        b.AddRange(BitConverter.GetBytes(3));
        b.Add(1); b.AddRange(History(10, 20, 1, 500, 2, 1001, 1002));
        b.Add(0);   // an empty slot: no history follows
        b.Add(1); b.AddRange(History(10, 20, 2, 600, 1, 1003));
        return b.ToArray();
    }

    [TestCase("kms2")]
    [TestCase("gms2")]
    public void HistoryAndRowsReadToTheEndAndUpdateTheBoughtCounts(string profileName)
    {
        var profile = profileName == "gms2" ? ProtocolProfile.Gms2 : ProtocolProfile.Kms2525;
        Assert.That(profile.Number(Inbound.Cash), Is.EqualTo(profileName == "gms2" ? 0xAF : 0xAD));

        var state = new CashMarketState();
        int changed = 0;
        state.BuyLimitsChanged += () => changed++;

        var r = new ByteReader(FullHistory());
        var h = CashPacket.Read(r);
        Assert.That(r.Available, Is.Zero);
        Assert.That(h.Kind, Is.EqualTo(CashPacketKind.BuyLimitHistory));
        Assert.That(h.LimitHistory, Has.Count.EqualTo(2));
        Assert.That(h.LimitHistory[0], Is.EqualTo(h.LimitHistory[0] with { AccountId = 10, CharacterId = 20, Type = 1, ProductId = 500, Count = 2 }));
        Assert.That(h.LimitHistory[0].ItemUids, Is.EqualTo(new long[] { 1001, 1002 }));

        state.Apply(h);
        Assert.That((state.BuyLimitCount(500), state.BuyLimitCount(600), state.BuyLimitCount(700)), Is.EqualTo((2, 1, 0)));
        Assert.That(state.BuyLimitReached(500, true, 2), Is.True);
        Assert.That(state.BuyLimitReached(500, false, 2), Is.False, "a product without a limit is never sold out by history");
        Assert.That(state.BuyLimitReached(600, true, 2), Is.False);

        // 0xCA merges into a matching history; a mismatched account, or a type-2 row of another character, adds nothing.
        state.Apply(CashPacket.Read(new ByteReader(Row(10, 99, 1, 500, 1, 1004))));
        Assert.That(state.BuyLimitCount(500), Is.EqualTo(3), "type 1 ignores the character");
        state.Apply(CashPacket.Read(new ByteReader(Row(11, 20, 1, 500, 1, 1005))));
        state.Apply(CashPacket.Read(new ByteReader(Row(10, 21, 2, 600, 1, 1006))));
        state.Apply(CashPacket.Read(new ByteReader(Row(10, 20, 1, 600, 1, 1007))));
        Assert.That((state.BuyLimitCount(500), state.BuyLimitCount(600)), Is.EqualTo((3, 1)));
        Assert.That(state.BuyLimitItemUids(500), Is.EqualTo(new long[] { 1001, 1002, 1004 }));

        // A row of a product without a history starts its own.
        var row = new ByteReader(Row(10, 20, 2, 700, 4, 1008));
        var m = CashPacket.Read(row);
        Assert.That(row.Available, Is.Zero);
        Assert.That(m.Kind, Is.EqualTo(CashPacketKind.BuyLimitUpdate));
        state.Apply(m);
        Assert.That(state.BuyLimitCount(700), Is.EqualTo(4));

        // A new history replaces the map.
        var b = new List<byte> { 0xC9 };
        b.AddRange(BitConverter.GetBytes(1));
        b.Add(1); b.AddRange(History(10, 20, 1, 700, 1));
        state.Apply(CashPacket.Read(new ByteReader(b.ToArray())));
        Assert.That((state.BuyLimitCount(500), state.BuyLimitCount(700)), Is.EqualTo((0, 1)));
        Assert.That(changed, Is.EqualTo(7));

        state.Reset();
        Assert.That(state.BuyLimitCount(700), Is.Zero);
    }

    [Test]
    public void BuyLimitModesAreReadToTheEndAndNotUnknown()
    {
        foreach (var bytes in new[] { FullHistory(), Row(10, 20, 1, 500, 1, 1004) })
        {
            var r = new ByteReader(bytes);
            var m = CashPacket.Read(r);
            Assert.That(m.Kind, Is.Not.EqualTo(CashPacketKind.Unknown), "mode " + bytes[0].ToString("x"));
            Assert.That(r.Available, Is.Zero, "mode " + bytes[0].ToString("x"));
        }
    }

    [Test]
    public void HistoryWithAnImpossibleCountIsALayoutError()
    {
        var b = new List<byte> { 0xC9 };
        b.AddRange(BitConverter.GetBytes(1));
        b.Add(1);
        b.AddRange(History(10, 20, 1, 500, 2)[..^4]);
        b.AddRange(BitConverter.GetBytes(int.MaxValue));
        Assert.Throws<PacketLayoutException>(() => CashPacket.Read(new ByteReader(b.ToArray())));
    }
}
