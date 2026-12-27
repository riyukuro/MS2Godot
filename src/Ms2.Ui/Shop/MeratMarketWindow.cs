using Ms2.Ui.Hud;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Shop;

public enum MeratSpot
{
    None, Body, Bar, Close, Up, Down, Thumb, Track,
    Tab, StarShop, Shop, ShopRow, Search, Magnifier, BuyMerets,
    Category, Refresh, Sort, SortRow, Job, JobRow, Gender, First, Before, Next, Number,
    Offer, Needs, Buy, Buy2, ToBasket, Estimate, Recipe, Inside, Save, House, Report, Extra, Luck, Banner,
    TickAll, Tick, Remove, BuyTicked,
    StopSale, Resale, Delete, NewDesign, Collect, History, Seller, SellerOff,
    Turn, Model, Coloring, BuyWorn, OwnClothes, Bare, Skin, Pose, Ground, Worn, WornOff, Play, Rewind, Seek, HouseShown,
}

/// <summary>
/// The Meret Market for a mouse, in the places of the original's: the figure left, the tabs over the page right of it, the merets under
/// all. What it shows and what a press reports are <see cref="MeratMarketView"/>'s.
/// </summary>
public sealed partial class MeratMarketWindow : PlacedWindow
{
    public const double W = 1575, H = 880;
    /// <summary>The page, and the offers of a page that has a list left of them.</summary>
    public const double PageX = 470, PageY = 135, ItemsX = PageX + 159, ItemsY = PageY + 11;
    public const double TabsX = 470, TabsY = 63, TabWidth = 160, HomeTab = 68, TabGap = 4, TabHeight = 70, SmallTabsX = 1382, SmallTab = 60;
    public const double ShopX = 1085, ShopY = 14, ShopWidth = 154, FieldHeight = 30, SearchX = 1243, SearchWidth = 273.6, TextX = 5, TextY = 4, GoX = 1490, GoY = 17, GoWidth = 24, GoHeight = 25;
    public const double ChoiceHeight = 26;

    // the offers
    public const int Columns = 6, CardColumns = 2;
    public const double ListX = ItemsX + 5, ListY = ItemsY + 39, ListWidth = 920, ListHeight = 564, TileWidth = 150, TileHeight = 184, TileX = 154, TileY = 188;
    const int BoardRows = 2;
    public const double BestX = PageX + 164, BestY = PageY + 46, SecondY = PageY + 5 + 460;
    public const double CardsX = PageX + 8, CardsY = PageY + 8, CardsWidth = 1078, CardsHeight = 604, CardWidth = 538, CardHeight = 301, CardX = 539, CardY = 302;
    public const double HomeX = PageX + 10, HomeY = PageY + 277, HomeWidth = 1074, HomeHeight = 376, BannerX = PageX + 8, BannerY = PageY + 8, BannerWidth = 1078, BannerHeight = 227;
    public const int HomeColumns = 7;
    public const double Turn = 36, NumberWidth = 50;
    // the list left of them
    public const double CategoryX = PageX + 2, CategoryY = PageY + 4, CategoryWidth = 142, CategoryHeight = 31, CategoriesHigh = 651, CategoryBarX = PageX + 148;
    public const double SellerWidth = 156, SellerHeight = 49;
    // the basket and the own shop
    public const double LineX = PageX + 8, BasketY = PageY + 72, BasketWidth = 525, LineHeight = 97, LinesWidth = 1051, BasketHigh = 580, OwnY = PageY + 107, OwnHigh = 483, LineBarX = PageX + 1061, BarWide = 24, Arrow = 25;

    /// <summary>The number of the first offer of a page's second list.</summary>
    public const int SecondFrom = 1000;

    static readonly PressSounds sounds = PressSounds.Of(
        (MeratSpot.None, "nothing"), (MeratSpot.Body, "the panel"), (MeratSpot.Bar, "the title bar"), (MeratSpot.Track, "the bar's groove"),
        (MeratSpot.Search, "a text field"), (MeratSpot.Turn, "the character"), (MeratSpot.Needs, "a cover with a text"),
        (MeratSpot.Ground, "a slider"), (MeratSpot.Seek, "a slider"));

