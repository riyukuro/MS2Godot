using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Shop;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

// Each guard between a press and a payment on its own: most stand behind another one, so a whole purchase does not show that they work.
public partial class MeratBuyWindowTests
{
    static MarketBillView Bare(List<string> told, List<int> packs = null, bool gift = true, bool rowGift = true)
    {
        var view = new MarketBillView { Chose = (_, pack) => packs?.Add(pack) };
        view.Report = (n, _) => { told.Add(n); return null; };
        var row = new MarketBillRow { Option = 1, EnableGift = rowGift };
        for (int i = 0; i < 3; i++) row.Options.Add(new MarketBillOption(i, i + " pcs", "", 10 * i, 10 * i, "", 0));
        var p = new MarketBillParam { Type = 1, Gift = gift };
        p.Rows.Add(row);
        view.Show(p, "", "", "");
        Pass(view, 0.7);
        told.Clear();
        return view;
    }

    [Test]
    public void EachButtonOfTheBillWorksOnlyInItsOwnPage()
    {
        var told = new List<string>();
        var view = Bare(told);
        view.PickGive();
        Assert.That(told, Is.Empty, "nothing is given from the page that buys");
        view.PickGift();
        view.PickGive();
        Assert.That(told, Has.No.Member("onClickGiftOk"), "the gift's page has only just come into sight");
        Pass(view, 0.7);
        told.Clear();
        view.PickBuy();
        Assert.That(told, Is.Empty, "nothing is bought from the gift's page");
        view.PickGive();
        Assert.That(told, Is.EqualTo(new[] { "onClickGiftOk" }));
    }

    [Test]
    public void ABillWithoutGiftsNeverTurnsIntoOne()
    {
        var view = Bare(new(), gift: false);
        view.PickGift();
        Assert.That(view.Gifting, Is.False);
        view.Resume((true, "Friend", "hello"));
        Assert.That(view.Gifting, Is.False, "nor when it takes another form");
    }

    [Test]
    public void ARowThatCannotBeGivenIsGreyOnlyInTheGiftsPage()
    {
        var view = Bare(new(), rowGift: false);
        Assert.That(view.Greyed(view.Rows[0]), Is.False);
        view.PickGift();
        Assert.That((view.Gifting, view.Greyed(view.Rows[0])), Is.EqualTo((true, true)));
        var can = Bare(new());
        can.PickGift();
        Assert.That(can.Greyed(can.Rows[0]), Is.False);
    }

    [Test]
    public void APressTooSoonAfterAPackStartsTheShortWaitAnew()
    {
        var told = new List<string>();
        var packs = new List<int>();
        var view = Bare(told, packs);
        int at = Enumerable.Range(0, 3).First(i => view.Rows[0].Options[i].Id == view.Rows[0].Option);
        view.PickPack(0, at);
        Assert.That(packs, Is.Empty, "the pack that is picked already");
        view.PickPack(0, 2);
        Assert.That(packs, Is.EqualTo(new[] { 2 }));
        Pass(view, 0.25);
        view.PickBuy();
        Pass(view, 0.25);
        view.PickBuy();
        Assert.That(told, Is.Empty, "a quick row of presses buys nothing");
        Pass(view, 0.4);
        view.PickBuy();
        Assert.That(told, Is.EqualTo(new[] { "onClickBuy" }));
    }

    static readonly Action<List<MeratPremiumProduct>> TwoPacks = static g => g[0].Subs.Add(new MeratPremiumProduct
    { Id = First + 50, ParentId = First, ItemId = Item, Grade = 1, Currency = 1, Price = 700, SalePrice = 700, Quantity = 10 });

    static object KeyOf(Rig r, bool give = false)
    {
        r.Bill.Run(0.05);
        return r.Phone ? r.Bill.Part(give ? "give" : "buy").Key : ((MarketBillWindow)r.Bill.Pc).PlaceOf(give ? BillSpot.Give : BillSpot.Buy).Value.Thing;
    }

