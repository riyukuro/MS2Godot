using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The meso market manager (CMesoMarketMan, mesomarketproductcli.cpp:181-585): what each MesoMarket packet does to
/// the lists, the price range, the register and buy checks in their order, the guarded sends and the result messages. Texts
/// are the keys with the format's fields, so no language's strings.</summary>
public class MesoMarketBookTests
{
    sealed class Rig
    {
        public readonly MesoMarketBook Book;
        public readonly List<IOutPacket> Sent = new();
        public readonly List<string> Shown = new();
        public long Mesos = 1_000_000_000;
        public readonly HashSet<int> Blocked = new();

        public Rig()
        {
            Book = new MesoMarketBook
            {
                Send = Sent.Add, CommonKey = k => k + " {0}|{1}|{2}", Common = id => $"#{id:x}", Mesos = () => Mesos,
                ActionBlocked = Blocked.Contains, BasePrice = () => 10_000_000, ServerTime = () => 1000,
            };
            Book.Box += t => Shown.Add($"box {t}");
            Book.Notice += (t, type, log) => Shown.Add($"notice {t} {type} {log}");
            Book.LackMeratAsk += () => Shown.Add("merat ask");
            Book.LackTokenAsk += () => Shown.Add("token ask");
            Book.BlockNotice += kind => Shown.Add($"block {kind:x}");
        }

        public void Apply(MesoMarketMessage m) => Book.OnMesoMarket(m);

        /// <summary>The limits: tax 10%, range 20%, base price 500 tokens, own limit 3, 2 a day, 4 a month, the price 100..1000.</summary>
        public void Limits(int ownLimit = 3, int daily = 2, int monthly = 4, long basePrice = 500, float range = 0.2f, int min = 100, int max = 1000) =>
            Apply(new MesoMarketMessage.Limits(new MesoMarketLimits(0.1f, range, basePrice, ownLimit, daily, monthly, 2, 50, min, max)));
    }

    static MesoMarketProduct P(long id, long meso = 20_000_000, long price = 900, bool own = false, long expires = 2000) =>
        new() { Id = id, Meso = meso, Price = price, CreateTime = 1, ExpireTime = expires, Own = own };

    static MesoMarketMessage.OwnList OwnList(params MesoMarketProduct[] ps) => new(ps.Select(p => (p.Id, p)).ToList());

    // ---- the packets --------------------------------------------------------------------------------------------------

    [Test]
    public void TheLimitsAndCountsAreKeptAsSent()
    {
        var g = new Rig();
        Assert.That(g.Book.LimitsLoaded, Is.False);
        Assert.That(g.Book.Limits, Is.EqualTo(new MesoMarketLimits(0, 0, 0, 0, 0, 0, 0, 0, 0, 0)));
        g.Limits();
        g.Apply(new MesoMarketMessage.Counts(1, 3));
        Assert.That(g.Book.LimitsLoaded, Is.True);
        Assert.That(g.Book.Limits.OwnLimit, Is.EqualTo(3));
        Assert.That(g.Book.Limits.MonthlyBuyLimit, Is.EqualTo(4));
        Assert.That((g.Book.Registered, g.Book.Bought), Is.EqualTo((1, 3)));
        Assert.That(g.Sent, Is.Empty);
        Assert.That(g.Shown, Is.Empty);
    }

    [Test]
    public void TheOwnListReplacesTheOwnMapInUnsignedIdOrder()
    {
        var g = new Rig();
        g.Apply(OwnList(P(5), P(9)));
        g.Apply(OwnList(P(-1), P(7), P(3)));                       // -1 is the highest unsigned key
        Assert.That(g.Book.OwnProducts.Select(p => p.Id), Is.EqualTo(new long[] { 3, 7, -1 }));
        Assert.That(g.Book.FindOwnProduct(5), Is.Null);
        Assert.That(g.Book.FindOwnProduct(7)!.Id, Is.EqualTo(7));
    }

