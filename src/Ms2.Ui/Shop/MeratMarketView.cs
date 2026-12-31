using System.Globalization;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2.Ui.Shop;

/// <summary>What of the Meret Market changed for the window that shows it.</summary>
[Flags]
public enum MarketChange { None = 0, Tabs = 1, Page = 2, Rows = 4, Categories = 8, Choices = 16, Wallet = 32, Preview = 64, Icons = 128, Search = 256, Clock = 512 }

/// <summary>How a page is laid out: the home of the older layout, cards (the newer home, the sets), the shops, the own shop, the
/// favourites, the basket, the search.</summary>
public enum MarketPageKind { Home, Cards, Shop, MyShop, Saved, Basket, Sets, Search }

public sealed record MarketTab(int Index, string Label, string Tooltip, MarketPageKind Kind)
{
    public bool Visible { get; internal set; } = true;
}

/// <summary>
/// The Meret Market as its window holds it: the tabs with their pages, the offers, what is chosen, the preview, and what a press
/// reports. What a report means, every limit and every packet are the controller's; the window with a mouse and the page of the phone
/// both hold one of these.
/// </summary>
public sealed partial class MeratMarketView : WindowView
{
    public const int Home = 0, Blue = 1, Red = 2, Designers = 3, Own = 4, Saved = 5, Basket = 6, Sets = 7, Found = 8, Tabs = 9;
    /// <summary>The offers of a page, and the pages an answer holds.</summary>
    public const int PerPage = 18, PerCards = 4, SearchChars = 40;

    public Action<MarketChange> Moved = static _ => { };
    /// <summary>Makes what a report gives the controller to read.</summary>
    public Func<(string, object)[], object> Make = static _ => null;
    /// <summary>A category's list can be narrowed by gender and by job.</summary>
    public Func<int, (bool Gender, bool Job)> Narrows = static _ => (false, false);
    /// <summary>The tooltip of an offer on a page.</summary>
    public Func<MarketRow, IDictionary<string, object>> OfferTip = static _ => null;
    /// <summary>The name of an offer's thing: a row of the home brings none when its picture is no banner, so its tooltip tells it.</summary>
    public string NameOf(MarketRow r) =>
        r.Name.Length > 0 ? r.Name : OwnTip(r) is { } tip && tip.TryGetValue("itemName", out object name) ? ItemTooltipLayout.Text(name) : "";

    /// <summary>The tooltip of an offer's own thing, also when it is compared with a worn one; null without one.</summary>
    public IReadOnlyDictionary<string, object> OwnTip(MarketRow r)
    {
        if (OfferTip(r) is not IReadOnlyDictionary<string, object> tip) return null;
        return ItemTooltipLayout.Text(tip.TryGetValue("tooltip", out object how) ? how : null) == "export_common_tooltip_tooltipCompare" ? ItemTooltipLayout.Map(tip, "rhsTooltip") : tip;
    }

    /// <summary>The seconds of the clock the counts run by.</summary>
    public Func<double> Clock = static () => Environment.TickCount64 / 1000.0;

    // ---- the tabs

    readonly List<MarketTab> tabs = new();
    readonly MarketPage[] pages = new MarketPage[Tabs];
    public IReadOnlyList<MarketTab> TabList => tabs;
    public int Tab { get; private set; } = -1;
    public MarketPage Page => Tab >= 0 ? pages[Tab] : null;
    public MarketPage PageOf(int tab) => (uint)tab < Tabs ? pages[tab] : null;
    public MarketTab TabOf(int index) { foreach (var t in tabs) if (t.Index == index) return t; return null; }
    /// <summary>The designers' part of the market is open; else the page of the offers has no place for favourites.</summary>
    public bool HasDesigners { get; private set; }
    public bool HasRed { get; private set; }
    /// <summary>An offer's luck can be tried here (the global client has no such button).</summary>
    public Func<bool> HasLuck { get; internal set; } = static () => true;
    /// <summary>The luck of the home offer has to be tried before it has a price of its own.</summary>
    public bool MustDraw(MarketRow r) => r.Undrawn && HasLuck();
    public bool HasStarShop { get; private set; }
    public bool CanBuyMerets { get; internal set; } = true;

    public void PickTab(int tab)
    {
        if (tab == Tab || TabOf(tab) is not { } t || !t.Visible && tab != Found) return;
        ShowTab(tab);
    }

