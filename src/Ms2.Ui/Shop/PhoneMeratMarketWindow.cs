using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Shop;

/// <summary>
/// The Meret Market laid out for fingers: the shops at the right, a shop's categories left, its offers as large rows between them. A tap on
/// an offer opens its own page (PhoneMeratMarketWindow.Offer.cs) with the figure that tries it on, what it is and its buttons; nothing is
/// bought by a tap on a row. What it shows and what a tap reports are <see cref="MeratMarketView"/>'s, as for the window with a mouse.
/// </summary>
public sealed partial class PhoneMeratMarketWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2826;
    const double LeftWidth = 470, SideWidth = 280, RowHigh = 210;
    const string Boards = "uimeratmarketdialog#UIMeratMarketDialog_limited_", More = "$s_ms2godot_bag_more", Preview = "$s_ms2godot_bag_preview";
    const string Poses = "component_v1#export_avatar_control_pose_0";
    /// <summary>The pictures the window needs, loaded before it opens.</summary>
    public static readonly string[] Pictures =
    [
        PhoneBagWindow.MeratPicture, PageBack, PageOn, Boards + "*",
        .. Enumerable.Range(1, MeratMarketWindow.Poses).Select(static i => Poses + Id(i)),
        .. new[] { 3, 9 }.Select(static c => ShopController.CurrencyIcon(c, 0, true).Icon).Where(static n => n.Length > 0),
    ];

    readonly PhoneArea tabs, left, goods;
    /// <summary>The list beside the categories, and on a page that has none.</summary>
    readonly PhoneRect beside, whole;
    public MeratMarketView View { get; } = new();
    public override WindowView Shown => View;
    public PhoneArea Goods => goods;
    /// <summary>The page of one offer.</summary>
    public PhoneArea Offer => offer;
    public PhoneArea Categories => left;

    public PhoneMeratMarketWindow(PhoneKit kit) : base(kit)
    {
        int g = M.Gap, side = Math.Max(M.S(SideWidth), M.Button), list = M.S(LeftWidth), person = M.S(980);
        tabs = AddArea("tabs", Inside.Right - side, side, true);
        int room = tabs.Box.X - g - Inside.X;
        left = AddArea("categories", Inside.X, list, true);
        goods = AddArea("goods", Inside.X + list + g, room - list - g, true);
        beside = goods.Box;
        whole = beside with { X = Inside.X, W = room };
        figure = AddArea("figure", Inside.X, person, true);
        offer = AddArea("offer", Inside.X + person + g, room - person - g, true);
        View.Moved = Changes;
        Take(View);
        CloseEdges = CloseEdges with { X = tabs.Box.X, W = side };
        Place(true);
    }

    public override void Start()
    {
        SetTitle(T("$s_meratmarket_title"), PhoneBagWindow.MeratPicture);
        SearchHint = Head("shop_input_search");
        ShowMoney();
        MarkAll();
    }

    /// <summary>The first line of what the mouse's window tells about a part: its name.</summary>
    string Head(string tooltip)
    {
        string all = PhoneMarkup.Lines(T("$s_meratmarket_tooltip_" + tooltip));
        int end = all.IndexOf('\n');
        return end < 0 ? all : all[..end];
    }
    string Btn(string name) => PhoneMarkup.Text(T("$s_meratmarket_btn_" + name));

    // ---- what is shown

    MarketPage shown;
    int filled = -1, number;

    void Changes(MarketChange what)
    {
        if ((what & MarketChange.Tabs) != 0) Mark(tabs);
        if ((what & (MarketChange.Tabs | MarketChange.Page)) != 0)
        {
            var p = View.Page;
            if (p != shown || p != null && (filled != p.Fill || number != p.Number))
            {
                if (PopupName != null) ClosePopup();
                if (p != shown || p.Kind is not (MarketPageKind.Basket or MarketPageKind.MyShop)) goods.List.Scroll.Jump(0);
                if (p != shown) left.List.Scroll.Jump(0);
                if (p != shown || p.Kind != MarketPageKind.Basket) open &= p == shown;
            }
            (shown, filled, number) = (p, p?.Fill ?? -1, p?.Number ?? 0);
            // a newer answer of the same page brings the offer as it is now; what is not in the list any more was bought out or taken out of the basket
            if (chosen != null && !Holds(chosen)) { chosen = View.Page is { } now ? now.Rows.Concat(now.Second).FirstOrDefault(r => r.Oid == chosen.Oid && r.Oid.Length > 0) : null; open &= chosen != null; }
            Place();
        }
        if ((what & MarketChange.Categories) != 0) { Place(); Mark(left); }
        if ((what & (MarketChange.Page | MarketChange.Rows | MarketChange.Choices | MarketChange.Categories | MarketChange.Clock)) != 0) { Mark(goods); if (open) Mark(offer); }
        if ((what & MarketChange.Wallet) != 0) { ShowMoney(); Mark(tabs); }
        if ((what & (MarketChange.Preview | MarketChange.Icons)) != 0) { if (open) Mark(figure); Mark(goods); }
        if ((what & MarketChange.Search) != 0) SearchTyped();
    }

    bool Holds(MarketRow r) => View.Page is { } p && (p.Rows.Contains(r) || p.Second.Contains(r));

    /// <summary>The list with its categories, or the page of an offer.</summary>
    void Place(bool first = false)
    {
        bool narrow = View.Page is { } p && HasLeft(p), alone = open || !narrow;
        var list = narrow ? beside : whole;
        if (first || goods.Hidden != open || left.Hidden != alone || goods.Box != list)
        {
            (left.Hidden, goods.Hidden, figure.Hidden, offer.Hidden, goods.Box) = (alone, open, !open, !open, list);
            // the wallet and the search stand over the wide area that shows, but the title keeps its room
            var wide = open ? offer.Box : beside;
            MoneyEdges = new PhoneRect(wide.X, 0, (wide.W - M.Gap) / 2, M.Button);
            SearchEdges = new PhoneRect(MoneyEdges.Right + M.Gap, 0, wide.Right - MoneyEdges.Right - M.Gap, M.Button);
            Mark(Frame); Mark(Bar);
            PlacesChanged();
        }
        Mark(left); Mark(goods); Mark(figure); Mark(offer);
    }

    void ShowMoney()
    {
        var money = new List<PhoneMoney>(2) { Money("blue", 3, View.BlueMerets) };
        if (View.HasRed) money.Add(Money("red", 9, View.RedMerets));
        SetMoney(money);
        PhoneMoney Money(string name, int kind, string html) => new(name, ShopController.CurrencyIcon(kind, 0, true).Icon, PhoneMarkup.Text(html).Trim(), () => { if (View.CanBuyMerets) View.PickBuyMerets(); });
    }

    // ---- the search

    public int SearchTextSize => M.S(42);
    /// <summary>The search field came or went.</summary>
    public Action PlacesChanged = static () => { };
    protected override void SearchTapped() => View.Line?.Focus(true);
    protected override void SearchCleared() => View.SetSearch("");
    public void SearchTyped() => ShowSearch(View.Search, View.Line is { Focused: true });
    protected override bool LeaveSearch()
    {
        if (View.Line is { Focused: true } line) { line.Focus(false); return true; }
        if (!open) return false;
        CloseOffer();
        return true;
    }
    /// <summary>Enter on the keyboard: the field is left, and what is written in it is looked for.</summary>
    public void Seek()
    {
        View.Line?.Focus(false);
        View.PickSearch();
    }

    // ---- the areas

    protected override void Build(PhoneArea area)
    {
        if (area.Hidden) return;
        if (area == tabs) BuildTabs();
        else if (area == left) BuildLeft();
        else if (area == goods) BuildGoods();
        else if (area == figure) BuildFigure();
        else if (area == offer) BuildOffer();
    }

    void BuildTabs()
    {
        var cells = new List<PhoneKit.Cell>();
        int active = -1;
        foreach (var t in View.TabList)
        {
            if (!t.Visible) continue;
            int tab = t.Index;
            if (tab == View.Tab) active = cells.Count;
            string label = PhoneMarkup.Text(T(t.Label));
            if (label.Trim().Length == 0) label = PhoneMarkup.Lines(T(t.Tooltip)).Split('\n')[0];
            cells.Add(new("tab " + Id(tab), label, () => { LeaveSearch(); View.PickTab(tab); }));
        }
        if (View.HasStarShop) cells.Add(new("star shop", Head("tab_starshop"), View.PickStarShop));
        if (View.CanBuyMerets) cells.Add(new("buy merets", Btn("buy_merat"), View.PickBuyMerets));
        Kit.Column(tabs, "tabs", tabs.Box.Less(M.CellGap), Math.Max(M.S(130), M.Button) + M.RowGap, cells, active);
    }

    /// <summary>What a page is narrowed with: its categories or designers; for the own shop what it earned and its buttons.</summary>
    void BuildLeft()
    {
        left.List.Clear();
        (left.List.Bar, left.List.View, left.List.Content) = (default, default, 0);
        if (View.Page is not { } p) return;
        if (p.Kind == MarketPageKind.Saved) { BuildSellers(p); return; }
        if (HasCategories(p)) { BuildCategories(p); return; }
        if (p.Kind != MarketPageKind.MyShop) return;
        BuildEarned(p, ContentOf(left));
        var cells = Actions(p);
        var foot = FootOf(left);
        for (int i = 0; i < cells.Count; i++)
            Kit.ButtonRow(left.Parts, "action " + Id(i), foot with { Y = foot.Y - (cells.Count - 1 - i) * (foot.H + M.Gap) }, [cells[i]], M.S(40));
    }

    /// <summary>A page with nothing to choose from has the whole width for its list.</summary>
    static bool HasLeft(MarketPage p) => HasCategories(p) || p.Kind is MarketPageKind.Saved or MarketPageKind.MyShop;
    static bool HasCategories(MarketPage p) => p.Kind == MarketPageKind.Shop && p.Categories.Count > 0;

    void BuildCategories(MarketPage p)
    {
        var l = left.List;
        int high = Rows(l, left.Box.Less(M.Gap), M.Button, p.ShownCategories.Count);
        for (int i = 0; i < p.ShownCategories.Count; i++)
        {
            int row = p.ShownCategories[i], inset = Math.Min(3, p.Categories[row].Depth) * M.S(36);
            var c = p.Categories[row];
            bool on = row == p.Category;
            var part = Card("category " + Id(c.Id), new PhoneRect(inset, i * l.Row, l.View.W - inset, high), () => View.PickCategory(row), on ? PhoneLook.CardOn : c.Depth == 0 ? PhoneLook.CardHead : PhoneLook.Card);
            part.Chosen = on;
            int sign = c.HasLower && !c.AlwaysOpen ? M.S(34) : 0;
            Kit.Put(part, PhoneMarkup.Text(T(c.Name)), M.S(40), PhoneKit.White, part.Box.X + M.S(22), part.Box.Y + high / 2, part.Box.W - M.S(44) - sign);
            if (sign > 0 && !p.IsOpen(row)) part.Icons.Add(new PhoneIcon(PhoneKit.Next, new PhoneRect(part.Box.Right - M.S(16) - sign, part.Box.Y + (high - sign) / 2, sign, sign), PhoneKit.InField));
            l.Parts.Add(part);
        }
        Barred(left);
    }

    void BuildSellers(MarketPage p)
    {
        var l = left.List;
        int g = M.Gap, high = Rows(l, left.Box.Less(M.Gap), Math.Max(M.S(150), M.Tap), p.Sellers.Count), pic = high - 2 * g;
        for (int i = 0; i < p.Sellers.Count; i++)
        {
            int at = i;
            var s = p.Sellers[i];
            var part = Card("seller " + s.Id, new PhoneRect(0, i * l.Row, l.View.W, high), () => View.PickSeller(at), i == p.Seller ? PhoneLook.CardOn : PhoneLook.Card);
            (part.Chosen, part.Key) = (i == p.Seller, s.Id);
            if (s.Picture.Length > 0) part.Icons.Add(new PhoneIcon(s.Picture, new PhoneRect(g, part.Box.Y + g, pic, pic)));
            // the name is what a player gave: it is never read as markup
            Kit.Put(part, s.Name, M.S(40), PhoneKit.White, pic + 2 * g, part.Box.Y + high / 2, l.View.W - pic - 3 * g, cut: true);
            l.Parts.Add(part);
        }
        Barred(left);
    }
}
