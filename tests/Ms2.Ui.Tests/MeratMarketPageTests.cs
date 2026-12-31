using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Shop;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The pages of the Meret Market as the engine draws them, over the market's real controller: what each shows, what its buttons
/// ask the server for, and that all of it finds its room on a phone.</summary>
[DataFixture, NonParallelizable]
public class MeratMarketPageTests
{
    const int Item = 11300001;

    static MeratProduct Offer(int id, Action<MeratPremiumProduct> set = null)
    {
        var m = MeratBuyWindowTests.Rig.Product(id, 100 + id);
        set?.Invoke(m);
        return new MeratProduct { Kind = 0, Key = new MeratKey(id, 0), Premium = m };
    }

    internal static MeratProduct Design(long id, string name, byte state = 1) => new()
    {
        Kind = 1, Key = new MeratKey(0, id),
        Ugc = new MeratUgcProduct
        {
            Uid = id, ItemId = Item, Price = 150, SalesCount = 7, State = state, Title = "tag", Description = "A shirt of my own.", SellerName = "Maker", Gender = 2, CreationTime = 1_700_000_000 + id,
            SaleEnd = 1_900_000_000, User = new MeratUgcUser(0, 77, 78, "", "Maker"), Look = new UgcLook { Uid = id, ItemName = name, Flag30 = 1, Url = "item/" + id },
        },
    };

    /// <summary>A shop with a hundred offers of which the server sent the first ninety, five pages of eighteen.</summary>
    static MeratBuyWindowTests.Rig Shop(bool phone, Func<int, MeratProduct> offer = null, int tab = MeratMarketView.Blue, PhoneScreen? screen = null, double text = 1)
    {
        var r = new MeratBuyWindowTests.Rig(phone, null, screen, text);
        if (r.View.TabOf(tab) is not { Visible: true }) Assert.Ignore("this version has no such shop");
        r.View.PickTab(tab); r.Market.Run(0.5);
        if (tab is MeratMarketView.Blue or MeratMarketView.Designers) PickList(r);
        r.Market.Run(0.1);   // the question goes out with the next frame, and an answer without one is not shown
        Answer(r, 1, offer);
        r.Asked.Clear();
        return r;
    }

    /// <summary>The first category that is a list of its own: the ones before it show what the market picked and ask nothing.</summary>
    static void PickList(MeratBuyWindowTests.Rig r)
    {
        var all = r.View.Page.Categories;
        int at = Enumerable.Range(0, all.Count).First(i => i != r.View.Page.Category && !MeratMarketDialogController.IsShopCategory(all[i].Id));
        r.View.PickCategory(at);
    }

    static void Answer(MeratBuyWindowTests.Rig r, int page, Func<int, MeratProduct> offer = null)
    {
        var b = new MeretMarketBrowse { Mode = 0x1b, Page = page, Total = 100, Count = 90, PerPage = 18 };
        for (int i = 0; i < 90; i++) b.Products.Add(offer?.Invoke(i) ?? Offer(1000 + i));
        r.Held.Apply(b);
        r.Market.Run(0.5);
    }

    /// <summary>The right button turns the figure, and a finger as that one; the left button does nothing on it.</summary>
    [Test, GameData]
    public void TheFigureTurnsWithTheRightButtonAndWithAFinger([Values] bool phone)
    {
        var r = Shop(phone);
        if (phone) { r.Market.Tap("offer " + r.View.Page.At(0).Oid); r.Market.Run(1); }
        var asWas = r.C.Avatar.Angle;
        if (phone)
        {
            var b = r.Market.Part("figure").Box;
            double x = b.X + b.W / 2.0, y = b.Y + b.H / 2.0;
            r.Market.Page.MouseDown(x, y);
            for (int i = 1; i <= 5; i++) { r.Market.Page.MouseMove(x + b.W / 20.0 * i, y); r.Market.Run(0.05); }
            Assert.That(r.C.Avatar.Angle, Is.Not.EqualTo(asWas), "the finger turns it");
            r.Market.Page.MouseUp(x + b.W / 4.0, y, false);
            r.Market.Run(0.1);
        }
        else
        {
            var w = r.Market.Pc;
            var p = w.PlaceOf(new((int)MeratSpot.Turn, 0)).Value;
            double x = p.X + p.Width / 2, y = p.Y + p.Height / 2;
            w.MouseMove(x, y);
            w.MouseDown(x, y); w.MouseMove(x + 100, y); w.MouseUp(x + 100, y, false);
            Assert.That(r.C.Avatar.Angle, Is.EqualTo(asWas), "the left button leaves it");
            var as100 = new AvatarControl(new AvatarRotateLimit(0, 360), 0, 0, AvatarControl.PlayerStartZ);
            as100.MouseDown(FigureGrip.Turning); as100.MouseMove(100, 0, FigureGrip.Turning);
            w.MouseMove(x, y);
            w.RightDown(x, y); w.MouseMove(x + 40, y); w.MouseMove(x + 100, y);
            Assert.That(r.C.Avatar.Angle, Is.EqualTo(as100.Angle).And.Not.EqualTo(asWas), "the way since the press turns it");
            w.RightUp(x + 100, y);
            w.MouseMove(x, y);
            Assert.That(r.C.Avatar.Angle, Is.EqualTo(as100.Angle), "let go, it stays");
        }
        Assert.That(r.View.Grip.Held, Is.False, "nothing holds it any longer");
    }