    public MeratMarketView View { get; }

    public MeratMarketWindow(MeratMarketView view) : base(3)
    {
        View = view;
        view.CentredSize = (W, H);
        view.Moved = Moved;
        view.Back = Back;
        Categories.Bar.Place(CategoryBarX, CategoryY, 8, 0, CategoriesHigh);
        Categories.Bar.MinThumb = 32;
        Offers.Hide(); Categories.Hide(); Second.Hide();
    }

    public RowList Offers => Lists[0];
    public RowList Categories => Lists[1];
    /// <summary>The second list of what the designers' shop recommends.</summary>
    public RowList Second => Lists[2];
    public override double Width => W;
    public override double Height => H;
    public override double BarHeight => 55;
    public override PressSounds Sounds => sounds;
    public static PressSounds PartSounds => sounds;

    // ---- what changed

    public enum Drop { None, Shop, Sort, Job }
    public Drop Dropped { get; private set; }
    /// <summary>Marks of the window's own: the figure's picture and what is around it, and the counts of the home's offers.</summary>
    public const PlacedMarks Figure = PlacedMarks.Own, Clocks = (PlacedMarks)((int)PlacedMarks.Own << 1), Money = (PlacedMarks)((int)PlacedMarks.Own << 2);
    int filled = -1;
    MarketPage shown;

    void Moved(MarketChange what)
    {
        var m = PlacedMarks.States;
        if ((what & (MarketChange.Tabs | MarketChange.Page)) != 0)
        {
            Dropped = Drop.None;
            page = new();
            Fill();
            m |= PlacedMarks.Content | PlacedMarks.Scrolled | PlacedMarks.Search;
        }
        if ((what & MarketChange.Categories) != 0) { FillCategories(); m |= PlacedMarks.Content | PlacedMarks.Scrolled; }
        if ((what & MarketChange.Choices) != 0) m |= PlacedMarks.Content;
        if ((what & MarketChange.Rows) != 0) { Offers.MarkAll(); Second.MarkAll(); m |= PlacedMarks.Content | PlacedMarks.Scrolled; }
        if ((what & MarketChange.Wallet) != 0) m |= Money;
        if ((what & (MarketChange.Preview | MarketChange.Icons)) != 0) m |= Figure;
        if ((what & MarketChange.Search) != 0) m |= PlacedMarks.Search;
        if ((what & MarketChange.Clock) != 0) m |= Clocks;
        Relay(m);
    }

    /// <summary>The figure is to be drawn again.</summary>
    public void Relook() => Relay(Figure);

    void Fill()
    {
        var p = View.Page;
        bool other = p != shown || p != null && filled != p.Fill;
        if (p != shown) FillCategories();
        (shown, filled) = (p, p?.Fill ?? -1);
        Second.Hide();
        if (p == null) { Offers.Hide(); return; }
        int count = Grouped(p.ShownCount, ColumnsOf(p));
        Offers.Bar.Place(0, 0, 0, 0, 0);
        switch (p.Kind)
        {
            case MarketPageKind.Home: Offers.Place(HomeX, HomeY, HomeWidth, HomeHeight); Offers.SetRows(count, TileY); break;
            case MarketPageKind.Cards or MarketPageKind.Sets: Offers.Place(CardsX, CardsY, CardsWidth, CardsHeight); Offers.SetRows(count, CardY); break;
            case MarketPageKind.Basket:
                Offers.Place(LineX, BasketY, LinesWidth, BasketHigh);
                Offers.Bar.Place(LineBarX, BasketY + 1, BarWide, Arrow, BasketHigh - 1 - 2 * Arrow);
                Offers.SetRows(count, LineHeight);
                break;
            case MarketPageKind.MyShop:
                Offers.Place(LineX, OwnY, LinesWidth, OwnHigh);
                Offers.Bar.Place(LineBarX, OwnY + 1, BarWide, Arrow, OwnHigh - 1 - 2 * Arrow);
                Offers.SetRows(count, LineHeight);
                break;
            default:
                Offers.Place(p.Best ? BestX : ListX, p.Best ? BestY : ListY, ListWidth, p.Two ? BoardRows * TileY : ListHeight);
                // two boards show their empty places too
                Offers.SetRows(p.Two ? Math.Max(BoardRows, count) : count, TileY);
                if (p.Two) { Second.Place(BestX, SecondY, ListWidth, TileHeight); Second.SetRows(Math.Max(1, Grouped(p.Second.Count, Columns)), TileY); }
                break;
        }
        if (other && p.Kind is not (MarketPageKind.Basket or MarketPageKind.MyShop)) Offers.Bar.MoveTo(0);
        static int Grouped(int n, int by) => (n + by - 1) / by;
    }