    [Test]
    public void TheOwnListKeepsTheLastProductOfARepeatedKey()
    {
        var g = new Rig();
        g.Apply(new MesoMarketMessage.OwnList(new List<(long, MesoMarketProduct)> { (4, P(4, price: 1)), (4, P(4, price: 2)) }));
        Assert.That(g.Book.OwnProducts.Single().Price, Is.EqualTo(2));
    }

    [Test]
    public void ARegisteredProductJoinsTheOwnMapAndSetsTheDailyCount()
    {
        var g = new Rig();
        g.Apply(new MesoMarketMessage.Counts(0, 2));
        g.Apply(OwnList(P(9)));
        g.Apply(new MesoMarketMessage.Registered(P(4, own: true), 1));
        Assert.That(g.Book.OwnProducts.Select(p => p.Id), Is.EqualTo(new long[] { 4, 9 }));
        Assert.That((g.Book.Registered, g.Book.Bought), Is.EqualTo((1, 2)));
    }

    [TestCase(0)]
    [TestCase(9)]
    public void AnOwnRemovedAlwaysRemovesThenShowsTheCode(int code)
    {
        var g = new Rig();
        g.Apply(OwnList(P(4), P(9)));
        g.Apply(new MesoMarketMessage.OwnRemoved(code, 4));
        Assert.That(g.Book.OwnProducts.Select(p => p.Id), Is.EqualTo(new long[] { 9 }));
        Assert.That(g.Shown, Is.EqualTo(code == 0 ? Array.Empty<string>() : new[] { "box s_mesoMarket_error_notFoundProduct {0}|{1}|{2}" }));
    }

    [Test]
    public void TheMarketListReplacesTheSearchResultInTheServersOrder()
    {
        var g = new Rig();
        g.Apply(new MesoMarketMessage.MarketList(new[] { P(1) }));
        g.Apply(new MesoMarketMessage.MarketList(new[] { P(8), P(2), P(5) }));
        Assert.That(g.Book.MarketProducts.Select(p => p.Id), Is.EqualTo(new long[] { 8, 2, 5 }));
        Assert.That(g.Book.FindMarketProduct(1), Is.Null);
        Assert.That(g.Book.FindMarketProduct(2)!.Id, Is.EqualTo(2));
    }

    [TestCase(0, true)]
    [TestCase(0x11, true)]
    [TestCase(9, false)]
    [TestCase(0xe, false)]
    public void ABuyResultRemovesTheRowOnlyWhenBoughtOrAlreadySold(int code, bool removed)
    {
        var g = new Rig();
        g.Apply(new MesoMarketMessage.MarketList(new[] { P(8), P(2), P(2), P(5) }));
        g.Apply(new MesoMarketMessage.BuyResult(code, 2, 3));
        Assert.That(g.Book.Bought, Is.EqualTo(3));                 // set whatever the code
        Assert.That(g.Book.MarketProducts.Select(p => p.Id),
            Is.EqualTo(removed ? new long[] { 8, 2, 5 } : new long[] { 8, 2, 2, 5 }));   // the first row of the id only
        Assert.That(g.Book.FindMarketProduct(2) == null, Is.EqualTo(removed));
    }

    [Test]
    public void OtherModesChangeNothing()
    {
        var g = new Rig();
        int changed = 0;
        g.Book.Changed += _ => changed++;
        g.Apply(OwnList(P(1)));
        g.Apply(new MesoMarketMessage.Other { Mode = 9 });
        Assert.That(changed, Is.EqualTo(1));
        Assert.That(g.Book.OwnProducts.Count, Is.EqualTo(1));
    }

    // ---- the sends ----------------------------------------------------------------------------------------------------

