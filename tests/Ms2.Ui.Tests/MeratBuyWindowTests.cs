using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Shop;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>Buying in the Meret Market as the engine draws it and on a phone's pages, over the real controllers of the market and of its
/// bill: a press is at most one purchase, for the price that shows, whatever the server says or does not say.</summary>
[DataFixture, NonParallelizable]
public partial class MeratBuyWindowTests
{
    const long Now = 1_800_000_000;
    const int Item = 11300001, First = 500;

    internal sealed partial class Rig
    {
        public readonly MeratMarketDialogController C;
        public readonly MeratHeldProducts Held = new();
        public readonly MeratPurchaseQueue Purchases = new();
        public readonly List<IOutPacket> Asked = new();
        public readonly List<MeretMarketBuy> Sent = new();
        public readonly List<string> Notices = new(), Boxes = new(), Results = new();
        public readonly List<MeratPremiumProduct> Goods = new();
        public ProgressHand Market, Bill;
        public MarketBillDialogController B;
        public MessageBoxData Asks;
        public long Merets = 100_000;
        public int Free = 10, Bills;
        public bool Linked = true, Phone;
        readonly UiModel model;
        readonly PhoneScreen? screen;
        readonly double text;

        public Rig(bool phone, Action<List<MeratPremiumProduct>> goods = null, PhoneScreen? screen = null, double text = 1, bool global = false, bool movie = false)
        {
            (this.screen, this.text) = (screen, text);
            Phone = phone;
            model = ProgressData.Of.Model(50);
            for (int i = 0; i < 6; i++) Goods.Add(Product(First + i, 100 * (i + 1)));
            goods?.Invoke(Goods);
            Purchases.Send = b => { if (Linked) Sent.Add(b); return Linked; };
            Purchases.Notice = Notices.Add;
            Purchases.TextKey = static k => k;
            Purchases.Text = static id => id == 0x9f4 ? "{0}{1}" : "{0} {1} {2}";
            Purchases.PriceText = static (_, n) => n.ToString();
            Purchases.ShowResult = (_, s, _) => Results.Add(s);
            Purchases.CloseBill = () => { if (B is { IsClosed: false }) B.Close(); };
            Purchases.MarkBasketLineBought = Held.MarkBasketLineBought;
            Purchases.ClearBoughtBasketLines = Held.ClearBoughtBasketLines;
            C = new MeratMarketDialogController
            {
                Held = Held, Purchases = Purchases, Send = Asked.Add, Notice = Notices.Add, ShowData = b => { Asks = b; Boxes.Add(b.Msg); },
                BlueBalance = () => Merets, RedBalance = () => Merets, Feature = f => f is 0x45 or 0x47 || model.IsFeatureEnabled(f), PlayerName = static () => "Me",
                Buyer = new MeratBuyer { Level = static () => 50, ServerTime = static () => Now },
                ItemTab = static _ => 1, EmptySlotCount = _ => Free, InventoryTabName = static _ => "bag",
                OpenMarketBill = Pay, Categories = ShopCategoryTable.Of(ProgressData.Of.Packs), Gms2 = global,
            };
            if (global) C.SalePrice = new ShopSaleEvents { Global = static () => true }.SalePrice;
            Held.ListsArrived += k => { if (!C.IsClosed) C.BuildItemList(k); };
            Held.SearchResultArrived += C.ShowSearchPage;
            Held.MyShopLoaded += () => { C.RefreshMyShopPage(); C.InitMarketData(); };
            Held.SellerHistoryLoaded += C.OnSellerHistory;
            Held.BookMarksLoaded += C.UpdateSellerList;
            Held.BasketAdded += (e, i) => C.OnBasketAdded(e, i);
            Held.BasketRemoved += (k, i) => C.OnBasketRemoved(k, i);
            Held.BasketUpdated += (e, i) => C.OnBasketUpdated(e, i);
            if (movie) Movie = Load(C); else Market = new ProgressHand(C, model, phone, () => { var h = new MeratMarketWindowHost(C); return (h, h.Window); },
                kit => { var p = new PhoneMeratMarketWindow(kit); return (p, new PhoneMeratMarketHost(C, p)); }, screen, text) { Each = () => { if (!C.IsClosed) C.Tick(); } };
            Home();
        }

        public static MeratPremiumProduct Product(int id, long price) => new()
        {
            Id = id, Type = 1, ItemId = Item, Grade = 1, JobFlags = 0xfff, Currency = 1, Price = price, SalePrice = price, Quantity = 1, CategoryId = 1, Visible = true, Giftable = 1,
        };

        /// <summary>The server's page of the first tab: every product new, as an answer makes them.</summary>
        public void Home()
        {
            var b = new MeretMarketBrowse { Mode = 0x65, Page = 0, HomeGroups = [new(), new(), new()] };
            foreach (var m in Goods)
                b.Products.Add(new MeratProduct { Kind = 0, Key = new MeratKey(m.Id, 0), Premium = Product(m.Id, m.SalePrice) is var n && Copy(m, n) ? n : null });
            Held.Apply(b);
            Later();
            static bool Copy(MeratPremiumProduct m, MeratPremiumProduct n)
            {
                (n.Price, n.SalePrice, n.EndDate, n.BuyLimit, n.BuyLimitMax, n.BuyCount, n.Giftable, n.Type) = (m.Price, m.SalePrice, m.EndDate, m.BuyLimit, m.BuyLimitMax, m.BuyCount, m.Giftable, m.Type);
                (n.ItemId, n.Currency, n.RandomSale, n.RandomRate, n.RandomCount, n.RandomSaleDay, n.Point) = (m.ItemId, m.Currency, m.RandomSale, m.RandomRate, m.RandomCount, m.RandomSaleDay, m.Point);
                (n.RandomArg1, n.RandomArg2, n.LimitCount, n.HomeSoldCount) = (m.RandomArg1, m.RandomArg2, m.LimitCount, m.HomeSoldCount);
                n.Subs.AddRange(m.Subs);
                return true;
            }
        }