    public static int ColumnsOf(MarketPage p) => p.Kind switch
    {
        MarketPageKind.Home => HomeColumns, MarketPageKind.Cards or MarketPageKind.Sets or MarketPageKind.Basket => CardColumns, MarketPageKind.MyShop => 1, _ => Columns,
    };

    void FillCategories()
    {
        var p = View.Page;
        if (p?.Kind == MarketPageKind.Saved)
        {
            Categories.Place(CategoryX, CategoryY, SellerWidth, 13 * SellerHeight);
            Categories.Bar.Place(CategoryBarX, CategoryY, 8, 0, 13 * SellerHeight);
            Categories.SetRows(p.Sellers.Count, SellerHeight);
        }
        else if (p is { Kind: MarketPageKind.Shop or MarketPageKind.Search, Categories.Count: > 0 })
        {
            Categories.Place(CategoryX, CategoryY, CategoryWidth, CategoriesHigh);
            Categories.Bar.Place(CategoryBarX, CategoryY, 8, 0, CategoriesHigh);
            Categories.SetRows(p.ShownCategories.Count, CategoryHeight);
        }
        else Categories.Hide();
    }

    public Place? PlaceOf(MeratSpot part, int index) => PlaceOf(new PlaceHit((int)part, index));
    /// <summary>The offer a place's number stands for.</summary>
    public MarketRow RowOf(int index) => View.Page is not { } p ? null : index < SecondFrom ? p.At(index) : (uint)(index - SecondFrom) < (uint)p.Second.Count ? p.Second[index - SecondFrom] : null;

    // ---- the places

    void Put(PlaceList into, MeratSpot part, int index, double x, double y, double w, double h, long thing = 0, bool off = false, bool pad = true, bool finger = true) =>
        into.Add((int)part, index, x, y, w, h, thing, off, finger ? FingerHit.Target : FingerHit.None, pad);

    protected override void Lay(PlaceList into)
    {
        LayFigure(into);
        LayTabs(into);
        if (View.Page is { } p)
        {
            LayLeft(into, p);
            LayRows(into, p, 0, Offers, 0);
            LayRows(into, p, 2, Second, SecondFrom);
            into.Begin();
            LayAround(into, p);
        }
        into.Begin();
        if (View.CanBuyMerets) Put(into, MeratSpot.BuyMerets, 0, 1352, 805, 209, 60);
        Put(into, MeratSpot.Close, 0, 1531, 16, 26, 27);
        LayDrop(into);
    }

    void LayTabs(PlaceList into)
    {
        into.Begin();
        double x = TabsX;
        foreach (var t in View.TabList)
        {
            if (!t.Visible || t.Index is MeratMarketView.Saved or MeratMarketView.Basket) continue;
            double wide = t.Index == MeratMarketView.Home ? HomeTab : TabWidth;
            Put(into, MeratSpot.Tab, t.Index, x, TabsY, wide, TabHeight, t.Index);
            x += wide + TabGap;
        }
        if (View.HasStarShop) Put(into, MeratSpot.StarShop, 0, SmallTabsX, TabsY + 4, SmallTab, SmallTab);
        if (View.TabOf(MeratMarketView.Saved) is { Visible: true }) Put(into, MeratSpot.Tab, MeratMarketView.Saved, SmallTabsX + 60, TabsY + 4, SmallTab, SmallTab);
        if (View.TabOf(MeratMarketView.Basket) is { Visible: true }) Put(into, MeratSpot.Tab, MeratMarketView.Basket, SmallTabsX + 120, TabsY + 4, SmallTab, SmallTab);
        into.Begin();
        Put(into, MeratSpot.Shop, 0, ShopX, ShopY, ShopWidth, FieldHeight);
        Put(into, MeratSpot.Search, 0, SearchX, ShopY, SearchWidth, FieldHeight);
        Put(into, MeratSpot.Magnifier, 0, GoX, GoY, GoWidth, GoHeight);
    }