    [Test]
    public void TheLoadForgetsTheListsAndSendsMode3()
    {
        var g = new Rig();
        g.Limits();
        g.Apply(new MesoMarketMessage.Counts(1, 1));
        g.Apply(OwnList(P(1)));
        g.Apply(new MesoMarketMessage.MarketList(new[] { P(2) }));
        g.Book.SendLoad();
        Assert.That(g.Sent, Is.EqualTo(new IOutPacket[] { new MesoMarketLoadRequest() }));
        Assert.That(g.Book.OwnProducts, Is.Empty);
        Assert.That(g.Book.MarketProducts, Is.Empty);
        Assert.That(g.Book.FindMarketProduct(2), Is.Null);
        Assert.That(g.Book.LimitsLoaded, Is.True);                 // the limits and counts stay until the answers
        Assert.That((g.Book.Registered, g.Book.Bought), Is.EqualTo((1, 1)));
    }

    [Test]
    public void TheGuardedSendsChangeNothingLocally()
    {
        var g = new Rig();
        g.Limits();
        g.Apply(OwnList(P(1, own: true)));
        g.Apply(new MesoMarketMessage.MarketList(new[] { P(2) }));
        Assert.That(g.Book.SendBuy(2), Is.True);
        Assert.That(g.Book.SendCancel(1), Is.True);
        Assert.That(g.Book.SendRegister(10_000_000, 500), Is.True);
        Assert.That(g.Book.SendSearch(10_000_000, 30_000_000), Is.True);
        Assert.That(g.Sent, Is.EqualTo(new IOutPacket[] {
            new MesoMarketBuyRequest(2), new MesoMarketCancelRequest(1), new MesoMarketRegisterRequest(10_000_000, 500),
            new MesoMarketSearchRequest(10_000_000, 30_000_000) }));
        Assert.That(g.Book.OwnProducts.Select(p => p.Id), Is.EqualTo(new long[] { 1 }));
        Assert.That(g.Book.MarketProducts.Select(p => p.Id), Is.EqualTo(new long[] { 2 }));
        Assert.That((g.Book.Registered, g.Book.Bought), Is.EqualTo((0, 0)));
        Assert.That(g.Shown, Is.Empty);
    }

    [Test]
    public void TheRegisterChecksThePriceOfOneBaseAndSendsTheTotal()
    {
        // OnRegisterButtonClick (uiblackmarketpagemeso.cpp:570): CanRegister(mesos, the price field); the box keeps the
        // mesos and GetTotalPrice (:583, :801: the field × mesos / MesoMarketBasePrice), which SendMesoMarketMode5 sends.
        var g = new Rig();
        g.Limits(basePrice: 500, range: 0.2f);                       // 400..600 a base of 10,000,000 mesos
        Assert.That(g.Book.TotalPrice(30_000_000, 500), Is.EqualTo(1500));
        Assert.That(g.Book.TotalPrice(35_000_000, 500), Is.EqualTo(1500)); // whole bases only
        Assert.That(g.Book.TotalPrice(0, 500), Is.EqualTo(0));
        Assert.That(g.Book.SendRegister(30_000_000, 1500), Is.False);  // a total in the price field is above the range
        Assert.That(g.Book.SendRegister(30_000_000, 500), Is.True);
        Assert.That(g.Book.SendRegister(5_000_000, 500), Is.False);    // under one base: a total of 0 is not sent
        Assert.That(g.Sent, Is.EqualTo(new IOutPacket[] { new MesoMarketRegisterRequest(30_000_000, 1500) }));
    }

    [Test]
    public void ARegisterTotalPastAnI64SendsNothing()
    {
        var g = new Rig { Mesos = long.MaxValue };
        g.Book.BasePrice = () => 1;
        g.Limits(basePrice: 500, range: 0.2f);
        Assert.That(g.Book.TotalPrice(long.MaxValue / 2, 500), Is.EqualTo(0));
        Assert.That(g.Book.SendRegister(long.MaxValue / 2, 500), Is.False);
        Assert.That(g.Sent, Is.Empty);
    }

    [TestCase(0L, 10L)]
    [TestCase(20L, 10L)]
    public void TheSearchSendsNothingForAnEmptyOrBackwardRange(long min, long max)
    {
        var g = new Rig();
        Assert.That(g.Book.SendSearch(min, max), Is.False);
        Assert.That(g.Sent, Is.Empty);
    }