    static bool Cased(MeratBuyWindowTests.Rig r, string name) => r.Market.Page.Areas.SelectMany(r.Market.Parts).Any(p => p.Name == name && p.Tap != null);

    /// <summary>The pages that are here turn without a question; the one after them is asked for once, however often it is pressed.</summary>
    [Test, GameData]
    public void PagesTurnWithoutTheServerWhileTheyAreHere([Values] bool phone)
    {
        var r = Shop(phone);
        var p = r.View.Page;
        Assert.That((p.Number, p.ShownCount), Is.EqualTo((1, 18)));
        string first = p.At(0).Oid;
        for (int n = 2; n <= 5; n++)
        {
            if (phone) r.Market.Tap("page on"); else r.Market.Click(MeratSpot.Number, n);
            r.Market.Run(0.5);
            Assert.That((p.Number, p.ShownCount), Is.EqualTo((n, 18)));
        }
        Assert.That(r.Asked, Is.Empty, "all five came with one answer");
        for (int i = 0; i < 3; i++)
        {
            if (phone) { if (Cased(r, "page on")) r.Market.Tap("page on"); }
            else if (r.Market.Lit(MeratSpot.Next)) r.Market.Click(MeratSpot.Next);
            r.Market.Run(0.1);
        }
        Assert.That(r.Asked.Count, Is.EqualTo(1), "the sixth page is asked for once");
        Assert.That(first, Is.Not.EqualTo(p.At(0)?.Oid));
    }

    /// <summary>An offer behind a trophy the player has not cannot be pressed for its price, also when the trophy has no name.</summary>
    [Test, GameData]
    public void AnOfferBehindATrophyIsCovered([Values] bool phone, [Values("", "a trophy")] string named)
    {
        var r = new MeratBuyWindowTests.Rig(phone);
        r.C.TaggedAchieveTitle = (_, _, _) => named;
        r.View.PickTab(MeratMarketView.Blue); r.Market.Run(0.5);
        PickList(r); r.Market.Run(0.1);
        Answer(r, 1, i => Offer(1000 + i, m => { if (i == 0) (m.AchievementId, m.AchievementRank) = (21000001, 1); }));
        r.Asked.Clear();
        var row = r.View.Page.At(0);
        Assert.That((row.Locked, row.Needs, r.View.CanBuy(row), r.View.CanBuy(r.View.Page.At(1))), Is.EqualTo((true, named, false, true)));
        if (!phone)
        {
            Assert.That(r.Market.Pc.PlaceOf(new((int)MeratSpot.Needs, 0)), Is.Not.Null, "it has its cover");
            Assert.That(r.Market.Pc.PlaceOf(new((int)MeratSpot.Needs, 1)), Is.Null, "and only it");
            // the cover lies over the button
            r.Market.Click(MeratSpot.Needs, 0); r.Market.Run(0.5);
            r.View.PickBuy(row);
        }
        else
        {
            r.Market.Tap("offer " + row.Oid); r.Market.Run(0.5);
            Assert.That(r.Market.Part("buy").Off || r.Market.Part("buy").Look == PhoneLook.Off, "its button says why");
        }
        Assert.That((r.Bills, r.Sent.Count), Is.EqualTo((0, 0)));
    }