    void ShowTab(int tab, bool asks = true)
    {
        if (TabOf(tab) is not { } t) return;
        Tab = tab;
        turns.Clear();
        bool was = pages[tab] != null;
        var p = pages[tab] ??= new MarketPage(tab, t.Kind);
        Moved(MarketChange.Tabs | MarketChange.Page | MarketChange.Categories | MarketChange.Choices);
        Tell("onChangeTab", tab);
        if (tab == Home) (asked, waits) = (p, false);     // its offers are asked for each time it opens
        else if (was && asks && (asked != p || waits)) Reask(p);     // an answer that came while another page was up is not shown
    }

    /// <summary>The page whose list was asked for last. The client holds the offers of that one list: the rows of a page that was left for
    /// another list still show, and their prices would find nothing to sell.</summary>
    MarketPage asked;
    bool waits;     // and its answer did not come yet
    void Ask(MarketPage p, string name, params object[] a) { (asked, waits) = (p, true); Tell(name, a); }

    /// <summary>A page that comes back after another list was asked for gets its own again, from the first of the pages it had.</summary>
    void Reask(MarketPage p)
    {
        if (p.Category < 0 || p.Kind is not (MarketPageKind.Shop or MarketPageKind.Search)) return;
        int from = p.FirstHere;
        p.Clear();
        Moved(MarketChange.Page);
        if (p.Kind == MarketPageKind.Search) Ask(p, "onClickSearchAll", Query(p, 1));
        else AskList(p, from);
    }

    void AskList(MarketPage p, int page)
    {
        Ask(p, "onChangeCategory", Query(p, page));
        if (p.Best) Tell("onChangeHomeCategory", p.CategoryId, null);
    }

    // ---- the wallet and the notice

    public string BlueMerets { get; private set; } = "";
    public string RedMerets { get; private set; } = "";
    public string Notice { get; private set; } = "";
    public void PickBuyMerets() { if (CanBuyMerets) Tell("onClickBuyMerat"); }
    public void PickStarShop() { if (HasStarShop) Tell("onClickStarShop"); }

    // ---- the search over all shops

    public ITextLine Line { get; private set; }
    string before = "";
    public string Search => Line?.Text ?? before;
    public void SetSearch(string text) { before = text ?? ""; Line?.SetText(before); Moved(MarketChange.Search); }
    public void TakeLine(ITextLine line) { Line = line; line.SetText(before); }
    public IReadOnlyList<MeratChoice> Shops { get; private set; } = [];
    public int ShopAt { get; private set; }
    public void PickShop(int at) { if ((uint)at >= (uint)Shops.Count || at == ShopAt) return; ShopAt = at; Moved(MarketChange.Search); }
    public void PickSearch() => Tell("onClickSearchAll", Make([("gender", 2), ("page", 1)]));

    // ---- a page's list

    public void PickCategory(int row)
    {
        if (Page is not { } p || (uint)row >= (uint)p.Categories.Count) return;
        var c = p.Categories[row];
        // the row that is chosen folds its lower ones in and out
        if (row == p.Category) { if (c.HasLower && !c.AlwaysOpen) { p.Fold(row); Moved(MarketChange.Categories); } return; }
        Choose(p, row);
    }

    void Choose(MarketPage p, int row)
    {
        var c = p.Categories[row];
        p.Choose(row);
        p.Best = c.Best;
        (p.HasGender, p.HasJob) = c.Best ? (false, false) : Narrows(c.Id);
        p.Clear();
        turns.Clear();
        Moved(MarketChange.Categories | MarketChange.Choices | MarketChange.Page);
        AskList(p, 1);
    }

    /// <summary>What the list is asked for: the category and how it is sorted and narrowed.</summary>
    object Query(MarketPage p, int page)
    {
        var q = new List<(string, object)>
        {
            ("categoryIndex", p.CategoryId), ("gender", p.Gender), ("page", page),
        };
        if (p.Sorts.Count > 0) q.Add(("sort", Make([("sortValue", p.Sorts[p.Sort].Value)])));
        if (p.Jobs.Count > 0) q.Add(("sortJob", Make([("jobCode", p.Jobs[p.Job].Value)])));
        return Make([.. q]);
    }

    public void PickSort(int at)
    {
        if (Page is not { } p || (uint)at >= (uint)p.Sorts.Count || at == p.Sort) return;
        p.Sort = at;
        Again(p);
    }
    public void PickJob(int at)
    {
        if (Page is not { } p || (uint)at >= (uint)p.Jobs.Count || at == p.Job) return;
        p.Job = at;
        Again(p);
    }
    public void PickGender(int gender)
    {
        if (Page is not { } p || gender is < 0 or > 2 || gender == p.Gender) return;
        p.Gender = gender;
        Again(p);
    }

