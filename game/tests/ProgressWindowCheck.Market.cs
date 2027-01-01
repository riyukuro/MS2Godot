using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using Ms2.Ui.Shop;
using Ms2Godot.Net;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>The Meret Market with offers of the check's own in every state: on sale, sold out, over, with a limit, asking for a trophy, for
/// others only, a design of a player with a name that looks like markup.</summary>
sealed class MarketCase : ProgressCase
{
    public override string MovieField => "meratMarketMovie";
    public override string ControllerField => "meratMarket";
    public override Type Page => typeof(PhoneMeratMarketWindow);
    /// <summary>The news line runs from another moment on, and the tabs show their whole names: looked at beside each other.</summary>
    public override (double Far, int NearMost) Likeness => (36, 60);
    /// <summary>The figure moves: the two stand in another moment of it. The slider beside it and the buttons under it are compared.</summary>
    public override IEnumerable<Rect2> OwnParts
    {
        get
        {
            const double left = MeratMarketWindow.GroundX + MeratMarketWindow.GroundWidth + 6;
            return [new((float)left, (float)MeratMarketWindow.TurnY, (float)(MeratMarketWindow.WornX - left), (float)(MeratMarketWindow.PoseY - 4 - MeratMarketWindow.TurnY))];
        }
    }
    MeratMarketDialogController C => (MeratMarketDialogController)D.Controller;
    MeratMarketView View => C.Native;
    LiveSession session;
    readonly List<int> things = new();
    int bills;

    static MeratProduct Premium(int id, int item, Action<MeratPremiumProduct> set = null)
    {
        var m = new MeratPremiumProduct { Id = id, Type = 1, ItemId = item, Grade = 1, JobFlags = 0xfff, Currency = 1, Price = 1200, SalePrice = 1200, Quantity = 1, CategoryId = 1, Visible = true };
        set?.Invoke(m);
        return new MeratProduct { Kind = 0, Key = new MeratKey(id, 0), Premium = m };
    }
    static MeratProduct Design(long id, int item, string name, Action<MeratUgcProduct> set = null)
    {
        var u = new MeratUgcProduct
        {
            Uid = id, ItemId = item, Price = 150, SalesCount = 7, State = 1, Title = "tag", Description = "A shirt of my own.", SellerName = "Maker", Gender = 2, CreationTime = 1_700_000_000 + id,
            SaleEnd = 1_900_000_000, User = new MeratUgcUser(0, 77, 78, "", "Maker"), Look = new UgcLook { Uid = id, ItemName = name, Flag30 = 1, Url = "item/" + id },
        };
        set?.Invoke(u);
        return new MeratProduct { Kind = 1, Key = new MeratKey(0, id), Ugc = u };
    }

    /// <summary>The session is the check's own: with it, and with no server behind it, other windows would wait for the character's data.</summary>
    bool made;

    public override void PutBack()
    {
        if (!made) return;
        typeof(LiveSession).GetProperty("Instance")!.SetValue(null, null);
        session.Free();
        (session, made) = (null, false);
    }

    public override void Prepare()
    {
        if (LiveSession.Instance == null)
        {
            (session, made) = (new LiveSession { Name = "LiveSession" }, true);
            typeof(LiveSession).GetProperty("Instance")!.SetValue(null, session);
        }
        session ??= LiveSession.Instance;
        // with a session the daily missions open by themselves at the start, on a phone over the whole market
        typeof(HudScene).GetField("dailyAutoOpened", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, true);
        var tables = D.Field<UiModel>("hudModel").Tables;
        if (things.Count == 0)
            things.AddRange(tables.ItemNameIds().Order().Where(i => i >= 11300000 && tables.Items.Get(i) is { IsEquipItem: true, HasSkinType: false, GenderLimit: 2, DoNotPreview: 0, IconPath.Length: > 0 }).Take(12));
        session.MeratHeld.Apply(HomeAnswer());
    }