    /// <summary>The designers' first page keeps its two boards and all their places when one or both have nothing, and what the lower one has can be bought.</summary>
    [Test, GameData]
    public void TheDesignersFirstPageKeepsItsTwoBoards([Values(0, 2)] int low)
    {
        var r = new MeratBuyWindowTests.Rig(false);
        if (r.View.TabOf(MeratMarketView.Designers) is not { Visible: true }) Assert.Ignore("this version has no such shop");
        r.View.PickTab(MeratMarketView.Designers); r.Market.Run(0.5);
        var b = new MeretMarketBrowse { Mode = 0x66 };
        for (int i = 0; i < low; i++)
        {
            var d = Design(70 + i, "A shirt");
            d.Ugc.HomeCategory = 2;
            b.Products.Add(d);
        }
        r.Held.Apply(b); r.Market.Run(0.5);
        var w = (MeratMarketWindow)r.Market.Pc;
        Assert.That(r.View.Page.Two && r.View.Page.Second.Count == low);
        Assert.That((w.Offers.Hidden, w.Offers.Count, w.Second.Hidden, w.Second.Count), Is.EqualTo((false, 2, false, 1)));
        if (low == 0) return;
        r.Market.Click(MeratSpot.Buy, MeratMarketWindow.SecondFrom + 1); r.Market.Run(0.5);
        Assert.That(r.Bills, Is.EqualTo(1));
    }

    /// <summary>A design whose picture is still on its way shows the one that stands for it, and its own when that has come, whatever page shows meanwhile.</summary>
    [Test, GameData]
    public void ADesignsPictureTakesItsPlaceWhenItHasCome([Values] bool phone, [Values] bool elsewhere)
    {
        var r = new MeratBuyWindowTests.Rig(phone);
        if (r.View.TabOf(MeratMarketView.Designers) is not { Visible: true }) Assert.Ignore("this version has no such shop");
        var asked = new List<(int Kind, string Key, string File)>();
        var here = new HashSet<string>();
        var icons = new UgcProductIcons { Host = "http://ugc.example", DefaultIconPath = "stand_in.png", Exists = (_, f) => here.Contains(f) };
        icons.DownloadRequested += (kind, key, _, file) => asked.Add((kind, key, file));
        r.C.ProductIcons = icons;
        r.View.PickTab(MeratMarketView.Designers); r.Market.Run(0.5);
        PickList(r); r.Market.Run(0.1);
        var d = Design(77, "A shirt");
        d.Ugc.Look = new UgcLook { Uid = 77, Flag30 = 1, Url = "item/ms2/01/11400003/77.m2u" };
        Come();
        Assert.That((asked.Count, r.View.Page.At(0).Icon), Is.EqualTo((1, "stand_in.png")));
        string price = r.View.Page.At(0).Price;
        if (elsewhere) { r.View.PickTab(MeratMarketView.Blue); r.Market.Run(0.5); }
        here.Add(asked[0].File);
        icons.Downloaded(asked[0].Kind, asked[0].Key, true); r.Market.Run(0.5);
        if (elsewhere) { r.View.PickTab(MeratMarketView.Designers); r.Market.Run(0.5); PickList(r); r.Market.Run(0.1); Come(); }
        Assert.That((r.View.Page.At(0).Icon, r.View.Page.At(0).Price), Is.EqualTo((UgcProductIcons.MoviePath(asked[0].Kind, asked[0].File), price)));
        Assert.That(asked, Has.Count.EqualTo(1), "it is loaded once");

        void Come() { r.Held.Apply(new MeretMarketBrowse { Mode = 0x1b, Page = 1, Count = 1, Total = 1, PerPage = 18, Products = { d } }); r.Market.Run(0.5); }
    }