    /// <summary>The list is asked for once more, from its first page. The favourites have all of theirs and sort them here.</summary>
    void Again(MarketPage p)
    {
        Moved(MarketChange.Choices);
        if (p.Tab == Saved) { p.SortHere(); Moved(MarketChange.Page); }
        else if (!p.Best) Ask(p, "onChangeList", Query(p, 1));
    }

    public void PickRefresh() { if (Page is { Kind: MarketPageKind.Shop } p) Ask(p, "onClickRefresh", Query(p, 1)); }

    /// <summary>The next page or the one before.</summary>
    public void PickPage(int by) { if (Page is { } p && p.CanTurn(by)) Go(p, p.Number + by, by); }
    /// <summary>The five pages before or after the ones with a number.</summary>
    public void PickPages(int by) { if (Page is { } p && p.CanJump(by)) Go(p, p.JumpTo(by), by); }
    public void PickNumber(int number) { if (Page is { } p && number != p.Number && number >= p.FirstNumber && number <= p.LastNumber) Go(p, number, number - p.Number); }
    public void PickFirstPage() { if (Page is { Number: > 1 } p) Go(p, 1, 1); }

    readonly OnceEach turns = new();
    /// <summary>The pages an answer brought are here, further ones are asked for.</summary>
    void Go(MarketPage p, int to, int by)
    {
        if (p.Here(to))
        {
            p.Number = to;
            if (!p.Whole) Tell("onChangePage", (to - p.FirstHere) * PerPage, PerPage - 1);
            Moved(MarketChange.Page);
        }
        else
        {
            // the question for a page goes out once, however often its button is pressed, until the answer came or is given up
            turns.Expire();
            if (turns.Out(to)) return;
            turns.Clear();
            turns.Begin(to);
            Ask(p, "onChangePageRequest", to, by);
        }
    }

    // ---- an offer

    object Offer(MarketRow r, int money = 0) => Make([
        ("productOID", r.Oid),
        ("data", Make([("productOID", r.Oid), ("soldOut", r.SoldOut), ("soldOutBuyLimit", r.LimitReached), ("expired", r.Expired)])),
        ("priceType", money), ("buyBtnData", Make([("priceType", money)])),
    ]);

    /// <summary>Tries the offer on, or shows it in its own way.</summary>
    public void PickOffer(MarketRow r)
    {
        if (r == null || r.Blind) return;
        if (Tab == Basket) Tell("onClickBasketItem", r.Index); else Tell("onSelectItem", Offer(r));
    }

    /// <summary>Opens the bill, in which the purchase is confirmed.</summary>
    /// <param name="second">In the other money of an offer that has two prices.</param>
    public void PickBuy(MarketRow r, bool second = false)
    {
        if (r == null || !CanBuy(r)) return;
        if (Tab == Basket) Tell("onClickBuyBasketItem", Make([("index", r.Index)]));
        else if (MustDraw(r)) Tell("onClickRandomSalePick", Offer(r, r.PriceType));
        else Tell("onClickBuy", Offer(r, second ? r.PriceType2 : r.PriceType));
    }

    public bool CanBuy(MarketRow r) => !r.Blind && !r.Gone && !r.Locked && r.Clock is MarketClock.None or MarketClock.Ends;

    /// <summary>The offer can go into the basket: the basket is on the page's own version, and the offer is not over.</summary>
    public bool HasBasket(MarketRow r) => TabOf(Basket) != null && !r.Gone;
    /// <summary>What an offer's button plays on top of its click, when it goes down. Null for the click alone.</summary>
    public static string SoundOf(MeratSpot part) => part switch
    {
        MeratSpot.ToBasket => "PremiumShop_Cart",
        MeratSpot.Recipe or MeratSpot.Inside => "PremiumShop_Recipe",
        MeratSpot.Save => "PremiumShop_Favorite",
        MeratSpot.Report => ReportDialogController.SirenSound,
        _ => null,
    };
    public void PickToBasket(MarketRow r) { if (r != null) Tell("onClickBasket", Offer(r)); }
    public void PickRecipe(MarketRow r) { if (r is { HasRecipe: true }) Tell("onClickRecipe", r.Oid, r.ItemId); }
    public void PickInside(MarketRow r) { if (r is { HasInside: true }) Tell("onClickPreview", r.Oid, r.ItemId, 0, 0); }
    public void PickSave(MarketRow r) { if (r != null && r.SellerId.Length > 1) Tell("onClickBookMark", r.SellerId); }
    public void PickReport(MarketRow r) { if (r is { Premium: false }) Tell("onClickReport", r.Oid, r.SellerId, r.Name, r.Seller); }
    public void PickEstimate(MarketRow r) => r?.Call("funcClickCalculate", Offer(r));
    public void PickModelHouse(MarketRow r) => r?.Call("funcClickModelhouse", Offer(r));
    public void PickExtra(MarketRow r) { if (r is { Extra.Length: > 0 }) Tell("onClickExtraButton", Offer(r)); }
    public void PickBanner(int banner) { if (Page is { } p && (uint)banner < (uint)p.Banners.Count) Tell("onClickBanner", p.Banners[banner].Name); }