    /// <summary>A finger that went down on one price must not buy another: what the button is for changes with the price, the pack, the money
    /// and the offer.</summary>
    [Test, GameData]
    public void TheButtonIsForExactlyWhatShows([Values] bool phone, [Values] bool gift)
    {
        var r = new Rig(phone);
        r.Price(0);
        if (gift) { r.Bill.Run(0.7); r.BillView.PickGift(); }
        object late = KeyOf(r, gift);
        r.Bill.Run(0.7);
        object shown = KeyOf(r, gift);
        Assert.That(shown, Is.Not.Null.And.Not.EqualTo(late), "a press that began before the bill was seen");
        var row = r.BillView.Rows[0];
        foreach (var (what, change) in new (string, Action<MarketBillRow, int>)[]
            { ("price", static (b, d) => b.Price += d), ("pack", static (b, d) => b.Option += d), ("money", static (b, d) => b.PayType += d), ("offer", static (b, d) => b.SerialId += d) })
        {
            change(row, 1); r.BillView.RowsChanged();
            Assert.That(KeyOf(r, gift), Is.Not.EqualTo(shown), what);
            change(row, -1); r.BillView.RowsChanged();
            Assert.That(KeyOf(r, gift), Is.EqualTo(shown), what);
        }
    }

    [Test, GameData]
    public void TheGiftButtonOfAnUnseenBillIsAnother([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Price(0);
        r.Bill.Run(0.05);
        object Key() => phone ? r.Bill.Part("gift").Key : ((MarketBillWindow)r.Bill.Pc).PlaceOf(BillSpot.Gift).Value.Thing;
        object late = Key();
        r.Bill.Run(0.7);
        Assert.That(Key(), Is.Not.EqualTo(late));
    }

    [Test, GameData]
    public void ThePhonesGiveButtonComesOnWhenThePageWasSeen()
    {
        var r = new Rig(true);
        r.Price(0);
        r.Bill.Run(0.7);
        r.Bill.Tap("gift");
        r.Bill.Run(0.1);
        Assert.That(r.Bill.Part("give").Look, Is.EqualTo(PhoneLook.Off));
        r.Bill.Run(0.7);
        Assert.That(r.Bill.Part("give").Look, Is.EqualTo(PhoneLook.Yellow));
    }

    [Test, GameData]
    public void ThePhonesListOfPacksGoesWithItsPage()
    {
        var r = new Rig(true, TwoPacks);
        var goods = new[] { r.Held.FindProduct(new MeratKey(First, 0)), r.Held.FindProduct(new MeratKey(First + 1, 0)) };
        Assert.That(r.C.OpenBuyBill(goods.Select(static p => (p, 0L, 1)).ToArray(), 1, 1), Is.True);
        r.Bill.Run(0.7);
        r.Bill.TapFirst("pack ");
        r.Bill.Run(0.5);
        var page = (PhoneMarketBillWindow)r.Bill.Page;
        Assert.That(page.PopupName, Is.Not.Null);
        r.BillView.PickGift();
        r.Bill.Run(0.5);
        Assert.That((r.BillView.Gifting, page.PopupName), Is.EqualTo((true, (string)null)));
    }

    /// <summary>The sums are those of the pack that is picked, already when the row is drawn again.</summary>
    [Test, GameData]
    public void TheSumsGoWithThePack([Values] bool phone)
    {
        var r = new Rig(phone, TwoPacks);
        r.Price(0);
        r.Bill.Run(0.7);
        string one = r.BillView.Fees;
        Assert.That(one, Does.Contain("100"));
        string atRows = null;
        r.BillView.Moved += what => { if ((what & BillChange.Rows) != 0) atRows ??= r.BillView.Fees; };
        r.BillView.PickPack(0, 1);
        Assert.That((r.B.Total, r.BillView.Fees), Is.EqualTo((700L, one.Replace("100", "700"))));
        Assert.That(atRows, Is.EqualTo(r.BillView.Fees));
        r.BillView.PickPack(0, 0);
        Assert.That((r.B.Total, r.BillView.Fees), Is.EqualTo((100L, one)));
    }

    [Test, GameData]
    public void ABillThatIsPaidTakesNoOtherForm([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Price(0);
        Assert.That(r.B.CanShowAgain, Is.True);
        bool? during = null;
        var buy = r.B.Param.Buy;
        r.B.Param.Buy = (p, pay) => { during = r.B.CanShowAgain; buy(p, pay); };
        r.Buy();
        Assert.That((during, r.Sent.Count, r.B.CanShowAgain), Is.EqualTo(((bool?)false, 1, false)));
    }

    // ---- what the market checks again when the bill says yes

    static MeratProduct DesignBill(Rig r)
    {
        r.C.Feature = static f => f is 0x45 or 0x46 or 0x47;
        var p = MeratMarketPageTests.Design(9001, "Coat");
        Assert.That(r.C.OpenBuyBill([(p, 0L, 1)], 1, 1), Is.True);
        return p;
    }

    [Test, GameData]
    public void ADesignIsBoughtOnlyForThePriceThatShows([Values] bool phone, [Values] bool changed)
    {
        var r = new Rig(phone);
        var p = DesignBill(r);
        if (changed) p.Ugc.Price++;
        r.Buy();
        Assert.That(r.Sent.Select(static b => (b.UgcId, b.Price)), Is.EqualTo(changed ? [] : new[] { (9001L, 150L) }));
    }

    public enum Design { Fine, Stopped, Refused, Own }

    /// <summary>A design whose sale ended while the bill was open is not given, also when only a newer page of the shop knows it.</summary>
    [Test, GameData]
    public void ADesignThatIsNotOnSaleIsNotGiven([Values] bool phone, [Values] Design what, [Values] bool newer)
    {
        var r = new Rig(phone);
        var p = DesignBill(r);
        byte state = what switch { Design.Stopped => 4, Design.Refused => 3, _ => 1 };
        if (newer)
        {
            r.Held.Apply(new MeretMarketBrowse { Mode = 0x1b, Page = 1, Products = { MeratMarketPageTests.Design(9001, "Coat", state) } });
            r.Later();
            Assert.That(p.Ugc.State, Is.EqualTo(1), "the bill's own record is the old one");
        }
        else p.Ugc.State = state;
        if (what == Design.Own) (r.C.AccountId, r.C.CharacterId) = (static () => 77, static () => 78);
        r.Give("Friend");
        r.Bill.Run(0.5);
        if (r.Sent.Count == 0 && r.Asks?.Type != 0) r.Say(0);
        Assert.That(r.Sent.Count, Is.EqualTo(what == Design.Fine ? 1 : 0));
        if (what != Design.Fine) Assert.That(r.Boxes, Is.Not.Empty, "the reason is told");
    }

    [Test, GameData]
    public void OnlyTheRowsThatCanBeGivenAreGiven([Values] bool phone)
    {
        var r = new Rig(phone);
        var goods = new[] { r.Held.FindProduct(new MeratKey(First, 0)), r.Held.FindProduct(new MeratKey(First + 1, 0)) };
        r.C.OpenBuyBill(goods.Select(static p => (p, 0L, 1)).ToArray(), 1, 1);
        r.B.Param.Rows[1].EnableGift = false;
        r.Give("Friend");
        r.Bill.Run(0.5);
        if (r.Sent.Count == 0) r.Say(0);
        r.Accept();
        r.Later();
        Assert.That(r.Sent.Select(static b => (b.PremiumId, b.Gift)), Is.EqualTo(new[] { (First, 1) }));
    }

    /// <summary>Each line can be paid, all together cannot: nothing is sent, and not the first line only.</summary>
    [Test, GameData]
    public void WhatTheWholeBillCostsMustBeThere([Values] bool phone, [Values] bool gift)
    {
        var r = new Rig(phone);
        var goods = new[] { r.Held.FindProduct(new MeratKey(First, 0)), r.Held.FindProduct(new MeratKey(First + 1, 0)) };
        r.C.OpenBuyBill(goods.Select(static p => (p, 0L, 1)).ToArray(), 1, 1);
        r.Merets = 299;
        if (gift) { r.Give("Friend"); r.Bill.Run(0.5); if (r.Asks != null) r.Say(0); }
        else r.Buy();
        Assert.That(r.Sent, Is.Empty);
        Assert.That(r.Notices, Has.Member(ProgressData.Of.Model(50).Tables.Common("s_err_lack_merat")));
    }

    [Test, GameData]
    public void WithoutTheGiftFeatureTheBillHasNoGift([Values] bool phone, [Values] bool feature)
    {
        var r = new Rig(phone);
        r.C.Feature = f => f == 0x47 || feature && f == 0x45;
        r.Price(0);
        Assert.That(r.BillView.CanGift, Is.EqualTo(feature));
    }

    /// <summary>The packet names the rate of the newest page, as the original reads the held product when it sends.</summary>
    [Test, GameData]
    public void ThePacketTakesTheCountsOfTheNewestPage([Values] bool phone)
    {
        var r = new Rig(phone, static g => (g[0].Type, g[0].RandomArg1, g[0].RandomArg2, g[0].LimitCount, g[0].HomeSoldCount) = (6, 3, 4, 10, 1));
        r.C.OpenBuyBill([(r.Held.FindProduct(new MeratKey(First, 0)), 0L, 1)], 1, 1);
        r.Goods[0].HomeSoldCount = 4;
        r.Home();
        r.Buy();
        Assert.That(r.Sent.Select(static b => (b.PremiumId, b.Price, b.HomeA, b.HomeB, b.HomeCount)), Is.EqualTo(new[] { (First, 100L, 3, 4, 6) }));
    }

    /// <summary>A coupon is drawn once: a second press waits for the answer, and one that never comes is given up.</summary>
    [Test, GameData]
    public void ACouponIsDrawnOnce([Values] bool phone)
    {
        var r = new Rig(phone, static g => g[0].Type = 8);
        long now = 1000;
        r.C.draws.Now = () => now;
        r.View.HasLuck = static () => true;
        Assert.That(r.View.MustDraw(r.Row(0)), Is.True);
        int before = r.Asked.Count;
        r.View.PickBuy(r.Row(0));
        r.View.PickBuy(r.Row(0));
        Assert.That((r.Asked.Count - before, r.Bills), Is.EqualTo((1, 0)));
        now += 4900; r.Later();
        r.View.PickBuy(r.Row(0));
        Assert.That(r.Asked.Count - before, Is.EqualTo(1));
        now += 200; r.Later();
        r.View.PickBuy(r.Row(0));
        Assert.That(r.Asked.Count - before, Is.EqualTo(2), "no answer: it can be tried again");
        r.C.OnRandomCouponPick(new MeratRandomPick(First, 0, 0, 1, 0));
        Assert.That(r.C.draws.Any, Is.False, "answered");
    }

    // ---- the market's own buttons

    static MarketRow RowOf(params (string Key, object Value)[] more)
    {
        var d = new Dictionary<string, object> { ["productOID"] = "P_500", ["priceType"] = 1, ["price"] = 100, ["salePrice"] = 100, ["productUIType"] = 0 };
        foreach (var (k, v) in more) d[k] = v;
        return new MarketRow(d);
    }

    [Test, GameData]
    public void APriceOpensNothingForWhatIsNotForSale()
    {
        var r = new Rig(false);
        var told = new List<(string Name, object[] Arguments)>();
        r.View.Report = (n, a) => { told.Add((n, a)); return null; };
        foreach (var (what, row) in new[]
            { ("hidden", RowOf(("isBlind", true))), ("sold out", RowOf(("soldOut", true))), ("over", RowOf(("expired", true))), ("locked", RowOf(("requireAchieve", "title"))),
              ("not yet", RowOf(("firstSaleTimeBefore", true), ("startNextSaleRemainTime", 60))), ("again later", RowOf(("startNextSaleRemainTime", 60))) })
        {
            r.View.PickBuy(row);
            Assert.That(told, Is.Empty, what);
        }
        r.View.PickBuy(RowOf());
        r.View.PickBuy(RowOf(("endSaleRemainTime", 60)));
        Assert.That(told.Select(static t => t.Name), Is.EqualTo(new[] { "onClickBuy", "onClickBuy" }));
    }

    [Test, GameData]
    public void TheSecondPriceNamesItsOwnMoney()
    {
        var r = new Rig(false);
        var money = new List<int>();
        r.View.Report = (n, a) => { money.Add(Convert.ToInt32(r.C.Host.Get(a[0], "priceType"))); return null; };
        var row = RowOf(("price2", 50), ("salePrice2", 50), ("priceType2", 2));
        r.View.PickBuy(row);
        r.View.PickBuy(row, second: true);
        Assert.That(money, Is.EqualTo(new[] { 1, 2 }));
    }

    [Test, GameData]
    public void ADesignIsStoppedOnlyOnSaleAndSoldAgainOnlyStopped()
    {
        var r = new Rig(false);
        var told = new List<string>();
        r.View.Report = (n, _) => { told.Add(n); return null; };
        var (sale, stopped) = (RowOf(("saleState", MarketRow.OnSale)), RowOf(("saleState", MarketRow.Stopped)));
        r.View.PickStopSale(stopped);
        r.View.PickResale(sale);
        Assert.That(told, Is.Empty);
        r.View.PickStopSale(sale);
        r.View.PickResale(stopped);
        Assert.That(told, Is.EqualTo(new[] { "onClickStopSale", "onClickReSale" }));
    }

    /// <summary>The client's own largest interface has a stage lower than this window.</summary>
    [Test, GameData]
    public void ASmallStageShowsAllOfTheMarket()
    {
        var r = new Rig(false);
        r.Market.StaysWhole(r.View.Above, () => r.View.Fit, MeratSpot.Close);
    }
}