    /// <summary>The home's offers bring no name: a phone's row takes it from the thing, worn ones too, and the price before a sale is struck through on both pages.</summary>
    [Test, GameData]
    public void AHomeRowOfAPhoneTellsWhatItSells([Values] bool compared)
    {
        var r = new MeratBuyWindowTests.Rig(true, g => (g[0].Price, g[0].SalePrice) = (130, 100));
        var own = new Dictionary<string, object> { ["tooltip"] = "export_common_tooltip_tooltipItem", ["itemName"] = "A capsule" };
        r.View.OfferTip = _ => compared ? new Dictionary<string, object> { ["tooltip"] = "export_common_tooltip_tooltipCompare", ["rhsTooltip"] = own } : own;
        r.Home(); r.Market.Run(0.5);
        var row = r.View.Page.At(0);
        Assert.That(row.Name, Is.Empty, "the client gives none");
        Assert.That(Struck("offer " + row.Oid, "130", "A capsule"));
        r.Market.Tap("offer " + row.Oid); r.Market.Run(0.5);
        Assert.That(Struck("offer line 0", "130"));
        Assert.That(!Struck("offer line 1", "A capsule"), "nothing else is");

        bool Struck(string name, params string[] texts)
        {
            if (r.Market.Page.Areas.SelectMany(r.Market.Parts).FirstOrDefault(p => p.Name == name) is not { } part) return false;
            foreach (string s in texts) Assert.That(part.Texts.Select(t => t.Text).Append(part.Label), Has.Some.Contains(s));
            return part.Icons.Any(i => i.Name == PhoneIcon.Fill && i.Box.H < 8);
        }
    }

    /// <summary>The name both pages give an offer: its own, else the one of its thing, which is not the worn one it is compared with.</summary>
    [Test]
    public void AnOfferWithoutANameHasTheOneOfItsThing()
    {
        var thing = new Dictionary<string, object> { ["tooltip"] = "export_common_tooltip_tooltipItem", ["itemName"] = "A capsule" };
        IDictionary<string, object> tip = thing;
        int asked = 0;
        var view = new MeratMarketView { OfferTip = _ => { asked++; return tip; } };
        MarketRow Row(string name) => new(new Dictionary<string, object> { ["itemName"] = name });
        Assert.That((view.NameOf(Row("A hat")), asked), Is.EqualTo(("A hat", 0)), "no tooltip is made for a name that is there");
        Assert.That(view.NameOf(Row("")), Is.EqualTo("A capsule"));
        tip = new Dictionary<string, object> { ["tooltip"] = "export_common_tooltip_tooltipCompare", ["itemName"] = "Both", ["lhsTooltip"] = new Dictionary<string, object> { ["itemName"] = "The worn one" }, ["rhsTooltip"] = thing };
        Assert.That(view.NameOf(Row("")), Is.EqualTo("A capsule"));
        Assert.That(view.OwnTip(Row("")), Is.SameAs(thing));
        tip = new Dictionary<string, object> { ["text"] = "A line" };
        Assert.That(view.NameOf(Row("")), Is.Empty);
        tip = null;
        Assert.That((view.NameOf(Row("")), view.OwnTip(Row(""))), Is.EqualTo(("", (IReadOnlyDictionary<string, object>)null)));
    }

    /// <summary>What a row says of itself is changed, as an answer of the server does.</summary>
    static void Become(MeratBuyWindowTests.Rig r, MarketRow row, params (string Key, object Value)[] what)
    {
        row.Take(what.ToDictionary(static w => w.Key, static w => w.Value));
        r.View.Moved(MarketChange.Rows);
        r.Later();
    }

    static readonly (string What, (string, object)[] Row)[] shut =
    [
        ("sold out", [("soldOut", true)]), ("bought as often as allowed", [("soldOutBuyLimit", true)]), ("over", [("expired", true)]),
        ("not yet", [("firstSaleTimeBefore", true), ("startNextSaleRemainTime", 60)]), ("later again", [("startNextSaleRemainTime", 60)]),
    ];

    public enum Form { Tile, Card, Line }

    /// <summary>The price of what is gone is no button, the price of what is sold later is a dead one, wherever the offer stands.</summary>
    [Test, GameData]
    public void WhatIsNotForSaleHasNoLitPrice([Values] Form form, [Values(0, 1, 2, 3, 4)] int why)
    {
        MeratBuyWindowTests.Rig r;
        if (form == Form.Tile) r = Shop(false);
        else r = new MeratBuyWindowTests.Rig(false);
        if (form == Form.Line)
        {
            if (r.View.TabOf(MeratMarketView.Basket) == null) Assert.Ignore("this version has no basket");
            r.Held.AddBasketLine(new MeratBasketEntry { Product = Offer(500), Currency = 1 });
            r.View.PickTab(MeratMarketView.Basket); r.Market.Run(0.5);
        }
        Assert.That(r.View.Page.Kind is MarketPageKind.Cards or MarketPageKind.Sets, Is.EqualTo(form == Form.Card));
        Assert.That(r.Market.Lit(MeratSpot.Buy), Is.True);
        var row = r.View.Page.At(0);
        Become(r, row, shut[why].Row);
        Assert.That(row.Gone, Is.EqualTo(why < 3), shut[why].What);
        bool? off = r.Market.Pc.PlaceOf(new((int)MeratSpot.Buy, 0))?.Off;
        Assert.That(off, Is.EqualTo(why < 3 ? null : (bool?)true), shut[why].What);
    }