    [Test]
    public void TheRejectedSendsSendNothingAndShowNothing()
    {
        var g = new Rig();
        g.Limits(monthly: 1);
        g.Apply(OwnList(P(1, own: true)));
        g.Apply(new MesoMarketMessage.MarketList(new[] { P(2), P(3, own: true) }));
        g.Apply(new MesoMarketMessage.Counts(0, 0));
        Assert.That(g.Book.SendBuy(99), Is.False);                 // not in the search result
        Assert.That(g.Book.SendBuy(3), Is.False);                  // own
        Assert.That(g.Book.SendCancel(2), Is.False);               // not an own listing
        Assert.That(g.Book.SendRegister(0, 500), Is.False);        // no mesos
        Assert.That(g.Book.SendRegister(10_000_000, 99), Is.False); // under the price range
        g.Mesos = 5;
        Assert.That(g.Book.SendRegister(10_000_000, 500), Is.False); // more mesos than held
        g.Apply(new MesoMarketMessage.Counts(0, 1));
        Assert.That(g.Book.SendBuy(2), Is.False);                  // the monthly limit
        Assert.That(g.Sent, Is.Empty);
        Assert.That(g.Shown, Is.Empty);
    }

    // ---- the checks ---------------------------------------------------------------------------------------------------

    [Test]
    public void CanRegisterTestsMesosThenOwnLimitThenDailyLimitThenPrice()
    {
        var g = new Rig();
        g.Limits(ownLimit: 1, daily: 1);
        g.Apply(OwnList(P(1, own: true)));
        g.Apply(new MesoMarketMessage.Counts(1, 0));
        g.Mesos = 10;
        // every test fails: the first one decides
        Assert.That(g.Book.CheckRegister(11, 1), Is.EqualTo(5));
        g.Mesos = 11;
        Assert.That(g.Book.CheckRegister(11, 1), Is.EqualTo(8));
        g.Apply(OwnList());
        Assert.That(g.Book.CheckRegister(11, 1), Is.EqualTo(0xd));
        g.Apply(new MesoMarketMessage.Counts(0, 0));
        Assert.That(g.Book.CheckRegister(11, 1), Is.EqualTo(0x10));
        Assert.That(g.Book.CheckRegister(11, 500), Is.EqualTo(0));
        Assert.That(g.Shown, Is.Empty);
        Assert.That(g.Sent, Is.Empty);
    }

    [Test]
    public void CanRegisterShowsTheFailedTestsMessage()
    {
        var g = new Rig();
        g.Limits();
        g.Mesos = 10;
        Assert.That(g.Book.CanRegister(11, 500), Is.False);
        Assert.That(g.Book.CanRegister(10, 500), Is.True);
        Assert.That(g.Shown, Is.EqualTo(new[] { "box s_mesoMarket_error_hasNotMeso {0}|{1}|{2}" }));
        Assert.That(g.Sent, Is.Empty);
    }

    [Test]
    public void ANegativeOwnLimitNeverStopsARegister()
    {
        var g = new Rig();
        g.Limits(ownLimit: -1);
        g.Apply(OwnList(P(1), P(2)));
        Assert.That(g.Book.CheckRegister(1, 500), Is.EqualTo(0));
        g.Limits(ownLimit: 0);
        Assert.That(g.Book.CheckRegister(1, 500), Is.EqualTo(8));
    }

    [Test]
    public void CanBuyTestsTheRowThenOwnThenMonthlyLimit()
    {
        var g = new Rig();
        g.Limits(monthly: 1);
        g.Apply(new MesoMarketMessage.MarketList(new[] { P(2), P(3, own: true) }));
        g.Apply(new MesoMarketMessage.Counts(0, 1));
        Assert.That(g.Book.CheckBuy(99), Is.EqualTo(9));
        Assert.That(g.Book.CheckBuy(3), Is.EqualTo(0xb));          // own before the monthly limit
        Assert.That(g.Book.CheckBuy(2), Is.EqualTo(0xe));
        g.Apply(new MesoMarketMessage.Counts(0, 0));
        Assert.That(g.Book.CheckBuy(2), Is.EqualTo(0));
        Assert.That(g.Book.CanBuy(3), Is.False);
        Assert.That(g.Book.CanBuy(2), Is.True);
        Assert.That(g.Shown, Is.EqualTo(new[] { "box s_mesoMarket_error_cannotBuyOwnProduct {0}|{1}|{2}" }));
        Assert.That(g.Sent, Is.Empty);
    }