        void Pay(MarketBillParam p)
        {
            if (B is { IsClosed: false }) return;
            Bills++;
            B = new MarketBillDialogController
            {
                Text = static k => k, TextId = static _ => "{0}", PriceText = static (_, n) => n.ToString(), CurrencyName = static _ => "merets",
                PlayerName = static () => "Me", ShowBox = b => { Asks = b; Boxes.Add(b.Msg); }, BlockedBuddy = static n => n == "Blocked",
            };
            B.SetParam(p);
            var c = B;
            if (Movie != null) { MovieBill = Load(c); return; }
            Bill = new ProgressHand(c, model, Phone, () => { var h = new MarketBillWindowHost(c); return (h, h.Window); },
                kit => { var page = new PhoneMarketBillWindow(kit); return (page, new PhoneMarketBillHost(c, page)); }, screen, text);
        }

        public string Oid(int i) => MeratMarketRows.Key(new MeratKey(Goods[i].Id, 0));

        /// <summary>Presses the price of an offer, which opens its bill.</summary>
        public void Price(int i)
        {
            if (Movie != null) { PressMovie(Offer(i), "m_buy"); return; }
            if (!Phone) { Market.Click(MeratSpot.Buy, i); return; }
            // the page of an offer that was looked at before is left first
            if (!Market.Has("offer " + Oid(i))) { Market.Page.Back(); Market.Run(0.5); }
            Market.Tap("offer " + Oid(i));
            Market.Run(0.5);
            Market.Tap("buy");
        }

        /// <summary>Looks at the bill and presses "buy" on it, whether the bill is still there or not.</summary>
        public void Buy() { if (Movie != null) { PressMovie(MovieBill.Entity, "m_btnBuy", MovieBill); return; } Bill.Run(0.7); BuyAtOnce(); }
        public void BuyAtOnce()
        {
            if (Bill.Page != null) Bill.Tap("buy"); else Bill.Click(BillSpot.Buy);
        }

        /// <summary>Turns the bill to its gift page, writes a name and presses "give".</summary>
        public void Give(string name, string message = "")
        {
            if (Movie != null) { GiveMovie(name, message); return; }
            if (!BillView.Gifting) { Bill.Run(0.7); if (Bill.Page != null) Bill.Tap("gift"); else Bill.Click(BillSpot.Gift); Bill.Run(0.5); }
            BillView.Of(BillField.Name).text = name;
            BillView.Of(BillField.Message).text = message;
            Bill.Run(0.7);
            if (Bill.Page != null) Bill.Tap("give"); else Bill.Click(BillSpot.Give);
        }
        /// <summary>Answers the box that is up: 0 yes, 1 no.</summary>
        public void Say(int button) { var b = Asks; Assert.That(b?.Callback, Is.Not.Null, "something is asked"); b.Callback(button, b); }

        public MarketBillView BillView => Bill.Page is PhoneMarketBillWindow p ? p.View : ((MarketBillWindow)Bill.Pc).View;
        public MeratMarketView View => C.Native;
        public MarketRow Row(int i) => View.Page.Rows.First(r => r.Oid == Oid(i));

        public void Refuse(int error, MeretMarketBuy of = null) => Answer(MeretMarketPacket.WriteFailed(of ?? Sent[^1], error));
        public void Accept(MeretMarketBuy of = null) => Answer(MeretMarketPacket.WriteSucceeded(of ?? Sent[^1], 1, 1, 0, 0));
        void Answer(byte[] b) { Purchases.OnAnswer(MeretMarketPacket.Read(new Maple2.PacketLib.Tools.ByteReader(b))); Later(); }

        /// <summary>Long enough after a press that the next one is none of a double one.</summary>
        public void Later() { if (Movie != null) { Ticks(); return; } Market.Run(0.5); Bill?.Run(0.5); }
    }

    [Test, GameData]
    public void WhatCostsNothingIsReceived()
    {
        var r = new Rig(phone: true, goods => (goods[1].Price, goods[1].SalePrice) = (0, 0));
        Assert.That(new[] { r.Row(0).Free, r.Row(1).Free }, Is.EqualTo(new[] { false, true }));
        r.Market.Tap("offer " + r.Oid(1));
        r.Market.Run(0.5);
        AdPushLimitedWindowTests.PhoneSays(r.Market.Part("buy"));
    }