    // ---- the basket

    public void PickTick(MarketRow r) { if (r == null || Tab != Basket) return; r.Picked = !r.Picked; Moved(MarketChange.Rows); }
    public bool AllTicked => Page is { Rows.Count: > 0 } p && p.Rows.All(static r => r.Picked);
    public void PickTickAll()
    {
        if (Tab != Basket) return;
        bool on = !AllTicked;
        foreach (var r in Page.Rows) r.Picked = on;
        Moved(MarketChange.Rows);
    }
    public void PickRemoveLine(MarketRow r) { if (r != null && Tab == Basket) Tell("onClickRemoveBasketItem", r.Index); }
    public void PickBuyTicked()
    {
        if (Tab != Basket) return;
        var ticked = Page.Rows.Where(static r => r.Picked).ToList();
        var list = new List<(string, object)>(ticked.Count + 1) { ("length", ticked.Count) };
        for (int i = 0; i < ticked.Count; i++) list.Add((i.ToString(CultureInfo.InvariantCulture), Make([("index", ticked[i].Index)])));
        Tell("onClickBuyBasketItemAll", Make([.. list]));
    }

    // ---- the own shop

    public void PickStopSale(MarketRow r) { if (r is { State: MarketRow.OnSale }) Tell("onClickStopSale", r.Oid); }
    public void PickResale(MarketRow r) { if (r is { State: MarketRow.Stopped }) Tell("onClickReSale", r.Oid); }
    /// <summary>One that is on sale cannot be taken out: the controller says so.</summary>
    public void PickDelete(MarketRow r) { if (r != null) Tell("onClickRemove", r.Oid); }
    public void PickHistory() => Tell("onClickHistory");
    public void PickNewDesign() => Tell("onClickAddNewItem");
    /// <summary>Brings in what the designs earned: asked once, then taken.</summary>
    public void PickCollect() { if (Page is { Kind: MarketPageKind.MyShop, CanCollect: true, Collecting: not 1 } p) Tell("onClickCalculate", p.Collecting == 0); }

    // ---- the favourites

    public void PickSeller(int at)
    {
        if (Page is not { Kind: MarketPageKind.Saved } p || (uint)at >= (uint)p.Sellers.Count || at == p.Seller) return;
        p.Seller = at;
        p.Clear();
        ShowSeller(p);
        Moved(MarketChange.Categories | MarketChange.Page);
    }

    void ShowSeller(MarketPage p)
    {
        if ((uint)p.Seller >= (uint)p.Sellers.Count) { Tell("onChangeIndexSeller", "0", "", null); return; }
        var s = p.Sellers[p.Seller];
        Tell("onChangeIndexSeller", s.Id, s.Name, null);
        Tell("onGetSellerProductList", s.Id);
    }

    public void PickRemoveSeller(int at) { if (Page is { } p && (uint)at < (uint)p.Sellers.Count) Tell("onClickRemoveSeller", p.Sellers[at].Id); }
    public void PickSellerMenu(int at, double x, double y) { if (Page is { } p && (uint)at < (uint)p.Sellers.Count) Tell("onRightClickSeller", x, y, p.Sellers[at].Id, p.Sellers[at].Name); }

    // ---- the counts of the home offers

    /// <summary>The seconds until a count ends, 0 for none.</summary>
    public long Left(MarketRow r) => r != null && r.StartClock(Clock()) ? Math.Max(0, (long)Math.Ceiling(r.ClockEnd - Clock())) : 0;
    public bool Counts => Page is { } p && p.Rows.Any(static r => r.Clock != MarketClock.None);
    /// <summary>A second of a count passed since this was asked last.</summary>
    internal bool SecondsMoved()
    {
        long sum = 0;
        if (Page is { } p) foreach (var r in p.Rows) sum = sum * 31 + Left(r);
        if (sum == seconds) return false;
        seconds = sum;
        return true;
    }
    long seconds;
}