    [Test]
    public void TheOwnFlagOfTheMarketRowDecidesNotTheOwnMap()
    {
        var g = new Rig();
        g.Limits();
        g.Apply(OwnList(P(2, own: true)));
        g.Apply(new MesoMarketMessage.MarketList(new[] { P(2, own: false) }));
        Assert.That(g.Book.CheckBuy(2), Is.EqualTo(0));
    }

    // ---- the price range ----------------------------------------------------------------------------------------------

    [Test]
    public void ThePriceRangeIsTheBaseTimesOneAndARangeClampedToTheLimits()
    {
        var g = new Rig();
        g.Limits(basePrice: 500, range: 0.2f, min: 100, max: 1000);
        // (long)(500 × (1.0001 ∓ (double)0.2f)) in double: 400.05 and 600.05, cut to 400 and 600
        Assert.That(g.Book.MinPrice(), Is.EqualTo((long)(500.0 * (1.0001 - (double)0.2f))));
        Assert.That(g.Book.MinPrice(), Is.EqualTo(400));
        Assert.That(g.Book.MaxPrice(), Is.EqualTo(600));
        g.Limits(basePrice: 500, range: 0.2f, min: 450, max: 550);
        Assert.That((g.Book.MinPrice(), g.Book.MaxPrice()), Is.EqualTo((450, 550)));
        g.Limits(basePrice: 10_000, range: 0.5f, min: 100, max: 1000);
        Assert.That((g.Book.MinPrice(), g.Book.MaxPrice()), Is.EqualTo((1000, 1000)));
        g.Limits(basePrice: 0, range: 0.5f, min: 100, max: 1000);
        Assert.That((g.Book.MinPrice(), g.Book.MaxPrice()), Is.EqualTo((100, 100)));
    }

    [Test]
    public void TheClampTestsTheLowestFirst()
    {
        var g = new Rig();
        g.Limits(basePrice: 500, range: 0.2f, min: 800, max: 700);    // a lowest above the highest: 400 and 600 both go to 800
        Assert.That((g.Book.MinPrice(), g.Book.MaxPrice()), Is.EqualTo((800, 800)));
    }

    [Test]
    public void ThePriceEdgesAreInside()
    {
        var g = new Rig();
        g.Limits(basePrice: 500, range: 0.2f);
        Assert.That(g.Book.CheckRegister(1, 400), Is.EqualTo(0));
        Assert.That(g.Book.CheckRegister(1, 600), Is.EqualTo(0));
        Assert.That(g.Book.CheckRegister(1, 399), Is.EqualTo(0x10));
        Assert.That(g.Book.CheckRegister(1, 601), Is.EqualTo(0x10));
    }

    // ---- the result messages ------------------------------------------------------------------------------------------

    [TestCase(2, "s_mesoMarket_error_errorDB")]
    [TestCase(3, "s_mesoMarket_error_shutDown")]
    [TestCase(4, "s_mesoMarket_error_alreadyDbWork")]
    [TestCase(5, "s_mesoMarket_error_hasNotMeso")]
    [TestCase(8, "s_mesoMarket_error_maxCountOwnProduct")]
    [TestCase(9, "s_mesoMarket_error_notFoundProduct")]
    [TestCase(10, "s_mesoMarket_error_invalidSearchParam")]
    [TestCase(0xb, "s_mesoMarket_error_cannotBuyOwnProduct")]
    [TestCase(0xc, "s_mesoMarket_error_cannotBuyExpireDate")]
    [TestCase(0xd, "s_mesoMarket_error_maxCountRegister")]
    [TestCase(0xe, "s_mesoMarket_error_maxCountBuy")]
    [TestCase(0xf, "s_mesoMarket_error_invalidSaleMoney")]
    public void ThePlainCodesShowTheirStringInABox(int code, string key)
    {
        var g = new Rig();
        g.Apply(new MesoMarketMessage.Result(code));
        Assert.That(g.Shown, Is.EqualTo(new[] { $"box {key} {{0}}|{{1}}|{{2}}" }));
    }