    MeretMarketBrowse HomeAnswer()
    {
        long now = session.ServerTime, day = 86400;
        var b = new MeretMarketBrowse { Mode = 0x65, Page = 0, HomeGroups = [new(), new(), new()] };
        for (int i = 0; i < 6; i++)
        {
            int n = i;
            b.Products.Add(Premium(500 + i, things[i], m =>
            {
                m.Type = n switch { 1 => 7, 2 => 8, 3 => 6, _ => 1 };
                m.Name = D.Field<UiModel>("hudModel").Tables.ItemName(things[n]);
                if (n == 1) m.Text160 = "https://example.invalid/";
                if (n == 2) m.RandomRate = 30;
                if (n == 3) (m.StartDate, m.EndDate, m.RandomSaleEnd) = (now - day, now + day, now + 3 * 3600);
                if (n == 4) (m.SaleTag, m.SalePrice, m.Currency) = (4, 900, 3);   // sold in both moneys
                if (n == 5) m.EndDate = now - 5;
            }));
        }
        return b;
    }

    public override void Open()
    {
        D.Hud.OpenMeratMarket();
        // the global files are shown as on a connection to a global server
        C.Gms2 = D.Field<UiModel>("hudModel").Tables.Locale == "NA";
        C.OpenMarketBill = _ => bills++;
        C.Buyer.HasPlayer = static () => true;
        C.Buyer.JobGroup = static () => 10;
        C.BlueBalance = C.RedBalance = static () => 5000;
    }
    public override void Listen() => C.Send = D.Sent.Add;
    /// <summary>A market that opens asks for the offers of its first tab.</summary>
    public override bool AsksWhenMade(object sent) => sent is MeretMarketTabRequest;

    // ---- the answers of a server

    void Home() { session.MeratHeld.Apply(HomeAnswer()); C.BuildItemList(0); }

    /// <summary>A page of a shop: the tiles in every state they can have.</summary>
    void Answer(int page, bool designs = false, int tiles = 90)
    {
        var b = new MeretMarketBrowse { Mode = 0x1b, Page = page, Total = 100, Count = 90, PerPage = 18 };
        if (tiles < 90) b.Total = b.Count = tiles;
        for (int i = 0; i < tiles; i++)
        {
            int n = i, item = things[i % things.Count];
            b.Products.Add(designs ? Design(9000 + i, item, i == 0 ? "5 & 6 < 7" : "Shirt " + i)
                : Premium(1000 + i, item, m =>
                {
                    m.Name = D.Field<UiModel>("hudModel").Tables.ItemName(item);
                    switch (n)
                    {
                        case 1: (m.SaleTag, m.SalePrice) = (4, 900); break;
                        case 2: m.SaleTag = 1; break;
                        case 3: m.EndDate = session.ServerTime - 5; break;
                        case 4: (m.BuyLimit, m.BuyLimitMax, m.BuyCount) = (1, 1, 1); break;
                        case 5: (m.AchievementId, m.AchievementRank) = (21000001, 1); break;
                        case 6: (m.HasPoint, m.Point) = (true, 30); break;
                        case 7: m.JobFlags = 1 << 11; break;
                        case 8: (m.Quantity, m.Currency) = (25, 3); break;
                        case 9: (m.PcCafe, m.Currency) = (1, 2); break;
                        case 10: m.Price = m.SalePrice = 123456789; break;
                        case 11: m.Name = string.Join(" ", Enumerable.Repeat(m.Name, 6)); break;   // longer than any tile
                    }
                }));
        }
        if (tiles > 90) (b.Total, b.Count) = (tiles, tiles);
        latest = b;
        session.MeratHeld.Apply(b);
    }
    MeretMarketBrowse latest;

    void Tab(int tab) { if (View != null) View.PickTab(tab); else C.Host.Invoke(C.Host.Entity, "changeTab", tab); }
    /// <summary>A search over all shops: an answer nobody asked for is not shown.</summary>
    async Task Find(string text)
    {
        if (View != null) { View.SetSearch(text); View.PickSearch(); }
        else
        {
            C.Host.Set(C.Host.Child("m_inputSearchAll"), "text", text);
            C.SearchAll(C.Host.Obj(("gender", 2), ("page", 1)));
        }
        await D.Seconds(0.3);
    }
    /// <summary>A row of the categories; the first ones are what the market picked, which are no search.</summary>
    Task Category(int row, bool press = true) => D.On(MeratMarketWindow.CategoryX + 60, MeratMarketWindow.CategoryY + (row + 0.5) * MeratMarketWindow.CategoryHeight, press);

