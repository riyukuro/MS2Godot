using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Maple2.PacketLib.Tools;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Shop;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The Korean cash shop as the engine draws it and on a phone's pages: a press is at most one purchase, for the price that shows.</summary>
[DataFixture, NonParallelizable]
public class CashShopWindowTests
{
    const long Now = 1_800_000_000;
    static readonly int[] items = [11300001, 11300002, 11300003, 11300004];

    sealed class Rig
    {
        public readonly CashMarketState State = new();
        public readonly CashShopDialogController C;
        public readonly List<IOutPacket> Sent = new();
        public readonly List<string> Boxes = new();
        public readonly int[] Prices = [100, 200, 300, 400];
        public readonly bool[] Gone = new bool[4];
        public MessageBoxData Asks;
        public MarketBillDialogController B;
        public ProgressHand Shop, Bill;
        public int Bills;
        readonly UiModel model = ProgressData.Of.Model(50);
        readonly bool phone;

        public Rig(bool phone, PhoneScreen? screen = null, double text = 1, int region = 0)
        {
            this.phone = phone;
            State.Region = () => region;
            C = new CashShopDialogController(State)
            {
                Send = Sent.Add, ShowBoxId = id => Boxes.Add(id.ToString("x")), ShowBox = b => { Asks = b; Boxes.Add(b.Msg); }, TextId = static id => "t" + id.ToString("x"), TextKey = static k => k,
                ServerTime = static () => Now, Region = () => region,
                OpenMarketBill = p =>
                {
                    if (B is { IsClosed: false }) return;
                    Bills++;
                    var c = B = new MarketBillDialogController
                    {
                        Text = static k => k, TextId = static _ => "{0}", PriceText = static (_, n) => n.ToString(), CurrencyName = static _ => "cash", PlayerName = static () => "Me",
                        ShowBox = b => { Asks = b; Boxes.Add(b.Msg); },
                    };
                    c.SetParam(p);
                    Bill = null;
                    Bill = new ProgressHand(c, model, phone, () => { var h = new MarketBillWindowHost(c); return (h, h.Window); },
                        kit => { var page = new PhoneMarketBillWindow(kit); return (page, new PhoneMarketBillHost(c, page)); }, screen, text);
                },
            };
            Shop = new ProgressHand(C, model, phone, () => { var h = new CashShopWindowHost(C); return (h, h.Window); },
                kit => { var p = new PhoneCashShopWindow(kit); return (p, new PhoneCashShopHost(C, p)); }, screen, text);
            Cash(10_000);
            Goods();
            Sent.Clear();
        }

        static CashPacket Packet(CashPacketKind kind, IReadOnlyList<CashSaleProduct> sale = null, int[] bought = null, int cash = 0, int code = 1) =>
            new(kind, 0, code, cash, 0, false, 0, "", sale ?? [], [], bought ?? []);

        public void Cash(int amount) { State.Apply(Packet(CashPacketKind.Balance, cash: amount)); Later(); }
        /// <summary>The server's list of what is on sale.</summary>
        public void Goods()
        {
            State.Apply(Packet(CashPacketKind.SaleList, items.Select((item, i) =>
                new CashSaleProduct(100 + i, Prices[i], new CashProductData(100 + i, "", item, 1, Prices[i], Prices[i], 0, 1, 1, i, 1, 1, 0, 0, 0, 0, (byte)(Gone[i] ? 3 : 0), 1, Gone[i] ? 1 : 0))).ToList()));
            Later();
        }
        public void Bought(params int[] ids) { State.Apply(Packet(CashPacketKind.BuyResult, bought: ids)); Later(); }
        public void Refused() { State.Apply(Packet(CashPacketKind.BuyResult, code: 4321)); Later(); }
        public void Later() { Shop.Run(0.5); Bill?.Run(0.5); }

        public void Price(int i)
        {
            if (!phone) { Shop.Click(CashSpot.Buy, i + 1); return; }
            Shop.Tap("product " + (100 + i));
            Shop.Run(0.5);
            Shop.Tap("buy");
        }
        public void Buy() { Bill.Run(0.7); if (phone) Bill.Tap("buy"); else Bill.Click(BillSpot.Buy); }
        public MarketBillView BillView => phone ? ((PhoneMarketBillWindow)Bill.Page).View : ((MarketBillWindow)Bill.Pc).View;
        public CashShopView View => C.Native;
        public string[] Out => Sent.Select(static p => { var w = new ByteWriter(); p.Write(w); return Convert.ToHexString(w.Buffer, 0, w.Length); }).ToArray();
        public static string BuyOf(int i) { var w = new ByteWriter(); CashRequest.Buy(100 + i, 1).Write(w); return Convert.ToHexString(w.Buffer, 0, w.Length); }
        public static string GiftOf(int i, string name, string message) { var w = new ByteWriter(); CashRequest.Gift(100 + i, 1, name, message).Write(w); return Convert.ToHexString(w.Buffer, 0, w.Length); }
    }