    [Test]
    public void TheOtherCodesTakeTheirOwnRoute()
    {
        var g = new Rig();
        g.Limits(basePrice: 500, range: 0.2f);
        g.Blocked.Add(MesoMarketBook.RegisterBlockKind);
        foreach (int code in new[] { 0, 6, 7, 0x10, 0x11, 0x12, 0x13, 0x14, 1, 0x15, -1 })
            g.Book.ShowResultMessage(code);
        Assert.That(g.Shown, Is.EqualTo(new[] {
            "merat ask",
            "token ask",
            $"box s_mesoMarket_error_invalidBuyMerat {0.2f * 100.0f}|400|600",
            "notice s_mesoMarket_error_alreadySoldProduct {0}|{1}|{2} 1 True",
            // 0x12: kind 0x28 has no block, nothing
            "block 27",
            "box #d56",
            "box s_mesoMarket_error_unknown 1|{1}|{2}",
            "box s_mesoMarket_error_unknown 21|{1}|{2}",
            "box s_mesoMarket_error_unknown -1|{1}|{2}",
        }));
    }

    [Test]
    public void TheBuyBlockIsKind0x28()
    {
        var g = new Rig();
        g.Blocked.Add(MesoMarketBook.BuyBlockKind);
        g.Book.ShowResultMessage(0x12);
        g.Book.ShowResultMessage(0x13);
        Assert.That(g.Shown, Is.EqualTo(new[] { "block 28" }));
    }

    // ---- the rows -----------------------------------------------------------------------------------------------------

    [Test]
    public void TheOwnRowsMarkTheExpiredOnes()
    {
        var g = new Rig();                                          // the server time is 1000
        g.Apply(OwnList(P(1, meso: 30_000_000, price: 900, expires: 1000), P(2, meso: 5_000_000, price: 70, expires: 1001)));
        var rows = g.Book.OwnRows();
        Assert.That(rows.Select(r => (r.Id, r.UnitPrice, r.SubText, r.ButtonText, r.EndTime)), Is.EqualTo(new[] {
            (1L, 300L, "$s_mesoMarket_own_product_expired", "$s_mesoMarket_cancel_sell_expired", (long?)null),
            (2L, 70L, (string)null, "$s_mesoMarket_cancel_sale", (long?)1001),
        }));
    }

    [Test]
    public void TheMarketRowsMarkTheOwnOnes()
    {
        var g = new Rig();
        g.Apply(new MesoMarketMessage.MarketList(new[] { P(3, own: true), P(1) }));
        var rows = g.Book.MarketRows();
        Assert.That(rows.Select(r => (r.Id, r.SubText, r.ButtonText)), Is.EqualTo(new[] {
            (3L, "$s_mesoMarket_own_product", "$s_mesoMarket_buy_product"),
            (1L, "", "$s_mesoMarket_buy_product"),
        }));
    }

    [Test]
    public void TheProductUnitsAreReadUntilAKeyIsMissing()
    {
        var keys = new Dictionary<string, string> { ["MesoMarketProductUnit0"] = "10000000", ["MesoMarketProductUnit1"] = "2E7", ["MesoMarketProductUnit3"] = "5" };
        Assert.That(GameTables.MesoMarketUnits(k => keys.GetValueOrDefault(k)), Is.EqualTo(new long[] { 10_000_000, 20_000_000 }));
    }
}