    /// <summary>The same for a card's price in the other money and for its draw.</summary>
    [Test, GameData]
    public void WhatIsNotForSaleYetHasNoLitSecondPriceAndNoDraw()
    {
        var r = new MeratBuyWindowTests.Rig(false, static g => { g[0].Currency = 3; g[1].Type = 7; });
        Assert.That((r.View.Page.At(0).TwoPrices, r.Market.Lit(MeratSpot.Buy2)), Is.EqualTo((true, true)));
        Become(r, r.View.Page.At(0), shut[3].Row);
        Assert.That((r.Market.Pc.PlaceOf(new((int)MeratSpot.Buy2, 0)) != null, r.Market.Lit(MeratSpot.Buy2)), Is.EqualTo((true, false)));
        if (!DataSets.HoldsKmsData) return;
        Assert.That(r.Market.Lit(MeratSpot.Luck, 1), Is.True);
        Become(r, r.View.Page.At(1), shut[3].Row);
        Assert.That((r.Market.Pc.PlaceOf(new((int)MeratSpot.Luck, 1)) != null, r.Market.Lit(MeratSpot.Luck, 1)), Is.EqualTo((true, false)));
    }

    /// <summary>What was drawn today is sold for the price that was drawn.</summary>
    [Test, GameData]
    public void WhatWasDrawnIsSoldAndNotDrawnAgain([Values] bool phone)
    {
        if (!DataSets.HoldsKmsData) Assert.Ignore("this version has no draw");
        var r = new MeratBuyWindowTests.Rig(phone, static g => g[0].Type = 7);
        var row = r.View.Page.At(0);
        Assert.That(r.View.MustDraw(row), Is.True);
        Become(r, row, ("randomSaleID", 5));
        Assert.That((row.Undrawn, r.View.MustDraw(row)), Is.EqualTo((false, false)));
        if (phone) { r.Market.Tap("offer " + row.Oid); r.Market.Run(0.5); Assert.That((r.Market.Has("draw"), r.Market.Has("buy")), Is.EqualTo((false, true))); }
        else Assert.That((r.Market.Pc.PlaceOf(new((int)MeratSpot.Luck, 0)) == null, r.Market.Lit(MeratSpot.Buy)), Is.EqualTo((true, true)));
    }

    /// <summary>A design hidden by whom looks has nothing to press: no price, no page of its own.</summary>
    [Test, GameData]
    public void AHiddenDesignHasNothingToPress([Values] bool phone)
    {
        var r = Shop(phone, static i => Design(2000 + i, "Shirt"), MeratMarketView.Designers);
        var row = r.View.Page.At(0);
        if (phone) Assert.That(r.Market.Part("offer " + row.Oid).Tap, Is.Not.Null);
        else Assert.That(r.Market.Lit(MeratSpot.Buy), Is.True);
        Become(r, row, ("isBlind", true));
        if (phone) { Assert.That(r.Market.Part("offer " + row.Oid).Tap, Is.Null); return; }
        Assert.That(new[] { MeratSpot.Buy, MeratSpot.Save, MeratSpot.Report, MeratSpot.ToBasket }.Where(s => r.Market.Pc.PlaceOf(new((int)s, 0)) != null), Is.Empty);
        Assert.That(r.Market.Lit(MeratSpot.Offer), Is.False);
        Assert.That(r.Market.Lit(MeratSpot.Buy, 1), Is.True, "the next one is as it was");
    }