    public override async Task Pictures()
    {
        GD.Print("   " + $"meret sale over: {C.Model.MeratMarketClosing}, newer home {C.Model.IsFeatureEnabled(0x108)}");
        Home();
        await D.Seconds(2);
        if (View == null)
        {
            var notice = C.Host.Child("m_notice", C.Host.Child("m_bottomMerat"));
            for (int k = 0; k < 3; k++)
            {
                var line = C.Host.Child("textField" + (k == 2 ? 2 : 1), notice);
                GD.Print("   " + $"the notice at {Time.GetTicksMsec()} ms: x {C.Host.Get(line, "x")}, wide {C.Host.Get(line, "textWidth")}");
                if (k == 0) await D.Seconds(1);
            }
        }
        await D.Look("home");
        if (View != null && !ProgressWindowCheck.Beside)
        {
            View.PickPage(1);
            await D.Seconds(0.5);
            await D.Look("home-2");   // with the offer in two moneys
        }
        Tab(MeratMarketView.Blue);
        await D.Seconds(0.5);
        await D.Look("shop-best");
        await PickList();
        Answer(1);
        await D.Seconds(0.5);
        await D.Look("shop");
        if (D.Page is PhoneMeratMarketWindow phone)
        {
            // the offers under the first ones: two moneys, a price of nine digits, the longest name
            phone.Goods.List.Scroll.Jump(4 * phone.Goods.List.Row); phone.Mark(phone.Goods);
            await D.Seconds(0.3);
            await D.Look("shop-low");
            phone.Goods.List.Scroll.Jump(0); phone.Mark(phone.Goods);
        }
        Answer(1, tiles: 5);
        await D.Seconds(0.5);
        await D.Look("shop-few");
        Answer(1, tiles: 0);
        await D.Seconds(0.3);
        await D.Look("shop-none");
        Answer(1, tiles: 200);
        await D.Costs("the same 200 offers once more", () => session.MeratHeld.Apply(latest));
        Answer(1);
        await D.Seconds(0.3);
        if (D.Page == null)
        {
            await D.On(MeratMarketWindow.ListX + 60, MeratMarketWindow.ListY + 50);
            await D.Seconds(0.8);
            await D.Look("offer-tip", aside: false);
            await D.On(MeratMarketWindow.ListX + 60, MeratMarketWindow.ListY + 50, true);
            await D.Seconds(1.5);
            await D.Look("tried-on");
        }
        if (Has(MeratMarketView.Designers))
        {
            Tab(MeratMarketView.Designers);
            await D.Frames(3);
            foreach (var (top, low, name) in new[] { (0, 0, "designs-none"), (0, 3, "designs-new"), (8, 6, "designs-best") })
            {
                BoardsAnswer(top, low);
                await D.Seconds(0.5);
                await D.Look(name);
            }
            await PickList();
            Answer(1, designs: true);
            await D.Seconds(0.5);
            await D.Look("designs");
        }
        if (Has(MeratMarketView.Basket))
        {
            FillBasket();
            Tab(MeratMarketView.Basket);
            await D.Seconds(0.5);
            await D.Look("basket");
        }
        foreach (var (tab, name) in new[] { (MeratMarketView.Own, "own"), (MeratMarketView.Saved, "saved"), (MeratMarketView.Sets, "sets"), (MeratMarketView.Found, "search") })
        {
            if (!Has(tab) && tab != MeratMarketView.Found) continue;
            Tab(tab);
            await D.Seconds(0.3);
            switch (tab)
            {
                case MeratMarketView.Own: OwnAnswer(); break;
                case MeratMarketView.Saved: session.MeratHeld.Apply(new MeretMarketBrowse { Mode = 0x16, BookMarks = [new(0, 77, "Maker", ""), new(0, 78, "<i>Other & Co</i>", "")] }); break;
                case MeratMarketView.Sets: SetsAnswer(); break;
                case MeratMarketView.Found:
                    await Find("hat");
                    Answer(1);
                    break;
            }
            await D.Seconds(0.5);
            await D.Look(name);
        }
        D.Sent.Clear();
    }