    [Test, GameData]
    public void APressBuysOnce([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Price(1);
        Assert.That((r.Bills, r.Sent.Count), Is.EqualTo((1, 0)), "the price opens the bill and buys nothing");
        Assert.That(r.BillView.Rows.Select(x => (x.SerialId, x.Price)), Is.EqualTo(new[] { (101, 200L) }));
        r.Buy();
        r.BillView.PickBuy();
        Assert.That(r.Out, Is.EqualTo(new[] { Rig.BuyOf(1) }));
        r.Later();
        Assert.That(r.B.IsClosed, Is.True);
        Assert.That(r.Boxes, Is.Empty);
        r.Price(0); r.Buy(); r.Later();
        Assert.That(r.Sent.Count, Is.EqualTo(1), "while the server says nothing, nothing else is bought");
        Assert.That(r.Boxes, Is.EqualTo(new[] { "s_meratmarket_error_buying" }), "and the press is answered");
        r.Bought(101);
        Assert.That(r.Sent.Count, Is.EqualTo(1), "nor does the answer start it");
        r.Price(0); r.Buy();
        Assert.That(r.Out, Is.EqualTo(new[] { Rig.BuyOf(1), Rig.BuyOf(0) }));
    }

    /// <summary>The request names no price: what changed since the bill was opened is told and not bought.</summary>
    [Test, GameData]
    public void APriceThatChangedUnderTheBillBuysNothing([Values] bool phone, [Values(50, 5000)] int price, [Values] bool gift)
    {
        var r = new Rig(phone);
        r.Price(1);
        r.Prices[1] = price;
        r.Goods();
        if (!gift) r.Buy();
        else r.B.Param.GiftBuy(r.B.Param, new Dictionary<int, long> { [0] = 200 }, "Friend", "");
        r.Later();
        Assert.That((r.Sent.Count, r.Boxes.LastOrDefault()), Is.EqualTo((0, "s_meratmarket_error_result_buy_change_price")));
    }

    [Test, GameData]
    public void AGiftGoesOnceAndForItsPrice([Values] bool phone, [Values] bool changed)
    {
        var r = new Rig(phone);
        r.Price(2);
        r.Bill.Run(0.7);
        if (phone) r.Bill.Tap("gift"); else r.Bill.Click(BillSpot.Gift);
        r.Bill.Run(0.5);
        r.BillView.Of(BillField.Name).text = "Friend";
        r.Bill.Run(0.5);
        if (phone) r.Bill.Tap("give"); else r.Bill.Click(BillSpot.Give);
        Assert.That(r.Sent, Is.Empty, "it asks first");
        if (changed) { r.Prices[2] = 900; r.Goods(); }
        var asks = r.Asks;
        asks.Callback(0, asks); asks.Callback(0, asks);
        Assert.That(r.Out, Is.EqualTo(changed ? Array.Empty<string>() : new[] { Rig.GiftOf(2, "Friend", "") }));
    }

    [Test, GameData]
    public void TooLittleCashAsksAndSendsNothing([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Price(3);
        r.Cash(399);
        r.Buy(); r.Later();
        Assert.That((r.Sent.Count, r.Boxes.Count), Is.EqualTo((0, 1)));
        r.Price(3);
        Assert.That((r.Bills, r.Sent.Count), Is.EqualTo((1, 0)), "nor is its bill opened again");
    }

    [Test, GameData]
    public void WhatIsSoldOutHasNoPrice([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Gone[1] = true;
        r.Goods();
        if (phone)
        {
            r.Shop.Tap("product 101");
            Assert.That(r.Shop.Part("buy").Why, Is.Not.Null.And.Not.Empty);
            r.Shop.Tap("buy");
        }
        else Assert.That(r.Shop.Pc.PlaceOf(new PlaceHit((int)CashSpot.Buy, 2)), Is.Null);
        r.View.PickBuy(r.View.At(2));
        Assert.That(r.Bills, Is.Zero);
    }

    /// <summary>The ticked rows of the basket go one after another; one whose price changes in the middle, or a refusal, ends it.</summary>
    [Test, GameData]
    public void TheBasketBuysOneAfterAnother([Values] bool phone, [Values(0, 1, 2)] int trouble)
    {
        var r = new Rig(phone);
        foreach (int i in new[] { 0, 1, 2 }) r.State.Basket.Add(100 + i);
        r.C.RefreshBasket();
        r.View.PickTab(true);
        r.Later();
        if (!r.View.AllTicked) r.View.PickAll();
        r.View.PickBuyTicked();
        Assert.That(r.BillView.Rows.Select(x => x.Price), Is.EqualTo(new long[] { 100, 200, 300 }));
        r.Buy(); r.Later();
        Assert.That(r.Sent.Count, Is.EqualTo(1), "one is out");
        if (trouble == 1) { r.Prices[1] = 5000; r.Goods(); }
        if (trouble == 2) r.Refused(); else r.Bought(100);
        if (trouble == 0) { r.Bought(101); r.Bought(102); }
        Assert.That(r.Out, Is.EqualTo(trouble == 0 ? new[] { Rig.BuyOf(0), Rig.BuyOf(1), Rig.BuyOf(2) } : new[] { Rig.BuyOf(0) }));
    }

    /// <summary>The window is laid out again with some of the basket ticked: the basket still shows, with the same ticks.</summary>
    [Test, GameData]
    public void TheBasketOutlivesAnotherForm([Values] bool phone, [Values] bool to)
    {
        var r = new Rig(phone);
        foreach (int i in new[] { 0, 1, 2 }) r.State.Basket.Add(100 + i);
        r.C.RefreshBasket();
        r.View.PickTab(true);
        r.Later();
        foreach (int i in new[] { 0, 2 }) if (!r.View.IsTicked(r.View.Basket[i])) r.View.PickTick(r.View.Basket[i]);
        if (r.View.IsTicked(r.View.Basket[1])) r.View.PickTick(r.View.Basket[1]);
        var was = r.View;
        r.Shop.Switch(to);
        r.View.Resume(was);
        Assert.That(r.View, Is.Not.SameAs(was));
        Assert.That((r.View.BasketShown, r.View.Basket.Count), Is.EqualTo((true, 3)));
        Assert.That(r.View.Basket.Where(r.View.IsTicked).Select(static x => x.Id), Is.EquivalentTo(new[] { was.Basket[0].Id, was.Basket[2].Id }));
    }

    /// <summary>A product of the basket that is gone meanwhile has a dead price there too.</summary>
    [Test, GameData]
    public void WhatIsGoneFromTheBasketHasADeadPrice()
    {
        var r = new Rig(false);
        r.State.Basket.Add(100); r.State.Basket.Add(101);
        r.C.RefreshBasket();
        r.View.PickTab(true);
        r.Gone[1] = true;
        r.Goods(); r.C.RefreshBasket(); r.Later();
        int gone = r.View.Basket.ToList().FindIndex(static x => x.Id == 101);
        Assert.That(gone, Is.GreaterThanOrEqualTo(0));
        Assert.That((r.Shop.Lit(CashSpot.Buy, gone), r.Shop.Lit(CashSpot.Buy, 1 - gone)), Is.EqualTo((false, true)));
    }

    [Test, GameData]
    public void ClosingItBuysNothingMore([Values] bool phone)
    {
        var r = new Rig(phone);
        foreach (int i in new[] { 0, 1 }) r.State.Basket.Add(100 + i);
        r.C.RefreshBasket();
        r.View.PickTab(true); r.Later();
        if (!r.View.AllTicked) r.View.PickAll();
        r.View.PickBuyTicked();
        r.Buy(); r.Later();
        r.C.Close();
        r.Bought(100);
        Assert.That(r.Sent.Count, Is.EqualTo(1));
    }

    [Test, GameData]
    public void EveryPageFitsAPhone([Range(0, 2)] int screen, [Values(1, 1.5)] double text)
    {
        var r = new Rig(true, BoardHand.Screens[screen], text);
        r.Shop.PartsFit("home");
        r.Shop.Tap("product 101");
        r.Shop.PartsFit("a product");
        r.State.Basket.Add(100);
        r.C.RefreshBasket();
        foreach (string tab in new[] { "tab basket", "tab storage" }) { r.Shop.Tap(tab); r.Shop.PartsFit(tab); }
    }

    [Test, GameData]
    public void APadReachesAll()
    {
        var r = new Rig(false);
        r.Shop.PadReachesAll();
        r.State.Basket.Add(100); r.State.Basket.Add(101);
        r.C.RefreshBasket();
        r.View.PickTab(true); r.Later();
        r.Shop.PadReachesAll();
    }

    /// <summary>The Korean version sold no more cash; the global one has the button on, and it says that the shop is closed.</summary>
    [Test, GameData]
    public void TheButtonForMoreCashIsOnInTheGlobalVersionAlone([Values] bool phone, [Values(0, 1)] int region)
    {
        var r = new Rig(phone, region: region);
        if (phone)
        {
            if (region == 0) Assert.That(r.Shop.Page.Bar.Find("cash")?.Tap, Is.Null);
            else r.Shop.Tap("cash");
        }
        else r.Shop.Click(CashSpot.Charge);
        Assert.That(r.Boxes, Is.EqualTo(region == 0 ? [] : new[] { CashShopDialogController.ClosedBoxStringId.ToString("x") }));
        Assert.That(r.Sent, Is.Empty);
    }

    [Test, GameData]
    public void AnEmptyStorageSaysSo()
    {
        var r = new Rig(true);
        r.Shop.Tap("tab storage");
        r.Shop.Run(0.5);
        Assert.That(r.Shop.Has("empty"), Is.True);
        r.Shop.PartsFit("the empty storage");
    }

    [Test, GameData]
    public void NothingRunsAtRest([Values] bool phone) => new Rig(phone).Shop.RestsForNothing();
}