    /// <summary>The own shop's button is the one of the design's state, and a press does not carry over to another state. What there is to collect is collected once.</summary>
    [Test, GameData]
    public void TheOwnShopsButtonsFollowTheirState()
    {
        var r = new MeratBuyWindowTests.Rig(false);
        if (r.View.TabOf(MeratMarketView.Own) is not { Visible: true }) Assert.Ignore("this version has no such shop");
        r.View.PickTab(MeratMarketView.Own); r.Market.Run(0.5);
        var b = new MeretMarketBrowse { Mode = 0x0b, SalesTotal = 1200 };
        b.Products.Add(Design(3001, "Shirt", MarketRow.OnSale));
        r.Held.Apply(b); r.Market.Run(0.5);
        var row = r.View.Page.At(0);
        Assert.That(Shown(), Is.EqualTo((true, false)));
        var told = new List<string>();
        r.View.Report = (n, _) => { told.Add(n); return null; };
        // sold again and stopped again between press and release: the place is the same, the design's state is not
        r.Market.HoldWhile(null, MeratSpot.StopSale, 0, () => { });
        Assert.That(told, Is.EqualTo(new[] { "onClickStopSale" }));
        Become(r, row, ("saleState", MarketRow.Stopped));
        Assert.That(Shown(), Is.EqualTo((false, true)));
        Become(r, row, ("saleState", 0));
        Assert.That(Shown(), Is.EqualTo((false, false)));
        told.Clear();
        r.Market.HoldWhile(null, MeratSpot.Delete, 0, () => Become(r, row, ("saleState", MarketRow.OnSale)));
        Assert.That(told, Is.Empty, "it is on sale now, and that was not what was pressed");

        foreach (var (can, collecting, lit) in new[] { (false, 0, false), (true, 0, true), (true, 1, false), (true, 2, true) })
        {
            (r.View.Page.CanCollect, r.View.Page.Collecting) = (can, collecting);
            r.View.Moved(MarketChange.Rows); r.Later();
            Assert.That(r.Market.Lit(MeratSpot.Collect), Is.EqualTo(lit), $"{can} {collecting}");
        }

        (bool, bool) Shown() => (r.Market.Pc.PlaceOf(new((int)MeratSpot.StopSale, 0)) != null, r.Market.Pc.PlaceOf(new((int)MeratSpot.Resale, 0)) != null);
    }

    [Test, GameData]
    public void WhereMeretsAreNotSoldTheirButtonIsNotThere([Values] bool phone)
    {
        var r = new MeratBuyWindowTests.Rig(phone);
        foreach (bool sold in new[] { true, false })
        {
            r.View.CanBuyMerets = sold;   // the closing Korean version sells none
            r.View.Moved(MarketChange.Tabs | MarketChange.Page | MarketChange.Rows); r.Later();
            Assert.That(There(), Is.EqualTo(sold));
        }
        bool There() => phone ? r.Market.Has("buy merets") : r.Market.Pc.PlaceOf(new((int)MeratSpot.BuyMerets, 0)) != null;
    }

    /// <summary>An offer with a draw is drawn before it is sold where the draw exists; the global client has none and sells it for its price.</summary>
    [Test, GameData]
    public void AnOfferWithADrawIsSoldForItsPriceWhereThereIsNoDraw([Values] bool phone, [Values] bool global, [Values(7, 8)] int type)
    {
        var r = new MeratBuyWindowTests.Rig(phone, g => g[0].Type = type, global: global);
        var row = r.View.Page.At(0);
        Assert.That((row.Undrawn, r.View.MustDraw(row)), Is.EqualTo((true, !global)));
        r.Asked.Clear();
        if (phone) { r.Market.Tap("offer " + row.Oid); r.Market.Run(0.5); r.Market.Tap(global ? "buy" : "draw"); }
        else r.Market.Click(global ? MeratSpot.Buy : MeratSpot.Luck, 0);
        r.Market.Run(0.5);
        Assert.That((r.Bills, r.Sent.Count), Is.EqualTo((global ? 1 : 0, 0)), "a draw sells nothing");
        Assert.That(r.Asked.Count, Is.EqualTo(1));
        if (global) Assert.That((r.B.Param.RandomCouponProduct, r.B.Total), Is.EqualTo(((MeratProduct)null, 100L)), "the price shown is the one asked");
    }