    bool Has(int tab) => View != null ? View.TabOf(tab) is { Visible: true } : tab switch
    {
        MeratMarketView.Designers or MeratMarketView.Own or MeratMarketView.Saved => C.UgcEnabled,
        MeratMarketView.Sets => C.LimitedShown,
        _ => true,
    };

    void FillBasket()
    {
        for (int i = 0; i < 5; i++)
        {
            int n = i;
            session.MeratHeld.AddBasketLine(new MeratBasketEntry
            {
                Product = Premium(2000 + i, things[i], m =>
                {
                    m.Name = D.Field<UiModel>("hudModel").Tables.ItemName(things[n]);
                    if (n == 1) (m.SaleTag, m.SalePrice) = (2, 900);
                    if (n == 2) m.EndDate = session.ServerTime - 5;
                }),
            });
        }
    }

    /// <summary>The own shop: a design in every state a listing can be in.</summary>
    void OwnAnswer()
    {
        var b = new MeretMarketBrowse { Mode = 0x0b, SalesTotal = 1200 };
        for (int i = 0; i < 8; i++)
        {
            int n = i;
            b.Products.Add(Design(7000 + i, things[i], i == 0 ? "5 & 6 < 7" : "Own shirt " + i, u =>
            {
                u.State = (byte)(n % 4);
                u.SaleEnd = session.ServerTime + (n == 3 ? -60 : 86400 * n + 3600);
            }));
        }
        session.MeratHeld.Apply(b);
    }

    /// <summary>The designers' first page with so many designs on each board.</summary>
    void BoardsAnswer(int top, int low)
    {
        var b = new MeretMarketBrowse { Mode = 0x66 };
        for (int i = 0; i < top + low; i++) b.Products.Add(Design(8000 + i, things[i % things.Count], "Shirt " + i, u => u.HomeCategory = (byte)(b.Products.Count < top ? 1 : 2)));
        session.MeratHeld.Apply(b);
        C.BuildItemList(3);
    }

    void SetsAnswer()
    {
        long now = session.ServerTime, day = 86400;
        session.MeratHeld.RequestAds(2);
        var b = new MeretMarketBrowse { Mode = 0x67 };
        for (int i = 0; i < 3; i++)
        {
            int n = i;
            b.Products.Add(Premium(601 + i, things[i], m =>
            {
                (m.Type, m.Name, m.FlagF0, m.BannerTag, m.StartDate, m.EndDate, m.LimitCount) = (3, "Set " + n, true, 1, now - day, now + day, 40);
                m.LimitProducts.Add(new MeratPremiumProduct { Id = 6000 + n, ItemId = things[n + 1], Grade = 1, Quantity = 1 });
                if (n == 1) (m.BuyLimit, m.BuyLimitReset, m.BuyLimitMax, m.MinLevel, m.MaxLevel) = (2, 1, 3, 10, 50);
            }));
        }
        session.MeratHeld.Apply(b);
        C.RefreshLimitedTab(false);
    }

    async Task PickList()
    {
        if (View == null) { await Category(1); await D.Seconds(0.5); return; }
        View.PickCategory(1);
        await D.Seconds(0.3);
    }

    // ---- the mouse

