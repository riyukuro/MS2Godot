using System.Collections;
using System.Globalization;
using Ms2.Avm2;

namespace Ms2.Ui.Shop;

/// <summary>What the controller shows: the same calls the movie gets, each taken into the page it is for.</summary>
public sealed partial class MeratMarketView
{
    static readonly Dictionary<string, object> nothing = new();
    /// <summary>The members of what a call brings.</summary>
    internal static IReadOnlyDictionary<string, object> Bag(object o) => o switch
    {
        IReadOnlyDictionary<string, object> d => d,
        AsObject a => a.DynamicKeys.ToDictionary(static k => k, k => a.GetDynamic(k)),
        _ => nothing,
    };
    static IEnumerable<object> Each(object o) => o switch { AsArray a => a.Items, string => [], IEnumerable e => e.Cast<object>(), _ => [] };
    static string S(IReadOnlyDictionary<string, object> of, string key) => of.TryGetValue(key, out var v) && !Rt.IsNullish(v) ? v as string ?? Rt.ToString(v) ?? "" : "";
    static int I(IReadOnlyDictionary<string, object> of, string key, int none = 0) => of.TryGetValue(key, out var v) && !Rt.IsNullish(v) ? Number(v) : none;
    static bool B(IReadOnlyDictionary<string, object> of, string key) => of.TryGetValue(key, out var v) && !Rt.IsNullish(v) && Rt.ToBoolean(v);
    static int Number(object v) => v is IConvertible and not string ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : int.TryParse(Rt.ToString(v), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 0;
    static string Word(object v) => Rt.IsNullish(v) ? "" : v as string ?? Rt.ToString(v) ?? "";
    static List<MarketRow> Offers(object rows) => [.. Each(rows).Select(static r => new MarketRow(Bag(r)))];
    static MeratChoice[] Choices(object list, string value) => [.. Each(list).Select(Bag).Select(b => new MeratChoice(S(b, "label"), I(b, value)))];

    /// <summary>A call of the controller; <paramref name="target"/> is a page of this view, or the window itself.</summary>
    public object Take(object target, string method, object[] args)
    {
        if (method == "getSearchAllData") return Make([("findWord", Search), ("dropDownData", Make([("tabIndex", (uint)ShopAt < (uint)Shops.Count ? Shops[ShopAt].Value : 0)]))]);
        var changed = target is MarketPage page ? OnPage(page, method, args) : OnWindow(method, args);
        if (changed != MarketChange.None) Moved(changed);
        return null;
    }

    MarketChange OnWindow(string method, object[] a)
    {
        switch (method)
        {
            case "initData": Start(Bag(a[0])); return MarketChange.None;
            case "updateBlueMerat": BlueMerets = Word(a[0]); return MarketChange.Wallet;
            case "updateRedMerat": RedMerets = Word(a[0]); return MarketChange.Wallet;
            case "updateStarShop": HasStarShop = Rt.ToBoolean(a[0]); return MarketChange.Tabs;
            case "appendLimitedTab": AddTabs(a[0], Number(a[1])); return MarketChange.Tabs;
            case "appendTab": AddTabs(a[0], tabs.Count); return MarketChange.Tabs;
            case "setVisibleLimitedTab": if (TabOf(Sets) is { } sets) sets.Visible = Rt.ToBoolean(a[0]); return MarketChange.Tabs;
            case "changeTab": ShowTab(Number(a[0])); return MarketChange.None;
            case "changeTabToSearch": ToSearch(); return MarketChange.None;
            case "searchFromItemLink": Follow(a[0]); return MarketChange.None;
            case "initDataTo": Begin(a[0] as MarketPage, Bag(a[1])); return MarketChange.None;
            case "buildBanners": if (pages[Home] is not { } home) return MarketChange.None; home.Banners = BannersOf(a[0]); return MarketChange.Page;
            case "updateProductIcon": return Page is { } shown ? OnPage(shown, method, a) : MarketChange.None;
            case "onProcessKey": Key(Word(a[0]) == "onEnterKey"); return MarketChange.None;
        }
        return MarketChange.None;
    }

    /// <summary>Enter searches when the line of the search is written in; Tab goes in and out of it.</summary>
    public Action<bool> Key = static _ => { };

    void Start(IReadOnlyDictionary<string, object> d)
    {
        tabs.Clear();
        AddTabs(d.GetValueOrDefault("arrTab"), 0);
        HasRed = B(d, "useRedMerat");
        HasDesigners = B(d, "useUgcMarket");
        HasStarShop = B(d, "useStarShop");
        (BlueMerets, RedMerets, Notice) = (S(d, "blueMerat"), S(d, "redMerat"), S(d, "notice"));
        Shops = Choices(d.GetValueOrDefault("dpDropDownSearch"), "tabIndex");
        ShopAt = 0;
        Figure.Start([.. Each(d.GetValueOrDefault("skinColors")).Select(Bag).Select(static c => new MarketSkin(U(c, "color0"), U(c, "color1"), U(c, "visibleColor")))], S(d, "radio1Label"), S(d, "radio2Label"));
        Moved(MarketChange.Tabs | MarketChange.Wallet | MarketChange.Search | MarketChange.Preview);
        ShowTab(I(d, "selectedTabIndex"));
        static uint U(IReadOnlyDictionary<string, object> of, string key) => of.TryGetValue(key, out var v) && !Rt.IsNullish(v) ? (uint)Rt.ToNumber(v) : 0;
    }

    void AddTabs(object list, int at)
    {
        foreach (var t in Each(list).Select(Bag))
        {
            var tab = new MarketTab(I(t, "tabIndex"), S(t, "label"), S(t, "tooltip"), KindOf(S(t, "pageCls"))) { Visible = B(t, "visible") };
            tabs.RemoveAll(o => o.Index == tab.Index);
            tabs.Insert(Math.Clamp(at++, 0, tabs.Count), tab);
        }
    }

    static MarketPageKind KindOf(string page) => page[(page.LastIndexOf('_') + 1)..] switch
    {
        "newbm" => MarketPageKind.Cards, "home" => MarketPageKind.Home, "myshop" => MarketPageKind.MyShop, "bookmark" => MarketPageKind.Saved,
        "basket" => MarketPageKind.Basket, "limited" => MarketPageKind.Sets, "search" => MarketPageKind.Search, _ => MarketPageKind.Shop,
    };

    static MarketBannerPicture[] BannersOf(object list) => [.. Each(list).Select(Bag).Select(static b => new MarketBannerPicture(S(b, "name")) { Picture = S(b, "imgpath") })];

    /// <summary>A page's own data, the first time its tab opens; then the page asks for its first list.</summary>
    void Begin(MarketPage p, IReadOnlyDictionary<string, object> d)
    {
        if (p == null) return;
        p.Sorts = Choices(d.GetValueOrDefault("dpDropDownSort"), "sortValue");
        p.Sort = I(d, "dpDropDownSortSelectedIndex");
        p.Jobs = Choices(d.GetValueOrDefault("dpDropDownJob"), "jobCode");
        p.Job = I(d, "dpDropDownJobSelectedIndex");
        if (d.TryGetValue("genderData", out var g)) p.Gender = I(Bag(g), "selectGender", 2);
        switch (p.Kind)
        {
            case MarketPageKind.Home: (p.Banners, p.BannerTime) = (BannersOf(d.GetValueOrDefault("banners")), I(d, "homeBannerShowTick")); break;
            case MarketPageKind.Basket: p.SetWhole(Offers(d.GetValueOrDefault("arrItems"))); break;
            case MarketPageKind.Search:
                (p.HasGender, p.HasJob) = (true, true);
                // where a shop has its categories stands what the page is
                p.SetCategories([new MarketCategory(0, "$s_meratmarket_search_category", 0, false, false)]);
                p.Choose(0);
                break;
            case MarketPageKind.Saved:
                (p.HasGender, p.MostSellers) = (true, I(d, "sellerMax"));
                TakeSellers(p, d.GetValueOrDefault("arrSeller"));
                break;
        }
        Moved(MarketChange.Categories | MarketChange.Choices | MarketChange.Page);
        if (d.TryGetValue("searchItemLinkData", out var link)) Follow(p, link);
        else if (p.Kind == MarketPageKind.Shop && p.Categories.Count > 0) Choose(p, 0);
    }

    // ---- a search that comes from outside the window

    /// <summary>A link in the chat, an item's own search: the page it is for opens with its answer.</summary>
    void Follow(object link)
    {
        int tab = I(Bag(link), "selectedTab");
        if (TabOf(tab) == null) return;
        if (tab != Tab)
        {
            bool first = pages[tab] == null;
            ShowTab(tab, false);
            // a page that opens for the first time got the search with its data
            if (first) return;
        }
        Follow(pages[tab], link);
    }

    void Follow(MarketPage p, object link)
    {
        var d = Bag(link);
        string text = S(d, "searchText");
        bool asks = text.Length > 0 || S(d, "marketSN").Length > 0;
        if (text.Length > 0) SetSearch(text);
        int row = I(d, "selectedCategoryIndex", -1);
        if (p.Categories.Count > 0)
        {
            row = Math.Clamp(row, 0, p.Categories.Count - 1);
            if (!asks) { Choose(p, row); return; }
            p.Choose(row);
            p.Best = false;
            (p.HasGender, p.HasJob) = Narrows(p.CategoryId);
            Tell("onChangeCategoryOnly", p.CategoryId);
        }
        p.Clear();
        Moved(MarketChange.Categories | MarketChange.Choices | MarketChange.Page);
        if (asks) Ask(p, "onSearchItemLink", link);
    }

    void ToSearch()
    {
        if (Search.Trim().Length == 0 && pages[Found] == null) return;
        if (Tab != Found) ShowTab(Found, false);
        if (Page is { } p) { (asked, waits) = (p, true); p.Clear(); }
        Moved(MarketChange.Page);
    }

    // ---- a page

    MarketChange OnPage(MarketPage p, string method, object[] a)
    {
        var changed = Change(p, method, a);
        return p == Page ? changed : MarketChange.None;
    }

    MarketChange Change(MarketPage p, string method, object[] a)
    {
        switch (method)
        {
            case "buildCategoryList":
                p.SetCategories([.. Each(a[0]).Select(Bag).Select(static c => new MarketCategory(I(c, "id"), S(c, "name"), I(c, "depth"), B(c, "alwaysOpen"), B(c, "bestPage")) { Symbol = S(c, "symbol") })]);
                return MarketChange.Categories;
            case "buildItemList":
                turns.Clear();
                if (p == asked) waits = false;
                if (a.Length > 3 && !p.Best)
                {
                    var info = Bag(a[3]);
                    p.SetPart(Offers(a[0]), Number(a[1]), I(info, "curPage", 1), B(info, "isEndPage"));
                }
                else if (a.Length > 3) p.SetPart(Offers(a[0]), Number(a[1]), 1, true);
                else
                {
                    var all = Offers(a[0]);
                    // the own shop has its newest design on top
                    if (p.Kind == MarketPageKind.MyShop) all.Reverse();
                    p.SetWhole(all);
                }
                return MarketChange.Page;
            case "buildHomeItemList":
                if (p == asked) waits = false;
                var both = Bag(a[0]);
                p.SetWhole(Offers(both.GetValueOrDefault("arr")), Offers(both.GetValueOrDefault("arr1")));
                return MarketChange.Page;
            case "buildPage": p.SetPage(Offers(a[0])); return MarketChange.Page;
            case "updateNoticeText": p.Empty = Word(a[0]); return MarketChange.Page;
            case "setBanner":
                foreach (var b in p.Banners) if (b.Name == Word(a[0])) b.Picture = Word(a[1]);
                return MarketChange.Rows;
            case "updateBg":
                var ground = Bag(a[0]);
                (p.Find(S(ground, "productOID")) ?? ((uint)Number(a[1]) < (uint)p.Rows.Count ? p.Rows[Number(a[1])] : null))?.Take(ground);
                return MarketChange.Rows;
            case "updateItemData":
            case "updateProductIcon":
                var newer = Bag(a[0]);
                p.Find(S(newer, "productOID"))?.Take(newer);
                return MarketChange.Rows;
            case "counter": p.Counter = Word(a[0]); return MarketChange.Rows;
        }
        return p.Kind switch { MarketPageKind.MyShop => OnMyShop(p, method, a), MarketPageKind.Basket => OnBasket(p, method, a), MarketPageKind.Saved => OnSaved(p, method, a), _ => MarketChange.None };
    }

    static MarketChange OnMyShop(MarketPage p, string method, object[] a)
    {
        switch (method)
        {
            case "initData":
            case "updateData":
                var d = Bag(a[0]);
                (p.About, p.Earned, p.CanCollect) = (S(d, "notice"), S(d, "calcMerat"), B(d, "enableCalculate"));
                break;
            case "changeCollectState": (p.Collecting, p.CollectText) = (Number(a[0]), Word(a[1])); break;
            case "changeState": p.Find(Word(a[1]))?.Take(Bag(a[0])); break;
            case "registerItemComplete": p.Rows.Insert(0, new MarketRow(Bag(a[0]))); p.SetWhole(p.Rows); return MarketChange.Page;
            case "removeItemComplete": string uid = Word(a[0]); p.Rows.RemoveAll(r => r.Uid == uid); p.SetWhole(p.Rows); return MarketChange.Page;
            default: return MarketChange.None;
        }
        return MarketChange.Rows;
    }

    static MarketChange OnBasket(MarketPage p, string method, object[] a)
    {
        switch (method)
        {
            case "addBasket": p.Rows.Add(new MarketRow(Bag(a[0]))); break;
            case "updateBasket":
                var line = Bag(a[0]);
                if (p.Rows.Find(r => r.Index == I(line, "index") && r.Oid == S(line, "productOID")) is not { } row) return MarketChange.None;
                row.Replace(line);
                return MarketChange.Rows;
            case "removeBasket":
                int at = Number(a[1]);
                if (p.Rows.RemoveAll(r => r.Index == at && r.Oid == Word(a[0])) == 0) return MarketChange.None;
                // the lines behind it moved up in the controller's list too
                foreach (var r in p.Rows) if (r.Index > at) r.MoveUp();
                break;
            default: return MarketChange.None;
        }
        p.SetWhole(p.Rows);
        return MarketChange.Page;
    }

    MarketChange OnSaved(MarketPage p, string method, object[] a)
    {
        switch (method)
        {
            case "updateProfile":
                var picture = Bag(a[0]);
                foreach (var s in p.Sellers) if (s.Id == S(picture, "charSN")) s.Picture = S(picture, "imgpath");
                return MarketChange.Categories;
            case "buildSellerList": TakeSellers(p, a[0]); return MarketChange.Categories | MarketChange.Page;
            case "addSellerComplete":
                var added = SellerOf(Bag(a[0]));
                p.Sellers = [.. p.Sellers.Where(s => s.Id != added.Id), added];
                if (p.Seller < 0) { p.Seller = 0; FillSeller(p, a[1]); Tell("onChangeIndexSeller", added.Id, added.Name, null); }
                return MarketChange.Categories | MarketChange.Page;
            case "buildSellerItemList":
                if ((uint)p.Seller >= (uint)p.Sellers.Count || p.Sellers[p.Seller].Id != Word(a[0])) return MarketChange.None;
                FillSeller(p, a[1]);
                return MarketChange.Page;
            case "removeSellerComplete":
                string chosen = (uint)p.Seller < (uint)p.Sellers.Count ? p.Sellers[p.Seller].Id : "", gone = Word(a[0]);
                p.Sellers = [.. p.Sellers.Where(s => s.Id != gone)];
                if (chosen == gone) { p.Seller = p.Sellers.Count > 0 ? 0 : -1; p.Clear(); ShowSeller(p); }
                else p.Seller = IndexOf(p.Sellers, chosen);
                return MarketChange.Categories | MarketChange.Page;
        }
        return MarketChange.None;
    }

    static void FillSeller(MarketPage p, object rows) { p.SetWhole(Offers(rows)); p.SortHere(); }

    static MarketSeller SellerOf(IReadOnlyDictionary<string, object> s) => new(S(s, "charSN"), S(s, "name"), S(s, "tooltip")) { Picture = S(s, "imgpath") };
    static int IndexOf(IReadOnlyList<MarketSeller> list, string id) { for (int i = 0; i < list.Count; i++) if (list[i].Id == id) return i; return -1; }

    /// <summary>The list of the saved designers anew: the chosen one stays. None is chosen by itself.</summary>
    void TakeSellers(MarketPage p, object rows)
    {
        string chosen = (uint)p.Seller < (uint)p.Sellers.Count ? p.Sellers[p.Seller].Id : "";
        p.Sellers = [.. Each(rows).Select(Bag).Select(SellerOf)];
        p.Seller = IndexOf(p.Sellers, chosen);
        if (p.Seller >= 0) return;
        p.Clear();
        ShowSeller(p);
    }
}