    /// <summary>What is looked for: Enter asks once, the answer shows with the one row that says what the page is, and a press on that row asks nothing.</summary>
    [Test, GameData]
    public void ASearchAsksOnceAndShowsItsAnswer([Values] bool phone)
    {
        var r = Shop(phone);
        r.View.SetSearch("hat");
        r.View.PickSearch(); r.Market.Run(0.5);
        Assert.That(r.View.Tab, Is.EqualTo(MeratMarketView.Found));
        Assert.That(r.Asked.Count, Is.EqualTo(1), "one question");
        Answer(r, 1);
        r.Asked.Clear();
        Assert.That(r.View.Page.ShownCount, Is.EqualTo(18));
        Assert.That(r.View.Page.Categories.Select(static c => c.Name), Is.EqualTo(new[] { "$s_meratmarket_search_category" }));
        if (phone) return;
        r.Market.Click(MeratSpot.Category);
        r.Market.Run(0.5);
        Assert.That((r.Asked.Count, r.View.Page.ShownCount), Is.EqualTo((0, 18)), "the row is only a sign");
        var job = r.Market.Pc.PlaceOf(new((int)MeratSpot.Job, 0));
        Assert.That((job?.X, r.Market.Pc.PlaceOf(new((int)MeratSpot.Sort, 0))), Is.EqualTo(((double?)MeratMarketWindow.ItemsX + 6, (Hud.Place?)null)), "the jobs stand where another page has its orders");
    }

    /// <summary>The client holds the offers of one list: a page that was left for a search, for the home page or before its answer came asks again
    /// when it comes back, and what it then shows can be bought. The basket asks for no list, so nothing is asked after it.</summary>
    [Test, GameData]
    public void APageThatComesBackCanStillBeBoughtFrom([Values] bool phone, [Values("search", "home", "early", "basket")] string left)
    {
        var r = Shop(phone);
        string list = r.View.Page.CategoryId.ToString();
        switch (left)
        {
            case "search":
                r.View.SetSearch("hat");
                r.View.PickSearch(); r.Market.Run(0.5);
                Answer(r, 1, static i => Offer(5000 + i));
                break;
            case "home": r.View.PickTab(MeratMarketView.Home); r.Home(); break;
            case "early":
                r.View.PickGender(1); r.Market.Run(0.1);
                r.View.PickTab(new[] { MeratMarketView.Own, MeratMarketView.Saved, MeratMarketView.Basket }.First(t => r.View.TabOf(t) is { Visible: true })); r.Market.Run(0.1);
                Assert.That(r.View.Tab, Is.Not.EqualTo(MeratMarketView.Blue));
                Answer(r, 1);
                break;
            case "basket":
                if (r.View.TabOf(MeratMarketView.Basket) == null) Assert.Ignore("this version has no basket");
                r.View.PickTab(MeratMarketView.Basket); r.Market.Run(0.5);
                break;
        }
        r.Asked.Clear();
        r.View.PickTab(MeratMarketView.Blue); r.Market.Run(0.5);
        Assert.That((r.Asked.Count, r.View.Page.CategoryId.ToString()), Is.EqualTo((left == "basket" ? 0 : 1, list)));
        if (left != "basket")
        {
            Assert.That(r.View.Page.ShownCount, Is.Zero, "no price of the old list can be pressed");
            Answer(r, 1);
        }
        Assert.That(r.View.Page.ShownCount, Is.EqualTo(18));
        var row = r.View.Page.At(0);
        if (phone) { r.Market.Tap("offer " + row.Oid); r.Market.Run(0.5); r.Market.Tap("buy"); }
        else r.Market.Click(MeratSpot.Buy, 0);
        Assert.That(r.Bills, Is.EqualTo(1));
        Assert.That(r.BillView.Rows[0].Price, Is.EqualTo(r.Held.FindProduct(MeratMarketRows.ParseKey(row.Oid)).Premium.SalePrice));
    }

    /// <summary>The basket's button can be pressed with nothing ticked: the market says so, and nothing is bought.</summary>
    [Test, GameData]
    public void AnEmptyBasketIsToldAndBuysNothing([Values] bool phone)
    {
        var r = new MeratBuyWindowTests.Rig(phone);
        if (r.View.TabOf(MeratMarketView.Basket) == null) Assert.Ignore("this version has no basket");
        r.View.PickTab(MeratMarketView.Basket); r.Market.Run(0.5);
        if (phone) Assert.That(r.Market.Part("buy ticked").Look, Is.EqualTo(PhoneLook.Off), "the button says what is missing");
        else
        {
            r.Market.Click(MeratSpot.BuyTicked);
            Assert.That(r.Boxes.Count, Is.EqualTo(1), "it is told");
        }
        Assert.That((r.Bills, r.Sent.Count), Is.EqualTo((0, 0)));
    }