    [Test, GameData]
    public void APressBuysOnceForThePriceThatShows([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Price(2);
        Assert.That((r.Bills, r.Sent.Count), Is.EqualTo((1, 0)), "the price opens the bill and buys nothing");
        Assert.That(r.BillView.Rows.Select(x => (x.SerialId, x.Price)), Is.EqualTo(new[] { (First + 2, 300L) }));
        r.Buy();
        Assert.That(r.Sent.Select(b => (b.PremiumId, b.Price, b.Quantity, b.Gift, b.Index, b.Total)), Is.EqualTo(new[] { (First + 2, 300L, 1, 0, 0, 1) }));
        r.Later();
        Assert.That(r.B.IsClosed, Is.True, "the bill is gone once it is paid");
        r.Accept();
        Assert.That((r.Sent.Count, r.Results.Count, r.Purchases.Running), Is.EqualTo((1, 1, false)));
    }

    /// <summary>A quick double press on an offer's price: the second one falls on the bill that just opened, and is not meant for it, however
    /// many follow it. A press after a look at the bill buys.</summary>
    [Test, GameData]
    public void AQuickSecondPressDoesNotPayTheBillItOpened([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Price(0);
        for (int i = 0; i < 14; i++) { r.BuyAtOnce(); r.Bill.Run(i < 6 ? 0.1 : 0.15); }
        Assert.That((r.Sent.Count, r.B.IsClosed), Is.EqualTo((0, false)));
        r.Buy();
        Assert.That(r.Sent.Count, Is.EqualTo(1));
    }

    /// <summary>A frame that takes long, as the first with a new window does, is no look at the bill: the second press of a quick two waits
    /// behind it and comes at once after it.</summary>
    [Test, GameData]
    public void ASlowFrameIsNoLookAtTheBill([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Price(0);
        r.Bill.Frame(1.5);
        r.BuyAtOnce();
        Assert.That((r.Sent.Count, r.B.IsClosed), Is.EqualTo((0, false)));
        r.Buy();
        Assert.That(r.Sent.Count, Is.EqualTo(1));
    }

    /// <summary>The bill of a drawn coupon opens while the coupon's film still covers it: it takes no press until it was seen.</summary>
    [Test, GameData]
    public void ABillUnderTheFilmOfACouponTakesNoPress([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Price(0);
        bool film = true;
        r.B.Hidden = () => film;
        r.Bill.Run(5);
        r.BuyAtOnce();
        Assert.That((r.Sent.Count, r.Bills), Is.EqualTo((0, 1)));
        film = false;
        r.BuyAtOnce();
        Assert.That(r.Sent.Count, Is.Zero, "it has only just come into sight");
        r.Buy();
        Assert.That(r.Sent.Count, Is.EqualTo(1));
    }

    /// <summary>Who presses calmly again and again is heard: a press too early does not put the bill off for as long as a new one.</summary>
    [Test, GameData]
    public void CalmPressesAreHeard([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Price(0);
        int presses = 0;
        while (r.Sent.Count == 0 && presses < 6) { r.Bill.Run(0.5); r.BuyAtOnce(); presses++; }
        Assert.That((r.Sent.Count, presses), Is.EqualTo((1, 2)));
    }

    /// <summary>The second press of a quick two on a pack falls on the button under the list of packs, where a new price has just come.</summary>
    [Test, GameData]
    public void AQuickSecondPressOnAPackDoesNotBuyIt([Values] bool phone)
    {
        var r = new Rig(phone, static g => g[0].Subs.Add(new MeratPremiumProduct { Id = First + 50, ParentId = First, ItemId = Item, Grade = 1, Currency = 1, Price = 700, SalePrice = 700, Quantity = 10 }));
        r.Price(0);
        r.Bill.Run(0.7);
        r.BillView.PickPack(0, 1);
        Assert.That(r.BillView.Rows[0].Price, Is.EqualTo(700), "the other pack is picked");
        r.Bill.Run(0.1);
        r.BuyAtOnce();
        Assert.That(r.Sent.Count, Is.Zero);
        r.Buy();
        Assert.That(r.Sent.Select(static b => b.Price), Is.EqualTo(new[] { 700L }));
    }

    /// <summary>Nor does it pick another pack or turn to the gift's page.</summary>
    [Test]
    public void AQuickSecondPressPicksNoOtherPack()
    {
        var picked = new List<int>();
        var view = new MarketBillView { Chose = (_, pack) => picked.Add(pack) };
        var row = new MarketBillRow { Option = 1, EnableGift = true };
        for (int i = 1; i <= 3; i++) row.Options.Add(new MarketBillOption(i, i + " pcs", "", 10 * i, 10 * i, "", 0));
        var p = new MarketBillParam { Type = 1, Gift = true };
        p.Rows.Add(row);
        view.Show(p, "", "", "");
        for (int i = 0; i < 5; i++) { Pass(view, 0.2); view.PickPack(0, 1); view.PickGift(); }
        Assert.That((picked.Count, view.Gifting), Is.EqualTo((0, false)));
        Pass(view, 0.7);
        view.PickPack(0, 1); view.PickPack(0, 2);
        Assert.That(picked, Is.EqualTo(new[] { 1, 2 }));
    }
    static void Pass(MarketBillView view, double seconds) { for (double t = 0; t < seconds - 1e-9; t += 0.05) view.Run(0.05); }

    /// <summary>The button says when it takes a press: off with the new bill and after a pack was picked, on after a look. A press begun while
    /// it is off does nothing when it is on by the time the finger leaves.</summary>
    [Test, GameData]
    public void TheButtonIsOffUntilItTakesAPress([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Price(0);
        Assert.That((Off(), r.BillView.Waits), Is.EqualTo((true, true)));
        r.Bill.Run(0.4);
        Assert.That(Off(), Is.True);
        r.Bill.Hold("buy", BillSpot.Buy, 0.4);
        Assert.That((Off(), r.BillView.Waits), Is.EqualTo((false, false)));
        Assert.That(r.Sent.Count, Is.Zero, "the press began on a button that was off");
        r.Bill.Run(0.4);        // a phone takes a tap at the same place sooner for the second of two
        r.BuyAtOnce();
        Assert.That(r.Sent.Count, Is.EqualTo(1));

        bool Off() => phone ? r.Bill.Part("buy").Look == PhoneLook.Off : ((MarketBillWindow)r.Bill.Pc).Late((int)BillSpot.Buy);
    }

    /// <summary>The pad's confirm waits as a click does.</summary>
    [Test, GameData]
    public void ThePadsConfirmWaitsToo()
    {
        var r = new Rig(false);
        r.Price(0);
        for (int i = 0; i < 8; i++) { r.Bill.Pc.Press(new PlaceHit((int)BillSpot.Buy, 0)); r.Bill.Run(0.1); }
        Assert.That(r.Sent.Count, Is.Zero);
        r.Bill.Run(0.7);
        r.Bill.Pc.Press(new PlaceHit((int)BillSpot.Buy, 0));
        Assert.That(r.Sent.Count, Is.EqualTo(1));
    }

    [Test, GameData]
    public void ASecondPressBuysNothingMore([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Price(0);
        var bill = r.Bill;
        r.Buy();
        // the bill still fades out: a press on what is left of it, by the hand and by the view itself
        if (phone) { if (bill.Has("buy")) bill.Tap("buy"); } else if (bill.Pc.PlaceOf(new PlaceHit((int)BillSpot.Buy, 0)) is not null) bill.Click(BillSpot.Buy);
        r.BillView.PickBuy();
        r.B.OnCallback("onClickBuy", []);
        Assert.That(r.Sent.Count, Is.EqualTo(1));
        r.Later();
        r.BillView.PickBuy();
        Assert.That(r.Sent.Count, Is.EqualTo(1), "nor after it closed");
    }

    /// <summary>While the server says nothing, another offer's bill can be opened and pressed: it buys nothing and says so.</summary>
    [Test, GameData]
    public void WithoutAnAnswerNothingElseIsBought([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Price(0); r.Buy(); r.Later();
        for (int again = 0; again < 3; again++)
        {
            r.Price(1); r.Buy(); r.Market.Run(30); r.Later();
            Assert.That(r.Sent.Select(b => b.PremiumId), Is.EqualTo(new[] { First }), "the first stays the only one");
        }
        Assert.That(r.Notices, Has.Count.EqualTo(3).And.All.EqualTo("s_meratmarket_error_buying"));
        r.Accept();
        Assert.That((r.Sent.Count, r.Purchases.Running, r.Results.Count), Is.EqualTo((1, false, 1)), "the late answer ends it and starts no other");
        r.Accept();
        Assert.That((r.Sent.Count, r.Results.Count), Is.EqualTo((1, 1)), "the same answer once more says nothing");
        r.Price(1); r.Buy();
        Assert.That(r.Sent.Select(b => b.PremiumId), Is.EqualTo(new[] { First, First + 1 }), "now the next can be bought");
    }

    /// <summary>Every refusal of the server: it is told and nothing is sent again.</summary>
    [Test, GameData]
    public void ARefusalIsToldAndNothingIsTriedAgain([Values] bool phone, [Values(0x88, 0x89, 0x90, 0x92, 0x94, 0x95, 0x80, 0x9f, 0xa1, 0xb1, 0xb4, 0xbf, 0x7fff)] int error)
    {
        var r = new Rig(phone);
        r.Price(1); r.Buy(); r.Later();
        r.Refuse(error);
        r.Market.Run(20);
        Assert.That((r.Sent.Count, r.Results.Count, r.Purchases.Running), Is.EqualTo((1, 1, false)));
        Assert.That(r.Results[0], Does.Contain("200"), "with the price that was asked");
    }

    /// <summary>The price changes while the bill is open: the bill's old price is not sent, and neither is the new one.</summary>
    [Test, GameData]
    public void APriceThatChangedUnderTheBillBuysNothing([Values] bool phone, [Values(50, 5000)] long price)
    {
        var r = new Rig(phone);
        r.Price(1);
        r.Goods[1].Price = r.Goods[1].SalePrice = price;
        r.Home();
        Assert.That(r.BillView.Rows[0].Price, Is.EqualTo(200), "the bill still shows what was pressed");
        r.Buy(); r.Later();
        Assert.That((r.Sent.Count, r.Boxes.Count), Is.EqualTo((0, 1)), "and says that the price is another one");
        r.Price(1); r.Buy();
        Assert.That(r.Sent.Select(b => (b.PremiumId, b.Price)), Is.EqualTo(new[] { (First + 1, price) }), "the next bill has the new one");
    }

    /// <summary>An offer sold for merets and for event merets has a button for each, and pays with the one that was pressed.</summary>
    [Test, GameData]
    public void AnOfferInTwoMoneysHasAButtonForEach([Values] bool phone, [Values] bool second)
    {
        var r = new Rig(phone, static g => g[1].Currency = 3);
        Assert.That((r.Row(1).TwoPrices, r.Row(0).TwoPrices), Is.EqualTo((true, false)));
        if (phone)
        {
            r.Market.Tap("offer " + r.Oid(1)); r.Market.Run(0.5);
            r.Market.Tap(second ? "buy 2" : "buy");
        }
        else
        {
            Assert.That((r.Market.Lit(MeratSpot.Buy2, 1), r.Market.Lit(MeratSpot.Buy, 1), r.Market.Lit(MeratSpot.Buy2, 0)), Is.EqualTo((true, true, false)));
            r.Market.PadReachesAll();
            Assert.That(r.Market.Pc.PlaceOf(new((int)MeratSpot.Buy2, 1)).Value.Thing, Is.Not.EqualTo(r.Market.Pc.PlaceOf(new((int)MeratSpot.Buy, 1)).Value.Thing));
            r.Market.Click(second ? MeratSpot.Buy2 : MeratSpot.Buy, 1);
        }
        Assert.That(r.Bills, Is.EqualTo(1));
        r.Buy();
        Assert.That(r.Sent.Select(static b => (b.PremiumId, b.Price, b.PayType)), Is.EqualTo(new[] { (First + 1, 200L, second ? 9 : 3) }));
    }

    /// <summary>The second button is as dead as the first one when the offer is over.</summary>
    [Test, GameData]
    public void TheSecondPriceOfAnOfferThatIsOverIsOffToo()
    {
        var r = new Rig(false, static g => (g[1].Currency, g[1].EndDate) = (3, Now - 10));
        Assert.That((r.Market.Lit(MeratSpot.Buy2, 1), r.Market.Lit(MeratSpot.Buy, 1)), Is.EqualTo((false, false)));
        r.Market.Pc.Press(new PlaceHit((int)MeratSpot.Buy2, 1));
        Assert.That(r.Bills, Is.Zero);
    }

    /// <summary>An offer sold for event merets alone shows its price, on the one button it has, and is paid with them.</summary>
    [Test, GameData]
    public void AnOfferForEventMeretsShowsItsPrice([Values] bool phone, [Values(1, 7, 8)] int type)
    {
        var r = new Rig(phone, g => { g[1].Currency = 2; g[1].Type = type; }, global: type != 1);
        var row = r.Row(1);
        Assert.That((row.TwoPrices, row.PriceType), Is.EqualTo((false, 2)));
        Assert.That(row.SalePrice, Does.Contain("200"));
        r.Price(1);
        r.Buy();
        Assert.That(r.Sent.Select(static b => (b.PremiumId, b.Price, b.PayType)), Is.EqualTo(new[] { (First + 1, 200L, 9) }));
    }

    /// <summary>A newer row in another money leaves nothing of the old price.</summary>
    [Test, GameData]
    public void AnOfferTakesTheMoneyOfItsNewerRow([Values(1, 2, 3)] int from, [Values(1, 2, 3)] int to)
    {
        var r = new Rig(false, g => { g[1].Currency = (byte)from; g[2].Currency = (byte)to; });
        var (row, like) = (r.Row(1), r.Row(2));
        r.Goods[1].Currency = (byte)to; r.Goods[1].Price = r.Goods[1].SalePrice = 300;
        row.Take(MeratMarketRows.Update(new MeratProduct { Kind = 0, Key = new MeratKey(r.Goods[1].Id, 0), Premium = r.Goods[1] }, new MeratRowEnv { Model = r.C.Model, Now = Now }, home: true));
        Assert.That((row.SalePrice, row.PriceType, row.SalePrice2, row.PriceType2), Is.EqualTo((like.SalePrice, like.PriceType, like.SalePrice2, like.PriceType2)));
        // a row that says nothing of the price leaves it
        row.Take(new Dictionary<string, object> { ["isNew"] = true });
        Assert.That((row.SalePrice, row.SalePrice2), Is.EqualTo((like.SalePrice, like.SalePrice2)));
    }

    /// <summary>A shop tile and a line of the basket have one price: that of the bill they open.</summary>
    [Test, GameData]
    public void ATileOfAnOfferInTwoMoneysShowsThePriceOfItsBill([Values] bool phone)
    {
        string Line(byte money)
        {
            var r = new Rig(phone);
            var p = Rig.Product(500, 100); p.Currency = money;
            r.Held.AddBasketLine(new MeratBasketEntry { Product = new MeratProduct { Key = new MeratKey(500, 0), Premium = p }, Currency = 1 });
            r.View.PickTab(MeratMarketView.Basket); r.Market.Run(0.5);
            var row = r.View.Page.At(0);
            Assert.That(row.TwoPrices, Is.False);
            return row.SalePrice;
        }
        Assert.That(Line(3), Is.EqualTo(Line(1)).And.Contains("100"));
    }

    /// <summary>The price changes under a held mouse or finger: the press does nothing.</summary>
    [Test, GameData]
    public void APriceThatChangesUnderTheFingerOpensNothing([Values] bool phone)
    {
        var r = new Rig(phone);
        if (phone)
        {
            r.Market.TapFirst("offer ");
            r.Market.Run(0.5);
            var page = (PhoneMeratMarketWindow)r.Market.Page;
            var b = r.Market.Part("buy").Box;
            page.MouseDown(b.X + b.W / 2.0, b.Y + b.H / 2.0);
            r.Goods[0].Price = r.Goods[0].SalePrice = 5000;
            r.Home();
            page.MouseUp(b.X + b.W / 2.0, b.Y + b.H / 2.0, false);
        }
        else
        {
            var p = r.Market.Pc.PlaceOf(new PlaceHit((int)MeratSpot.Buy, 0)).Value;
            r.Market.Pc.MouseDown(p.X + 5, p.Y + 5);
            r.Goods[0].Price = r.Goods[0].SalePrice = 5000;
            r.Home();
            r.Market.Pc.MouseUp(p.X + 5, p.Y + 5, false);
        }
        Assert.That(r.Bills, Is.Zero);
        r.Later();
        if (phone) r.Market.Tap("buy"); else r.Market.Click(MeratSpot.Buy);
        Assert.That(r.BillView.Rows[0].Price, Is.EqualTo(5000));
    }

    public enum Under { Nothing, Price, Money, Offer }

    /// <summary>The price, its money or the whole offer changes under a held mouse: the press does nothing. The same offer sent again is the same.</summary>
    [Test, GameData]
    public void WhatChangesUnderTheMouseOpensNothing([Values] Under what)
    {
        var r = new Rig(false);
        r.Market.HoldWhile(null, MeratSpot.Buy, 0, () =>
        {
            if (what == Under.Price) r.Goods[0].SalePrice = 5000;
            if (what == Under.Money) r.Goods[0].Currency = 2;
            if (what == Under.Offer) r.Goods[0] = Rig.Product(First + 50, r.Goods[0].SalePrice);
            r.Home();
        });
        Assert.That(r.Bills, Is.EqualTo(what == Under.Nothing ? 1 : 0));
    }

    /// <summary>A draw is paid too: its price does not change under the finger either.</summary>
    [Test, GameData]
    public void ADrawWhosePriceChangesUnderTheFingerIsNotDrawn([Values] bool phone, [Values] bool changed)
    {
        if (!DataSets.HoldsKmsData) Assert.Ignore("this version has no draw");
        var r = new Rig(phone, static g => g[0].Type = 7);
        if (phone) { r.Market.Tap("offer " + r.Oid(0)); r.Market.Run(0.5); }
        r.Asked.Clear();
        r.Market.HoldWhile("draw", MeratSpot.Luck, 0, () => { if (changed) r.Goods[0].Price = r.Goods[0].SalePrice = 5000; r.Home(); });
        r.Market.Run(0.5);
        Assert.That(r.Asked.Count, Is.EqualTo(changed ? 0 : 1));
    }

    /// <summary>A bill whose goods cannot be given has no page for a gift, also when it takes the place of one that had.</summary>
    [Test, GameData]
    public void ABillWithoutGiftsNeverTurnsIntoOne([Values] bool phone, [Values] bool offered)
    {
        var r = new Rig(phone);
        if (offered) r.Goods[1].Giftable = 0; else r.C.Feature = static f => f != 0x45;
        r.Home();
        r.Price(1);
        Assert.That((r.B.Param.Gift, r.BillView.CanGift), Is.EqualTo((false, false)));
        r.BillView.Resume((true, "Friend", "hello"));
        Assert.That(r.BillView.Gifting, Is.False);
    }

    public enum Case { Poor, FullBag, Ended, BoughtOut }

    /// <summary>What stops a purchase before it is sent, both when the price is pressed and when it comes up under the open bill.</summary>
    [Test, GameData]
    public void WhatCannotBeBoughtIsToldAndNotSent([Values] bool phone, [Values] Case what)
    {
        var r = new Rig(phone);
        r.Price(1);
        Make(r, what);
        r.Buy(); r.Later();
        Assert.That(r.Sent, Is.Empty);
        Assert.That(r.Notices.Count + r.Boxes.Count, Is.EqualTo(1), "told once: " + string.Join(" / ", r.Notices.Concat(r.Boxes)));
        Assert.That(r.Purchases.Running, Is.False);
    }

    static void Make(Rig r, Case what)
    {
        switch (what)
        {
            case Case.Poor: r.Merets = 199; break;
            case Case.FullBag: r.Free = 0; break;
            case Case.Ended: r.Goods[1].EndDate = Now - 1; r.Home(); break;
            case Case.BoughtOut: (r.Goods[1].BuyLimit, r.Goods[1].BuyLimitMax, r.Goods[1].BuyCount) = (1, 1, 1); r.Home(); break;
        }
    }

    [Test, GameData]
    public void AnOfferThatIsOverHasNoLitPrice([Values] bool phone, [Values(Case.Ended, Case.BoughtOut)] Case what)
    {
        var r = new Rig(phone);
        Make(r, what);
        if (phone)
        {
            r.Market.TapFirst("offer " + MeratMarketRows.Key(new MeratKey(First + 1, 0)));
            Assert.That(r.Market.Part("buy").Why, Is.Not.Null.And.Not.Empty, "it says why");
            r.Market.Tap("buy");
        }
        else if (r.Market.Pc.PlaceOf(new PlaceHit((int)MeratSpot.Buy, 1)) is not null) r.Market.Click(MeratSpot.Buy, 1);
        Assert.That((r.Bills, r.Sent.Count), Is.EqualTo((0, 0)));
    }

    /// <summary>The line is cut: before the purchase goes out, and between it and its answer.</summary>
    [Test, GameData]
    public void ACutLineBuysNothingTwice([Values] bool phone)
    {
        var r = new Rig(phone) { Linked = false };
        r.Price(0); r.Buy(); r.Later();
        Assert.That((r.Sent.Count, r.Purchases.Running, r.Notices.Count), Is.EqualTo((0, false, 1)), "it is told, and nothing waits to go out later");
        r.Linked = true;
        r.Later();
        Assert.That(r.Sent, Is.Empty);
        r.Price(0); r.Buy(); r.Later();
        r.Purchases.Cancel();
        Assert.That((r.Sent.Count, r.Purchases.Running), Is.EqualTo((1, false)));
        r.Accept();
        Assert.That((r.Sent.Count, r.Results.Count), Is.EqualTo((1, 0)));
    }

    /// <summary>The window takes its other form while the bill is open, and while the server has not answered: nothing is bought by it, the
    /// sums stay, and what is out stays the only purchase.</summary>
    [Test, GameData]
    public void AnotherFormOfTheWindowBuysNothing([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Price(1);
        string sums = r.BillView.Fees;
        r.Phone = !phone;
        r.Bill.Switch(!phone);
        r.Market.Switch(!phone, r.C.ShowAgain);
        Assert.That((r.BillView.Fees, r.B.Total), Is.EqualTo((sums, 200L)), "not summed twice");
        Assert.That(r.Sent, Is.Empty);
        r.Buy(); r.Later();
        Assert.That(r.Sent.Select(b => (b.PremiumId, b.Price)), Is.EqualTo(new[] { (First + 1, 200L) }));
        r.Phone = phone;
        r.Market.Switch(phone, r.C.ShowAgain);
        r.Home();
        r.Price(0); r.Buy(); r.Later();
        Assert.That((r.Sent.Count, r.Notices.LastOrDefault()), Is.EqualTo((1, "s_meratmarket_error_buying")), "the first one is still out");
    }

    /// <summary>The bill is laid out again while a gift is written: it stands on the same page with the same texts, and gives to that name.</summary>
    [Test, GameData]
    public void AGiftInWritingOutlivesAnotherForm([Values] bool phone, [Values] bool to)
    {
        var r = new Rig(phone);
        r.Price(1);
        r.Bill.Run(0.7);
        r.BillView.PickGift();
        r.Bill.Run(0.5);
        r.BillView.Of(BillField.Name).text = "Friend";
        r.BillView.Of(BillField.Message).text = "for you";
        string sums = r.BillView.Fees;
        var was = r.BillView.Written;
        r.Phone = to;
        r.Bill.Switch(to);
        r.BillView.Resume(was);
        Assert.That((r.BillView.Gifting, r.BillView.Name, r.BillView.Message, r.BillView.Fees), Is.EqualTo((true, "Friend", "for you", sums)));
        Assert.That(r.BillView.Waits, Is.True, "its buttons wait as a new bill's do");
        r.Bill.Run(0.7);
        if (to) r.Bill.Tap("give"); else r.Bill.Click(BillSpot.Give);
        r.Say(0);
        Assert.That(r.Sent.Select(b => (b.PremiumId, b.Price, b.Gift, b.Receiver, b.Message)), Is.EqualTo(new[] { (First + 1, 200L, 1, "Friend", "for you") }));
    }

    /// <summary>The page for oneself stays the page for oneself.</summary>
    [Test, GameData]
    public void ABillOfOnesOwnStaysOne([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Price(1);
        var was = r.BillView.Written;
        r.Bill.Switch(phone);
        r.BillView.Resume(was);
        Assert.That(r.BillView.Gifting, Is.False);
        r.Buy();
        Assert.That(r.Sent.Select(b => (b.PremiumId, b.Price, b.Gift)), Is.EqualTo(new[] { (First + 1, 200L, 0) }));
    }

    /// <summary>The question about a home package stands after its bill is gone: its yes pays once, and never another price than the bill had.</summary>
    [Test, GameData]
    public void TheQuestionOfAHomePackagePaysOnceForThePriceItHad([Values] bool phone, [Values] bool changed)
    {
        var items = ProgressData.Of.Model(50).Tables.Items;
        int package = ProgressData.Of.Model(50).Tables.ItemNameIds().Order().FirstOrDefault(i => items.Get(i)?.FunctionName == "UGCMapPackage");
        if (package == 0) Assert.Ignore("no home packages in this data");
        var r = new Rig(phone, g => g[1].ItemId = package);
        r.Price(1);
        r.B.HasNoHome = static () => true;
        r.Buy();
        Assert.That((r.Sent.Count, r.Boxes.Count), Is.EqualTo((0, 1)), "it asks first");
        if (changed) { r.Goods[1].Price = r.Goods[1].SalePrice = 5000; r.Home(); }
        var asked = r.Asks;
        asked.Callback(0, asked); asked.Callback(0, asked);
        r.Later();
        Assert.That(r.Sent.Select(static b => (b.PremiumId, b.Price)), Is.EqualTo(changed ? [] : new[] { (First + 1, 200L) }));
    }

    // ---- gifts

    [Test, GameData]
    public void AGiftGoesOnceAfterItsQuestion([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Price(2);
        r.Give("Friend", "<b>for you</b>");
        Assert.That((r.Sent.Count, r.Boxes.Count), Is.EqualTo((0, 1)), "it asks first");
        r.Say(0); r.Say(0);
        Assert.That(r.Sent.Select(b => (b.PremiumId, b.Price, b.Gift, b.Receiver, b.Message)), Is.EqualTo(new[] { (First + 2, 300L, 1, "Friend", "<b>for you</b>") }));
        r.Later();
        r.BillView.PickGive();
        Assert.That(r.Sent.Count, Is.EqualTo(1));
    }

    [Test, GameData]
    public void NoAnswerOrANoGivesNothing([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Price(0);
        r.Give("Friend");
        r.Say(1);
        r.Later();
        Assert.That((r.Sent.Count, r.B.IsClosed), Is.EqualTo((0, false)), "the bill waits for another name");
        r.Give("Other");
        r.B.Close();
        r.Say(0);
        Assert.That(r.Sent, Is.Empty, "a yes to the question of a bill that was closed");
    }

    /// <summary>Without a name, to oneself, to somebody who is blocked: told, and nothing goes out.</summary>
    [Test, GameData]
    public void AWrongNameGetsNothing([Values] bool phone, [Values("", "Me", "ME", "Blocked")] string name)
    {
        var r = new Rig(phone);
        r.Price(0);
        if (name.Length == 0 && phone)
        {
            r.Bill.Run(0.7); r.Bill.Tap("gift"); r.Bill.Run(0.7);
            if (r.Bill.Part("give").Why == null) r.Bill.Tap("give");
            else r.BillView.PickGive();
        }
        else r.Give(name);
        r.Later();
        Assert.That((r.Sent.Count, r.Boxes.Count, r.B.IsClosed), Is.EqualTo((0, 1, false)), string.Join(" / ", r.Boxes));
    }

    /// <summary>What only the server knows of a gift - nobody has that name, the mailbox is full - is told once and nothing is sent again.</summary>
    [Test, GameData]
    public void ARefusedGiftIsToldOnce([Values] bool phone, [Values(0x81, 0x82, 0x83, 0x84, 0x85, 0x8a, 0x8b, 0x8c, 0x96, 0x97, 0x98, 0xa0)] int error)
    {
        var r = new Rig(phone);
        r.Price(1); r.Give("Nobody"); r.Say(0); r.Later();
        r.Refuse(error);
        r.Market.Run(5);
        Assert.That((r.Sent.Count, r.Results.Count, r.Purchases.Running), Is.EqualTo((1, 1, false)));
    }

    [Test, GameData]
    public void AGiftWhosePriceChangedIsNotSent([Values] bool phone, [Values] bool asked)
    {
        var r = new Rig(phone);
        r.Price(1);
        void Change() { r.Goods[1].Price = r.Goods[1].SalePrice = 5000; r.Home(); }
        if (!asked) Change();
        r.Give("Friend");
        if (asked) Change();
        r.Say(0); r.Later();
        Assert.That((r.Sent.Count, r.Boxes.Count), Is.EqualTo((0, 2)));
    }

    // ---- the basket

    static void Fill(Rig r, params int[] goods)
    {
        foreach (int i in goods) r.Held.AddBasketLine(new MeratBasketEntry { Product = r.Held.All.FirstOrDefault(p => p.Key.PremiumId == First + i) ?? r.Held.Premium.First(p => p.Key.PremiumId == First + i), Currency = 1 });
        r.View.PickTab(MeratMarketView.Basket);
        r.Market.Run(0.5);
    }

    /// <summary>The ticked lines go out one after another, each only after the answer to the one before; what the server refuses stays in the
    /// basket.</summary>
    [Test, GameData]
    public void TheBasketBuysOneLineAfterAnother([Values] bool phone)
    {
        var r = new Rig(phone);
        if (r.View.TabOf(MeratMarketView.Basket) == null) Assert.Ignore("this version has no basket");
        Fill(r, 0, 1, 2);
        r.View.PickTickAll();
        r.View.PickBuyTicked();
        Assert.That(r.Bills, Is.EqualTo(1), $"tab {r.View.Tab}, {r.View.Page.Rows.Count} lines of {r.Held.Basket.Count}: " + string.Join(" / ", r.Notices.Concat(r.Boxes)));
        Assert.That(r.BillView.Rows.Select(x => x.Price), Is.EqualTo(new long[] { 100, 200, 300 }));
        r.Buy(); r.Later();
        Assert.That(r.Sent.Select(b => (b.PremiumId, b.Index, b.Total)), Is.EqualTo(new[] { (First, 0, 3) }), "one is out");
        var first = r.Sent[0];
        r.Accept();
        Assert.That(r.Sent.Count, Is.EqualTo(2));
        r.Accept(first);
        Assert.That(r.Sent.Count, Is.EqualTo(2), "the first one's answer once more sends nothing");
        r.Refuse(0x88);
        r.Accept();
        Assert.That((r.Sent.Count, r.Purchases.Running, r.Results.Count), Is.EqualTo((3, false, 1)));
        Assert.That(r.Held.Basket.Select(l => l.Product.Key.PremiumId), Is.EqualTo(new[] { First + 1 }), "the refused one is left");
        Assert.That(r.View.PageOf(MeratMarketView.Basket).Rows.Count, Is.EqualTo(1), "and shows");
    }

    /// <summary>The market closes in the middle of a basket: what was sent was sent, nothing follows it.</summary>
    [Test, GameData]
    public void ClosingTheMarketSendsNoFurtherLine([Values] bool phone)
    {
        var r = new Rig(phone);
        if (r.View.TabOf(MeratMarketView.Basket) == null) Assert.Ignore("this version has no basket");
        Fill(r, 0, 1, 2);
        r.View.PickTickAll();
        r.View.PickBuyTicked();
        r.Buy(); r.Later();
        r.Purchases.MarketClosed();
        r.Accept();
        Assert.That((r.Sent.Count, r.Purchases.Running), Is.EqualTo((1, false)));
    }

    // ---- the windows themselves

    static readonly int[] tabs = [MeratMarketView.Home, MeratMarketView.Designers, MeratMarketView.Own, MeratMarketView.Saved, MeratMarketView.Basket, MeratMarketView.Sets];

    [Test, GameData]
    public void EveryPageFitsAPhone([Range(0, 2)] int screen, [Values(1, 1.5)] double text)
    {
        var r = new Rig(true, null, BoardHand.Screens[screen], text);
        foreach (int tab in tabs)
        {
            if (r.View.TabOf(tab) == null) continue;
            r.View.PickTab(tab); r.Market.Run(0.5);
            if (tab == MeratMarketView.Basket) Fill(r, 0, 1, 2);
            r.Market.PartsFit($"tab {tab}");
        }
        r.View.PickTab(MeratMarketView.Home); r.Market.Run(0.5);
        r.Price(1);
        r.Market.PartsFit("an offer");
        r.Bill.PartsFit("the bill");
        r.Bill.Run(0.7); r.Bill.Tap("gift"); r.Bill.Run(0.5);
        r.Bill.PartsFit("the gift");
    }

    [Test, GameData]
    public void APadReachesAllOfThem()
    {
        var r = new Rig(false);
        foreach (int tab in tabs)
        {
            if (r.View.TabOf(tab) == null) continue;
            r.View.PickTab(tab); r.Market.Run(0.5);
            if (tab == MeratMarketView.Basket) Fill(r, 0, 1, 2);
            r.Market.PadReachesAll();
        }
        r.View.PickTab(MeratMarketView.Home); r.Market.Run(0.5);
        r.Price(1);
        r.Bill.PadReachesAll();
        r.Bill.Run(0.7); r.Bill.Click(BillSpot.Gift); r.Bill.Run(0.5);
        r.Bill.PadReachesAll();
    }

    [Test, GameData]
    public void NothingRunsAtRest([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Market.RestsForNothing();
        r.Price(1);
        r.Bill.RestsForNothing();
    }
}