    void LayLeft(PlaceList into, MarketPage p)
    {
        if (Categories.Hidden) return;
        into.Begin(1);
        for (int row = Categories.First; row < Categories.End; row++)
        {
            into.In(row);
            double y = Categories.YOf(row);
            if (p.Kind == MarketPageKind.Saved)
            {
                Put(into, MeratSpot.Seller, row, CategoryX, y, SellerWidth, SellerHeight, p.Sellers[row].Id.GetHashCode());
                Put(into, MeratSpot.SellerOff, row, CategoryX + 132, y + 14, 22, 23, p.Sellers[row].Id.GetHashCode());
            }
            else Put(into, MeratSpot.Category, row, CategoryX, y, CategoryWidth, CategoryHeight, p.Categories[p.ShownCategories[row]].Id);
        }
        into.Begin();
        if (p.Kind == MarketPageKind.Shop) Put(into, MeratSpot.Refresh, 0, PageX + 120, PageY + 15, 22, 22);
    }

    void LayRows(PlaceList into, MarketPage p, int list, RowList l, int from)
    {
        if (l.Hidden || l.Count == 0) return;
        into.Begin(list);
        int columns = ColumnsOf(p), count = from == 0 ? p.ShownCount : p.Second.Count;
        double step = p.Kind switch { MarketPageKind.Cards or MarketPageKind.Sets => CardX, MarketPageKind.Basket => BasketWidth, _ => TileX };
        for (int row = l.First; row < l.End; row++)
        {
            into.In(row);
            for (int i = row * columns; i < Math.Min(count, (row + 1) * columns); i++)
            {
                if (RowOf(from + i) is not { } r) continue;
                double x = l.X + i % columns * step, y = l.YOf(row);
                switch (p.Kind)
                {
                    case MarketPageKind.Cards or MarketPageKind.Sets: LayCard(into, p, r, from + i, x, y); break;
                    case MarketPageKind.Basket: LayLine(into, r, i, x, y); break;
                    case MarketPageKind.MyShop: LayOwn(into, r, i, x, y); break;
                    default: LayTile(into, r, from + i, x, y); break;
                }
            }
        }
    }

    /// <summary>What a press on a price is for: the offer and the price that shows. Another price under a held mouse is another thing.</summary>
    public static long PriceThing(MarketRow r, bool second = false) => HashCode.Combine(r.Oid, second ? r.SalePrice2 : r.SalePrice, second ? r.PriceType2 : r.PriceType, r.Gone);
    static long Thing(MarketRow r) => r.Oid.GetHashCode();

    void LayTile(PlaceList into, MarketRow r, int i, double x, double y)
    {
        Put(into, MeratSpot.Offer, i, x, y, TileWidth, TileHeight, Thing(r), r.Blind);
        if (r.Blind) return;
        double bx = x + 117, by = y + 18;
        if (r.HasBlueprint) Put(into, MeratSpot.Estimate, i, bx, by, 24, 24, Thing(r));
        else if (View.HasBasket(r)) Put(into, MeratSpot.ToBasket, i, bx, by, 24, 24, Thing(r));
        if (r.HasBlueprint) Put(into, MeratSpot.House, i, bx, by + 26, 24, 24, Thing(r));
        else if (r.HasRecipe) Put(into, MeratSpot.Recipe, i, bx, by + 26, 24, 24, Thing(r));
        else if (r.HasInside) Put(into, MeratSpot.Inside, i, bx, by + 26, 24, 24, Thing(r));
        else if (!r.Premium && View.HasDesigners) Put(into, MeratSpot.Save, i, bx, by + 26, 24, 24, Thing(r));
        if (!r.Premium) Put(into, MeratSpot.Report, i, bx, by + 52, 24, 24, Thing(r));
        // under the cover of a trophy the button keeps its look; a press on it does nothing
        if (!r.Gone) Put(into, MeratSpot.Buy, i, x + 3, y + 143, 144, 38, PriceThing(r), !View.CanBuy(r) && !r.Locked);
        if (r.Locked) Put(into, MeratSpot.Needs, i, x, y, TileWidth, TileHeight, Thing(r), pad: false, finger: false);
    }