    /// <summary>What a player wrote is shown as it was written: no colour, no line of it is read as markup.</summary>
    [Test, GameData]
    public void ANameThatLooksLikeMarkupStaysAName()
    {
        var r = Shop(true, i => Design(9000 + i, i == 0 ? "<b>5 & 6</b>" : "Shirt " + i), MeratMarketView.Designers);
        Assert.That(r.Market.Says(), Does.Contain("<b>5 & 6</b>"));
    }

    /// <summary>What was tried on stands beside the figure, also an item whose own members have the names of the market's.</summary>
    [Test, GameData]
    public void WhatIsTriedOnStandsBesideTheFigure([Values] bool phone)
    {
        var r = Shop(phone);
        var row = r.View.Page.At(1);
        if (phone) r.Market.Tap("offer " + row.Oid); else r.Market.Click(MeratSpot.Offer, 1);
        r.Market.Run(1);
        Assert.That(r.View.Figure.Worn.Select(static w => w.Oid), Is.EqualTo(new[] { row.Oid }));
        Assert.That(r.View.Figure.Worn[0].Icon, Is.Not.Empty);
        if (phone) r.Market.TapFirst("worn "); else r.Market.Click(MeratSpot.WornOff);
        r.Market.Run(1);
        Assert.That(r.View.Figure.Worn, Is.Empty, "and a press takes it off");
    }

    [Test, GameData]
    public void ShopsFitAPhone([Range(0, 2)] int screen, [Values(1, 1.5)] double text, [Values(MeratMarketView.Blue, MeratMarketView.Designers, MeratMarketView.Own, MeratMarketView.Saved, MeratMarketView.Found)] int tab)
    {
        MeratProduct One(int i) => tab is MeratMarketView.Designers or MeratMarketView.Own ? Design(9000 + i, i == 0 ? "A name as long as the longest one that can be given" : "Shirt " + i, (byte)(i % 4)) : Offer(1000 + i, m =>
        {
            switch (i)
            {
                case 1: (m.SaleTag, m.SalePrice) = (4, 900); break;
                case 2: (m.BuyLimit, m.BuyLimitMax, m.BuyCount) = (1, 1, 1); break;
                case 3: (m.AchievementId, m.AchievementRank) = (21000001, 1); break;
                case 4: m.Quantity = 25; break;
                case 5: m.Price = m.SalePrice = 123456789; break;
            }
        });
        var r = tab == MeratMarketView.Found ? new MeratBuyWindowTests.Rig(true, null, BoardHand.Screens[screen], text) : Shop(true, One, tab, BoardHand.Screens[screen], text);
        if (tab == MeratMarketView.Found)
        {
            r.View.SetSearch("hat"); r.View.PickSearch(); r.Market.Run(0.5);
            Answer(r, 1, One);
        }
        if (tab == MeratMarketView.Own)
        {
            var b = new MeretMarketBrowse { Mode = 0x0b, SalesTotal = 1200 };
            for (int i = 0; i < 8; i++) b.Products.Add(One(i));
            r.Held.Apply(b); r.Market.Run(0.5);
            Assert.That(r.View.Page.Rows.Count, Is.EqualTo(8));
        }
        if (tab == MeratMarketView.Saved)
        {
            r.Held.Apply(new MeretMarketBrowse { Mode = 0x16, BookMarks = [new(0, 77, "Maker", ""), new(0, 78, "<i>Other & Co</i>", "")] });
            r.Market.Run(0.5);
            Assert.That(r.View.Page.Seller, Is.EqualTo(-1), "nobody is chosen yet");
            Assert.That(r.Market.Has("empty 0"), Is.True, "and the page says that there is nothing");
            string says = r.Market.Part("empty 0").Texts[0].Text;
            Assert.That(says, Is.Not.Empty);
            Assert.That(r.Market.Page.Translate("$s_ms2godot_shop_wait"), Does.Not.StartWith(says), "not that something is on its way");
        }
        r.Market.PartsFit("the list");
        if (tab is MeratMarketView.Saved or MeratMarketView.Own) return;
        Assert.That(r.View.Page.ShownCount, Is.EqualTo(18));
        r.Market.Tap("offer " + r.View.Page.At(0).Oid); r.Market.Run(1);
        r.Market.PartsFit("an offer");
    }
}