    public override async Task Mouse(PlacedWindow window)
    {
        var w = (MeratMarketWindow)window;
        Tab(MeratMarketView.Blue);
        await D.Frames(3);      // the page asks first, then it is answered
        Answer(1);
        await D.Frames(5);
        D.Check(w.View.Page.ShownCount == 18, $"a page has 18 offers, not {w.View.Page.ShownCount}");
        D.Sent.Clear();
        await D.Click(MeratSpot.Number, 2);
        D.Check(w.View.Page.Number == 2, "a press on the 2 shows the second page");
        D.Nothing("a page that is here");
        await D.Click(MeratSpot.Next);
        await D.Seconds(1);
        D.Check(D.Sent.Count == 1, $"the sixth page is asked for once, not {D.Sent.Count} times");
        D.Sent.Clear();
        await D.Click(MeratSpot.First);
        D.Sent.Clear();
        Answer(1);
        await D.Frames(3);

        bills = 0;
        await D.Click(MeratSpot.Buy, 0);
        D.Check(bills == 1, $"a press on a price opens one bill, not {bills}");
        D.Check(D.Sent.Count == 1 && D.Sent[0].GetType().Name == "MeretMarketSaleProductRequest", "it asks only for the offer as it is now: " + string.Join(", ", D.Sent.Select(static p => p.GetType().Name)));
        D.Sent.Clear();
        bills = 0;
        await D.Click(MeratSpot.Offer, 3);
        D.Check(bills == 0, "a press on an offer that is over buys nothing");
        await D.Click(MeratSpot.Offer, 1);
        await D.Seconds(1);
        D.Check(w.View.Figure.Worn.Count == 1, $"the figure wears what was pressed, not {w.View.Figure.Worn.Count} things");
        await D.Look("worn");
        var front = C.Avatar.Angle;
        await D.Over((int)MeratSpot.Turn);
        await D.RightDrag(120, 0);
        D.Check(C.Avatar.Angle != front, "the figure turns with the right button");
        await D.Look("turned");
        await D.Click(MeratSpot.WornOff);
        await D.Frames(3);
        D.Check(w.View.Figure.Worn.Count == 0, "the cross takes it off");
        await D.Click(MeratSpot.Sort);
        await D.Look("sorts");
        await D.Click(MeratSpot.SortRow, 1);
        await D.Seconds(1);
        D.Check(D.Sent.Count == 1, $"another order is asked for once, not {D.Sent.Count} times");
        D.Sent.Clear();
        View.SetSearch("");
        await D.Click(MeratSpot.Search);
        await D.Type("hat");
        D.Check(w.View.Search == "hat", "the search has what was typed: " + w.View.Search);
        await D.Press(Key.Enter);
        await D.Seconds(1);
        D.Check(w.View.Tab == MeratMarketView.Found && D.Sent.Count == 1, $"Enter searches once: tab {w.View.Tab}, sent {D.Sent.Count}");
        // the search keeps the keyboard, and its caret blinks: a press elsewhere takes it
        await D.Click(MeratSpot.Tab, MeratMarketView.Basket);
        D.Check(w.View.Line is not { Focused: true }, "a press elsewhere leaves the search");
        D.Sent.Clear();
    }

    // ---- the finger

    public override async Task Fingers(PhoneWindow window)
    {
        var page = (PhoneMeratMarketWindow)window;
        var v = page.View;
        Tab(MeratMarketView.Blue);
        await D.Frames(3);      // the page asks first, then it is answered
        Answer(1);
        await D.Frames(5);
        D.Sent.Clear();
        bills = 0;
        string first = "offer " + v.Page.At(0).Oid;
        await D.Tap(page.Goods, first, 2);
        D.Check(page.Chosen == v.Page.At(0), "a tap opens the offer's page");
        D.Check(bills == 0, "a tap on a row buys nothing");
        D.Nothing("a tap on a row");
        await D.Seconds(1.5);
        await D.Look("detail");
        var front = C.Avatar.Angle;
        await D.Swipe(page.Worn, "figure", 200);
        D.Check(C.Avatar.Angle != front, "a finger over the figure turns it");
        await D.Look("detail-turned");
        page.Choose(v.Page.At(1));
        await D.Seconds(0.5);
        await D.Look("detail-sale");
        page.Choose(v.Page.At(0));
        await D.Seconds(0.5);
        await D.Tap(page.Offer, "buy", 2);
        D.Check(bills >= 1, "its button opens the bill");
        page.Back();
        D.Check(page.Chosen == null && D.IsOpen, "Back leads to the list");
        await D.Tap(page.Goods, "sort");
        await D.Look("sorts");
        page.Back();
        await D.Tap(page.Goods, "page on");
        D.Check(v.Page.Number == 2, "the next page");
        await D.Look("shop-2");
        for (int i = 0; i < 4 && D.IsOpen; i++) page.Back();
        await D.Seconds(0.5);
        D.Check(!D.IsOpen, "Back closes the market");
        await D.OpenIt();
        Open(); Listen();
        await D.Seconds(1);
    }
}