    /// <summary>How far left of a card's price its price in the other money is.</summary>
    public const double SecondPrice = 189;

    void LayCard(PlaceList into, MarketPage p, MarketRow r, int i, double x, double y)
    {
        Put(into, MeratSpot.Offer, i, x, y, CardWidth, CardHeight, Thing(r));
        if (r.Extra.Length > 0) Put(into, MeratSpot.Extra, i, x + 342, y + 11, 185, 31, Thing(r));
        if (r.Gone) return;
        if (View.MustDraw(r)) Put(into, MeratSpot.Luck, i, x + 340, y + 232, 188, 60, PriceThing(r), !View.CanBuy(r));
        else
        {
            if (r.TwoPrices) Put(into, MeratSpot.Buy2, i, x + 340 - SecondPrice, y + 232, SecondPrice, 60, PriceThing(r, true), !View.CanBuy(r));
            Put(into, MeratSpot.Buy, i, x + 340, y + 232, 189, 60, PriceThing(r), !View.CanBuy(r));
        }
    }

    void LayLine(PlaceList into, MarketRow r, int i, double x, double y)
    {
        Put(into, MeratSpot.Offer, i, x, y, BasketWidth, 95, Thing(r));
        Put(into, MeratSpot.Tick, i, x + 8, y + 36, 24, 24, Thing(r));
        if (!r.Gone) Put(into, MeratSpot.Buy, i, x + 374, y + 52, 144, 38, PriceThing(r), !View.CanBuy(r));
        Put(into, MeratSpot.Remove, i, x + 494, y + 9, 22, 23, Thing(r));
    }

    void LayOwn(PlaceList into, MarketRow r, int i, double x, double y)
    {
        Put(into, MeratSpot.Offer, i, x, y, LinesWidth, 95, Thing(r));
        long thing = HashCode.Combine(r.Oid, r.State);
        if (r.State == MarketRow.OnSale) Put(into, MeratSpot.StopSale, i, x + 900, y + 49, 144, 38, thing);
        else if (r.State == MarketRow.Stopped) Put(into, MeratSpot.Resale, i, x + 900, y + 49, 144, 38, thing);
        Put(into, MeratSpot.Delete, i, x + 1020, y + 9, 22, 23, thing);
    }

    /// <summary>How wide the box and the words of "all" are together: they end before the buy button.</summary>
    public double TickAllWidth { get; set; } = 90;

    /// <summary>What stands around the offers of a page.</summary>
    void LayAround(PlaceList into, MarketPage p)
    {
        switch (p.Kind)
        {
            case MarketPageKind.Home:
                for (int i = 0; i < p.Banners.Count; i++) if (i == Banner) Put(into, MeratSpot.Banner, i, BannerX, BannerY, BannerWidth, BannerHeight);
                break;
            case MarketPageKind.Cards or MarketPageKind.Sets: LayTurns(into, p, CardsX + CardsWidth / 2, PageY + 617); break;
            case MarketPageKind.Basket:
                Put(into, MeratSpot.TickAll, 0, PageX + 906 - TickAllWidth, PageY + 27, TickAllWidth, 24, off: p.Rows.Count == 0);
                Put(into, MeratSpot.BuyTicked, 0, PageX + 918, PageY + 8, 169, 60);
                break;
            case MarketPageKind.MyShop:
                Put(into, MeratSpot.NewDesign, 0, PageX + 443, PageY + 593, 209, 60);
                Put(into, MeratSpot.Collect, 0, PageX + 898, PageY + 8, 130, 60, p.Collecting, !p.CanCollect || p.Collecting == 1);
                Put(into, MeratSpot.History, 0, PageX + 1027, PageY + 8, 60, 60);
                break;
            default:
                if (p.Best) { if (!p.Two) LayTurns(into, p, ListX + ListWidth / 2, PageY + 5 + 612); break; }
                if (p.Sorts.Count > 0) Put(into, MeratSpot.Sort, 0, ItemsX + 6, ItemsY, ShopWidth, FieldHeight);
                if (p.HasJob && p.Jobs.Count > 0) Put(into, MeratSpot.Job, 0, JobX(p), ItemsY, ShopWidth, FieldHeight);
                if (p.HasGender) for (int i = 0; i < 3; i++) Put(into, MeratSpot.Gender, (i + 2) % 3, ItemsX + 661 + 89 * i, ItemsY + 4, 88, 27);
                LayTurns(into, p, ListX + ListWidth / 2, ItemsY + 606);
                break;
        }
    }

    /// <summary>The numbers of up to five pages between the arrows, in the middle of the list.</summary>
    void LayTurns(PlaceList into, MarketPage p, double middle, double y)
    {
        int first = p.FirstNumber, count = p.LastNumber - first + 1;
        double x = middle - (3 * Turn + count * NumberWidth) / 2;
        Put(into, MeratSpot.First, 0, x, y, Turn, Turn, off: p.Number <= 1);
        Put(into, MeratSpot.Before, 0, x + Turn, y, Turn, Turn, off: !p.CanJump(-1));
        for (int i = 0; i < count; i++) Put(into, MeratSpot.Number, first + i, x + 2 * Turn + i * NumberWidth, y, NumberWidth, Turn, first + i);
        Put(into, MeratSpot.Next, 0, x + 2 * Turn + count * NumberWidth, y, Turn, Turn, off: !p.CanJump(1));
    }

    /// <summary>The open list of choices, where it hangs and what it holds.</summary>
    public (double X, double Y, double Width, IReadOnlyList<MeratChoice> Rows, int At, MeratSpot Spot) DropBox => Dropped switch
    {
        Drop.Shop => (ShopX, ShopY + FieldHeight + 1, ShopWidth, View.Shops, View.ShopAt, MeratSpot.ShopRow),
        Drop.Sort when View.Page is { } p => (ItemsX + 6, ItemsY + FieldHeight + 1, ShopWidth, p.Sorts, p.Sort, MeratSpot.SortRow),
        Drop.Job when View.Page is { } p => (JobX(p), ItemsY + FieldHeight + 1, ShopWidth, p.Jobs, p.Job, MeratSpot.JobRow),
        _ => default,
    };

    /// <summary>The jobs stand beside the orders, and in their place on a page without them.</summary>
    static double JobX(MarketPage p) => ItemsX + (p.Sorts.Count > 0 ? 163.5 : 6);

    void LayDrop(PlaceList into)
    {
        if (Dropped == Drop.None) return;
        var d = DropBox;
        into.Above(false);
        for (int i = 0; i < d.Rows.Count; i++) Put(into, d.Spot, i, d.X + 1, d.Y + 1 + i * ChoiceHeight, d.Width - 2, ChoiceHeight, d.Rows[i].Value);
    }

    // ---- the pictures that turn on the home of the older layout

    public int Banner { get; private set; }
    double turned;
    bool Turning => View.Page is { Kind: MarketPageKind.Home, Banners.Count: > 1, BannerTime: > 0 };
    protected override bool Runs => Turning || View.Counts;
    double counted;
    protected override void Run(double dt)
    {
        if (Turning && (turned += dt * 1000) >= View.Page.BannerTime) { turned = 0; Banner = (Banner + 1) % View.Page.Banners.Count; Relay(); }
        // a count shows whole seconds, and an offer whose count ended is another one
        if (View.Counts && (counted += dt) >= 0.25) { counted = 0; if (View.SecondsMoved()) Relay(Clocks); }
    }
}
