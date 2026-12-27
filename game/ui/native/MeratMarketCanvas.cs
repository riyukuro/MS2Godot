using System.Globalization;
using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Shop;

namespace Ms2Godot.Ui.Native;

/// <summary>The Meret Market drawn natively: the picture of <see cref="MeratMarketWindow"/>.</summary>
public sealed partial class MeratMarketCanvas : PlacedCanvas
{
    public const string Movie = "uimeratmarketdialog";
    const string My = "UIMeratMarketDialog", Dialog = My, Person = My + "_char_preview";
    const string ShopPage = My + "_shop", DesignPage = My + "_shop_ugc", ItemPage = My + "_shop_itempage", BestPage = My + "_shop_bestpage", TwoPage = My + "_shop_bestpage_2";
    const string HomePage = My + "_home", CardPage = My + "_home_newbm", SetPage = My + "_limited", FoundPage = My + "_search", SavedPage = My + "_bookmark", BasketPage = My + "_basket", OwnPage = My + "_myshop";
    const string Tile = My + "_renderer_item", HomeCard = My + "_renderer_home", SetCard = My + "_renderer_limited", Line = My + "_renderer_basketitem", OwnLine = My + "_renderer_myshopitem", SellerRow = My + "_renderer_seller";
    const string Tab = My + "_tab", SetsTab = My + "_tab_limited", HomeTab = My + "_tab_home", SavedTab = My + "_tab_bookmark", BasketTab = My + "_tab_basket", StarTab = My + "_tab_starshop";
    const string BigA = My + "_btn_a", BigB = My + "_btn_b", BigC = My + "_btn_c", BigD = My + "_btn_d", Price = My + "_btn_price", BigPrice = My + "_btn_price_big", SaleNow = My + "_btn_salenow", SaleStop = My + "_btn_salestop";
    const string FirstTurn = My + "_btn_page_first", Number = My + "_btn_page", Before = "export_btn_page_prev", Next = "export_btn_page_next", Again = My + "_btn_refreshtab";
    const string Recipe = My + "_btn_recipe", Save = My + "_btn_bookmark", House = My + "_btn_modelhouse", Estimate = "UIMeratmarketDialog_btn_calculate", Report = My + "_btn_report", ToBasket = "export_btn_basket";
    const string GreyBar = "export_scroll", TabGround = "m_bgTabGray";
    const string Rewind = My + "_btn_replay", Play = My + "_btn_play", Off = "export_btn_cancel_s", Tick = "export_checkbox", Radio = "export_radio_white", Narrow = "export_btn_type_a_106", Wide = "export_btn_type_a_156", Extra = "export_btn_type_d_b";
    const string CategoryRow = "export_renderer_category_symbol", ThinBar = My + "_scroll_tab", Strike = My + "_mc_textstrike", Tag = "export_market_saletag", Slot = My + "_slot", WornSlot = My + "_equipslot_base";
    const string PoseButton = "export_btn_avatar_pose", PoseIcon = "export_avatar_control_pose_0", PoseBack = "export_avatar_control_pose", Slider = My + "_slidermini", SliderThumb = My + "_slidermini_thumb", Seek = "export_slider_gauge", SeekThumb = "export_btn_spread";
    const string SkinButton = "export_renderer_color", SkinColor = "m_colorBG", RightDrag = "export_btn_mouse_rclick_move", Wheel = "export_btn_mouse_wheel", Cafe = "export_icon_pcbang";
    /// <summary>The frames of a bill board: with a picture of the window's own or one that was loaded, and a tile's and a slot's grounds.</summary>
    const int Custom = 5, OfPremium = 0, OfSpecial = 10, OfDesigner = 20, NewBoard = 5, NothingFound = 10, StoppedLine = 10, Examined = 20, NoRed = 5;
    const double CategoryWide = 137, RadioWide = 116, ExtraWide = 70, SmallIcon = 25;
    static readonly StringName NodeName = "MeratMarketCanvas";
    static readonly Transform2D TileTag = Scaled(0.85, 0.85), LineTag = Scaled(0.7, 0.7);
    static readonly string[] tags = ["None", "New", "Hot", "Event", "Sale", "Special"];
    static readonly Func<string, string, bool> bare = static (n, _) => n == null, lit = static (n, _) => n == "m_selected", noArrow = static (n, _) => n is not "m_foldArrow", noColor = static (n, _) => n == null, slotLight = static (_, c) => c == "export_slot_over";

    readonly MeratMarketWindow win;
    readonly MeratMarketView view;
    readonly string avatar;
    DrawLayer person, figure, figureOver, purse, notice, counts;
    readonly List<DrawLayer> worn = new();
    Part thumb, seekThumb;

    /// <param name="avatar">The address of the figure's picture.</param>
    public MeratMarketCanvas(MeratMarketWindowHost host, string avatar, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        view = win.View;
        this.avatar = avatar;
        Name = NodeName;
    }

    public static string AvatarUrl(object owner) => $"img://{owner}:avatar/{MeratMarketWindow.TurnWidth.ToString("0", CultureInfo.InvariantCulture)}/{MeratMarketWindow.TurnHeight.ToString("0", CultureInfo.InvariantCulture)}";

    public MeratMarketWindow Window => win;

    /// <summary>The figure's picture can be had now: it is made only after this window stands.</summary>
    public void Look() => win.Relook();

    // ---- the pictures

    static NativePicture Ground(NativePictures p, string symbol, int frame = 0) => p.Part(symbol, "ground", bare, frame, Transform2D.Identity);
    /// <summary>The place of a tile on a board that has none for it.</summary>
    static NativePicture Vacant(NativePictures p) => p.Part(Tile, "vacant", bare, p.State(Tile, "disabled").End, Transform2D.Identity);
    static NativePicture Purse(NativePictures p, bool red) => p.Part(Dialog + "/m_bottomMerat", "purse", static (n, _) => n is null or "m_noticeBg" or "m_blueMerat" or "m_redMerat", red ? 0 : NoRed, Transform2D.Identity);
    static NativePicture TagOf(NativePictures p, int tag, Transform2D size) => p.Get(Tag, p.State(Tag, tags[tag]).End, size);
    static string SymbolOf(MarketCategory c) => c.Symbol.Length == 0 ? null : c.Symbol.StartsWith(My, StringComparison.Ordinal) ? c.Symbol : My + "_" + c.Symbol;
    static string BoardOf(MarketRow r) => My + "_limited_" + r.Ground;
    static NativePicture OwnGround(NativePictures p) => p.Part(OwnPage, "ground", ownParts, 0, Transform2D.Identity);
    const float StateWidth = 63, StateGround = 25;
    /// <summary>The ground of a listing's state, as wide as the words on it need.</summary>
    static NativePicture SaleStateOf(NativePictures p, int look, float width = StateWidth) => p.Get(OwnLine + "/m_saleState/m_bg", look, Scaled(width / StateGround, 1));
    static readonly string[] boards = [My + "_limited_bg1", My + "_limited_bg2"];

    /// <summary>A named child of a symbol in its place, and the text field in it.</summary>
    PictureText Text(string symbol, string child, string field = null) => Named(Only(pics, symbol, child), field ?? child);

    /// <summary>Everything the window can show.</summary>
    public static void Ask(NativePictures p)
    {
        AskCommon(p, GreyBar, MeratMarketWindow.BarWide, MeratMarketWindow.BasketHigh - 1 - 2 * MeratMarketWindow.Arrow, MeratMarketWindow.OwnHigh - 1 - 2 * MeratMarketWindow.Arrow);
        Rests(p, ThinBar + "_thumb");
        Frame(p, Dialog); Only(p, Person, "m_bg"); Only(p, Person, "m_mouseIconBg"); Purse(p, true); Purse(p, false); p.Get(RightDrag); p.Get(Wheel);
        foreach (string s in new[] { ShopPage, DesignPage, ItemPage, TwoPage, HomePage, CardPage, SetPage, FoundPage, SavedPage, BasketPage, BestPage }) Ground(p, s);
        OwnGround(p); Only(p, Dialog, TabGround);
        Ground(p, BestPage, NewBoard);
        Vacant(p);
        ChildAt(p, ItemPage, "m_notice", 0); ChildAt(p, ItemPage, "m_notice", NothingFound);
        for (int f = OfPremium; f <= OfDesigner + 10; f += 10) { ChildAt(p, Tile, "m_bg", f); ChildAt(p, Tile, "m_slotBg", f); }
        foreach (string s in new[]
        {
            Exit, Magnifier, Tab, SetsTab, HomeTab, SavedTab, BasketTab, StarTab, BigA, BigB, BigC, BigD, BigPrice, SaleNow, SaleStop, FirstTurn, Number, Before, Next, Again,
            Recipe, Save, Report, ToBasket, Rewind, Play, Off, Narrow, Wide, PoseButton, SliderThumb, SeekThumb, Radio,
        }) Rests(p, s);
        Rests(p, Price, f => { p.Part(Price, "face", noDay, f, Transform2D.Identity); p.Get(Price, f); });
        Rests(p, SkinButton, f => p.Part(SkinButton, "face", noColor, f, Transform2D.Identity));     // its colour is a whole image, made when it is first drawn
        AskCheck(p, Tick);
        foreach (string s in new[] { House, Estimate }) AskStretched(p, s, 24 / SmallIcon, 24 / SmallIcon);
        AskStretched(p, Entry, MeratMarketWindow.SearchWidth / EntryWide);
        AskStretched(p, DropDown, MeratMarketWindow.ShopWidth / DropDownWide);
        AskStretched(p, ListRow, (MeratMarketWindow.ShopWidth - 2) / ListRowWide);
        AskStretched(p, CategoryRow, MeratMarketWindow.CategoryWidth / CategoryWide, part: noArrow);
        AskStretched(p, Extra, 185 / ExtraWide);
        AskStretched(p, CheckBox, 156 / CheckBoxWide); AskStretched(p, CheckBox, 1);
        for (int i = 1; i <= MeratMarketWindow.Poses; i++) p.Get(PoseIcon + i.ToString(CultureInfo.InvariantCulture));
        for (int i = 1; i < tags.Length; i++) { TagOf(p, i, TileTag); TagOf(p, i, LineTag); }
        foreach (string s in boards) p.Get(s);
        foreach (string card in new[] { HomeCard, SetCard })
        {
            p.Part(card + "/m_bg", "default", ownBoard, Custom, Transform2D.Identity);
            foreach (string child in cardParts) if (p.Has(card + "/" + child) || child == "m_tfSoldOut" || child == "m_remain" && p.TransformOf(card, child) != null) if (child != "m_pcBang" || p.Has(Cafe)) Only(p, card, child);
            foreach (string child in cardBoards) if (card + "/" + child is var board && p.Has(board)) { Only(p, board, "m_desc"); if (card == SetCard) Only(p, board, "m_itemName"); else p.TransformOf(board, "m_descBg"); }
        }
        AskStrikes(p, Strike, 96); p.Get(WornSlot); Rests(p, WornSlot, f => p.Part(WornSlot, "face", slotLight, f, Transform2D.Identity));
        foreach (string child in new[] { "m_disable", "m_count" }) Only(p, Slot, child);
        foreach (string child in new[] { "m_blind", "m_starPoint", "m_itemName", "m_soldout", "m_requireTrophy" }) Only(p, Tile, child);
        foreach (string child in new[] { "m_itemName", "m_selectedOption" }) Only(p, Line, child);
        foreach (string child in new[] { "m_itemName", "m_period", "m_price", "m_sellCount" }) Only(p, OwnLine, child);
        foreach (string child in new[] { "m_title", "m_textEnableCalc", "m_merat", "m_noticeForCalc", "m_itemCounter" }) Only(p, OwnPage, child);
        for (int f = 0; f <= StoppedLine; f += StoppedLine) { ChildAt(p, OwnLine, "m_bg", f); SaleStateOf(p, f); }
        Ground(p, SellerRow); p.Get(SellerRow);
        Only(p, HomePage, TextField); Only(p, BestPage, "m_title0"); Only(p, TwoPage, "m_title0"); Only(p, TwoPage, "m_title1");
        Only(p, BasketPage, "m_title"); Only(p, BasketPage, "m_notice");
        Only(p, Dialog + "/m_bottomMerat", "m_notice");
        Only(p, CategoryRow, "m_foldArrow"); p.Part(CategoryRow, "folded", foldArrow, 0, folded);
        foreach (string s in symbols) if (p.Has(My + "_symbol_" + s)) Rests(p, My + "_symbol_" + s);
        // the figure's: the slider of its ground, the texts over it, the music
        Only(p, Slider, "track"); p.Fitted(Slider, "m_statusBar", 0, At(4, 8));
        p.Part(PoseBack, "back", bare, 0, Transform2D.Identity);
        foreach (string child in new[] { "m_blueprintInfo", "m_noticePreviewColoring", "m_musicInfo" }) Only(p, Person, child);
        Only(p, Person + "/m_musicControl", "m_time");
        p.Fitted(Seek, "track", 0, At(MeratMarketWindow.SeekWidth, 8.5)); p.Fitted(Seek, "m_statusBar", 0, At(8, 6));
    }
    static readonly string[] cardParts = ["m_pcBang", "m_extraButtonBg", "m_buyBg", "m_tfSoldOut", "m_randomSaleInfo", "m_remainBg", "m_remain"], cardBoards = ["m_content", "m_contentChangeableDesc", "m_contentChangeableRemainTime"];
    static readonly string[] symbols = ["weapon", "store", "special", "ridee", "recommand", "portion", "pet", "NewItem", "mannequin", "maid", "lifetype", "instrument", "flyskill", "etc", "design", "clothes", "build", "badge", "action"];
    static readonly Func<string, string, bool> ownBoard = static (n, _) => n == "m_defaultBg", ownParts = static (n, _) => n is null or "m_bgCalculate" or "m_bgMerat" or "m_meratIcon", noDay = static (n, _) => n is not ("m_day" or "m_layerTop"), foldArrow = static (n, _) => n == "m_foldArrow";

    // ---- the window

    protected override void Make()
    {
        base.Make();
        var tick = Named(pics.Get(CheckBox), TextField);
        win.TickAllWidth = tick.Rect.Position.X + TextWidth(tick, assets.Str("$s_meratmarket_check_selectall")) + 4;
        counts = NewLayer();
        thumb = NewPart(SliderThumb, 0, p => DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame), At(MeratMarketWindow.GroundX + 2.85, ThumbY)));
        seekThumb = NewPart(SeekThumb, 0, p => DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame), At(SeekThumbX, MeratMarketWindow.SeekY)));
    }

    protected override string BarOf(int list) => list == 1 ? ThinBar : GreyBar;
    protected override bool BarStays(int list) => list == 0;
    protected override string EntryHint => "$s_common_input_search_default";

    static readonly Vector2 Page = At(MeratMarketWindow.PageX, MeratMarketWindow.PageY), Offers = At(MeratMarketWindow.PageX + 159, MeratMarketWindow.PageY + 11), Best = At(MeratMarketWindow.PageX + 159, MeratMarketWindow.PageY + 5);
    static readonly Vector2 Figure = At(MeratMarketWindow.FigureX, MeratMarketWindow.FigureY);

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Frame(pics, Dialog), Vector2.Zero);
        DrawText(back, Named(pics.Get("export_label_title"), TextField), assets.Str("$s_meratmarket_title"), At(78, 19));
        if (view.TabOf(MeratMarketView.Saved) is { Visible: true } || view.TabOf(MeratMarketView.Basket) is { Visible: true }) DrawPicture(back, Only(pics, Dialog, TabGround), Vector2.Zero);
        // these stand under the window's buttons
        if (person == null)
        {
            person = NewLayer(inside: front); figure = NewLayer(inside: front); figureOver = NewLayer(inside: front); purse = NewLayer(inside: front);
            notice = MakeNotice(front);
        }
        if (view.Page is { } p) DrawPage(back, p);
        DrawPurse();
        DrawPerson();
        DrawCounts();
    }

    protected override void FillOwn(PlacedMarks own)
    {
        if ((own & MeratMarketWindow.Money) != 0) DrawPurse();
        if ((own & MeratMarketWindow.Figure) != 0) DrawPerson();
        if ((own & MeratMarketWindow.Clocks) != 0) DrawCounts();
    }

    void DrawPurse()
    {
        purse.Clear();
        var at = At(12, 801);
        var pic = Purse(pics, view.HasRed);
        DrawPicture(purse, pic, at);
        DrawRich(purse, Named(pic, "m_blueMerat"), view.BlueMerets, at, middle: true, shrinks: true);
        if (view.HasRed) DrawRich(purse, Named(pic, "m_redMerat"), view.RedMerets, at, middle: true, shrinks: true);
        DrawNotice(at);
    }

    // ---- a page

    string SymbolOf(MarketPage p) => p.Kind switch
    {
        MarketPageKind.Home => HomePage, MarketPageKind.Cards => CardPage, MarketPageKind.Sets => SetPage, MarketPageKind.Search => FoundPage, MarketPageKind.Saved => SavedPage,
        MarketPageKind.Basket => BasketPage, MarketPageKind.MyShop => OwnPage, _ => p.Tab == MeratMarketView.Designers ? DesignPage : ShopPage,
    };

    void DrawPage(DrawLayer back, MarketPage p)
    {
        string symbol = SymbolOf(p);
        DrawPicture(back, p.Kind == MarketPageKind.MyShop ? OwnGround(pics) : Ground(pics, symbol), Page);
        switch (p.Kind)
        {
            case MarketPageKind.Home:
                DrawText(back, Text(symbol, TextField), assets.Str("$s_meratmarket_home_label_0"), Page);
                if ((uint)win.Banner < (uint)p.Banners.Count) GroundIcon(Box(MeratMarketWindow.BannerX, MeratMarketWindow.BannerY, MeratMarketWindow.BannerWidth, MeratMarketWindow.BannerHeight), p.Banners[win.Banner].Picture);
                break;
            case MarketPageKind.Cards or MarketPageKind.Sets: break;
            case MarketPageKind.Basket: DrawBasket(back, p); break;
            case MarketPageKind.MyShop: DrawOwn(back, p); break;
            default: DrawShop(back, p); break;
        }
    }

    void DrawShop(DrawLayer back, MarketPage p)
    {
        if (p.Best)
        {
            string shop = p.Tab == MeratMarketView.Designers ? "$s_meratmarket_designers_label_" : "$s_meratmarket_premium_label_";
            int which = Math.Max(0, p.CategoryId - 10);
            bool two = p.Two;
            var board = two ? Ground(pics, TwoPage) : Ground(pics, BestPage, which == 0 ? 0 : NewBoard);
            DrawPicture(back, board, Best);
            DrawText(back, two ? Text(TwoPage, "m_title0") : Text(BestPage, "m_title0"), assets.Str(shop + (two ? 0 : which).ToString(CultureInfo.InvariantCulture)), Best);
            if (two) DrawText(back, Text(TwoPage, "m_title1"), assets.Str(shop + "1"), Best);
        }
        else DrawPicture(back, Ground(pics, ItemPage), Offers);
        // favourites of nobody have nothing either, and two boards show their empty places
        if (p.Two) return;
        if (!p.Filled && !(p.Kind == MarketPageKind.Saved && p.Seller < 0) || p.Rows.Count > 0) return;
        bool found = p.Kind == MarketPageKind.Search || p.Empty.Length > 0;
        var empty = ChildAt(pics, ItemPage, "m_notice", found ? NothingFound : 0);
        var at = Offers;
        DrawPicture(back, empty, at);
        DrawRich(back, empty.Texts[0], Words(p.Empty.Length > 0 ? p.Empty : p.Kind == MarketPageKind.Search ? "$s_meratmarket_text_empty_search" : "$s_meratmarket_text_empty_sales"), at, shrinks: true);
    }

    void DrawBasket(DrawLayer back, MarketPage p)
    {
        PictureText title = Text(BasketPage, "m_title"), notice = Text(BasketPage, "m_notice");
        string s = assets.Str("$s_meratmarket_title_basket");
        DrawText(back, title, s, Page);
        // the notice stands behind the title, whatever that is long
        float from = Math.Max(notice.Rect.Position.X, title.Rect.Position.X + TextWidth(title, s) + 2), to = (float)(win.PlaceOf(MeratSpot.TickAll, 0)?.X - MeratMarketWindow.PageX ?? 790) - 6;
        DrawRich(back, notice with { Rect = new Rect2(from, notice.Rect.Position.Y, to - from, notice.Rect.Size.Y) }, assets.Str("$s_meratmarket_text_basket_notice"), Page, shrinks: true);
    }

    void DrawOwn(DrawLayer back, MarketPage p)
    {
        // there is no second line under it: it stands halfway down
        DrawText(back, Text(OwnPage, "m_title"), assets.Str("$s_meratmarket_title_myshop"), Page + At(0, 11.5));
        DrawRich(back, Text(OwnPage, "m_textEnableCalc"), assets.Str("$s_meratmarket_text_enable_calculate_price"), Page, shrinks: true);
        DrawRich(back, Text(OwnPage, "m_merat"), p.Earned, Page, shrinks: true);
        DrawRich(back, Text(OwnPage, "m_noticeForCalc"), p.About, Page, shrinks: true);
        DrawRich(back, Text(OwnPage, "m_itemCounter"), p.Counter, Page, shrinks: true);
    }

    // ---- the buttons

    static bool OfOffer(MeratSpot part) => part is MeratSpot.Offer or MeratSpot.Needs or MeratSpot.Buy or MeratSpot.Buy2 or MeratSpot.ToBasket or MeratSpot.Estimate or MeratSpot.Recipe or MeratSpot.Inside or MeratSpot.Save
        or MeratSpot.House or MeratSpot.Report or MeratSpot.Tick or MeratSpot.Remove or MeratSpot.StopSale or MeratSpot.Resale or MeratSpot.Delete;
    bool Pointed(int index) => win.Hover is { Any: true } h && h.Index == index && OfOffer((MeratSpot)h.Part);

    // in three parts: one method would get too large a stack frame on phones (docs/stack-frames.md)
    protected override Face? FaceOf(in Place p) => PageFace(p) ?? RowFace(p) ?? FigureFace(p);

    static Rect2 RadioRoom(double width) => Box(24, 3, width - 24, 22);

    /// <summary>The tabs, the filters, the categories and the page numbers.</summary>
    Face? PageFace(in Place p)
    {
        int i = p.Index;
        switch ((MeratSpot)p.Part)
        {
            case MeratSpot.Close: return new(Exit);
            case MeratSpot.Tab:
                string tab = i switch { MeratMarketView.Home => HomeTab, MeratMarketView.Saved => SavedTab, MeratMarketView.Basket => BasketTab, MeratMarketView.Sets => SetsTab, _ => Tab };
                return new(tab, tab is Tab or SetsTab ? view.TabOf(i)?.Label : null) { Selected = view.Tab == i };
            case MeratSpot.StarShop: return new(StarTab);
            case MeratSpot.Shop: return Choice(view.Shops, view.ShopAt, MeratMarketWindow.Drop.Shop);
            case MeratSpot.Sort: return Choice(view.Page.Sorts, view.Page.Sort, MeratMarketWindow.Drop.Sort);
            case MeratSpot.Job: return Choice(view.Page.Jobs, view.Page.Job, MeratMarketWindow.Drop.Job);
            case MeratSpot.ShopRow or MeratSpot.SortRow or MeratSpot.JobRow:
                var drop = win.DropBox;
                return new(ListRow, drop.Rows[i].Label) { Wide = ListRowWide, Selected = i == drop.At };
            case MeratSpot.Gender: return new(Radio, i switch { 0 => "$s_meratmarket_radio_filter_gender_male", 1 => "$s_meratmarket_radio_filter_gender_female", _ => "$s_meratmarket_radio_filter_gender_all" }) { Selected = view.Page.Gender == i, Room = RadioRoom(88) };
            case MeratSpot.Magnifier: return new(Magnifier);
            case MeratSpot.BuyMerets: return new(BigA, "$s_meratmarket_btn_buy_merat");
            case MeratSpot.Category:
                int row = view.Page.ShownCategories[i];
                var c = view.Page.Categories[row];
                return new(CategoryRow, c.Name) { Wide = CategoryWide, Selected = row == view.Page.Category, Part = noArrow, Room = Box(SymbolOf(c) != null ? 20 : 4 + 8 * c.Depth, 2, MeratMarketWindow.CategoryWidth - (SymbolOf(c) != null ? 20 : 4 + 8 * c.Depth) - (c.HasLower ? 18 : 4), 27), Lower = 4 };
            case MeratSpot.Seller: return new(SellerRow) { Selected = i == view.Page.Seller, Part = bare, Under = true };
            case MeratSpot.SellerOff or MeratSpot.Remove or MeratSpot.Delete or MeratSpot.WornOff: return new(Off);
            // over the row that is chosen, while the mouse is there
            case MeratSpot.Refresh: return win.Hover is { Any: true } h && ((MeratSpot)h.Part == MeratSpot.Refresh || (MeratSpot)h.Part == MeratSpot.Category && view.Page.ShownCategories[h.Index] == view.Page.Category) ? new Face(Again) : null;
            case MeratSpot.First: return new(FirstTurn);
            case MeratSpot.Before: return new(Before);
            case MeratSpot.Next: return new(Next);
            case MeratSpot.Number: return new(Number, i.ToString(CultureInfo.InvariantCulture)) { Selected = i == view.Page.Number, Room = Box(0, 7, MeratMarketWindow.NumberWidth, 25) };
            default: return null;
        }

        Face? Choice(IReadOnlyList<MeratChoice> from, int at, MeratMarketWindow.Drop what) => new Face(DropDown, (uint)at < (uint)from.Count ? from[at].Label : "") { Wide = DropDownWide, Selected = win.Dropped == what };
    }

    /// <summary>The offers with their buttons, and what the basket and the own shop have below them.</summary>
    Face? RowFace(in Place p)
    {
        int i = p.Index;
        switch ((MeratSpot)p.Part)
        {
            case MeratSpot.Offer: return OfferFace(i);
            case MeratSpot.Buy2: return new(BigPrice);
            case MeratSpot.Buy: return view.Page.Kind is MarketPageKind.Cards or MarketPageKind.Sets ? new(BigPrice) : new(Price) { Part = noDay };
            case MeratSpot.Luck: return new(BigA, win.RowOf(i)?.Kind == 2 ? "$s_meratmarket_text_random_payback_check" : "$s_meratmarket_text_random_sale_check") { Wide = 209 };
            case MeratSpot.ToBasket: return Small(ToBasket, i);
            case MeratSpot.Recipe or MeratSpot.Inside: return Small(Recipe, i);
            case MeratSpot.Save: return Small(Save, i);
            case MeratSpot.Report: return Small(Report, i);
            case MeratSpot.House: return Small(House, i);
            case MeratSpot.Estimate: return Small(Estimate, i);
            case MeratSpot.Extra: return new(Extra, win.RowOf(i)?.Extra) { Wide = ExtraWide };

            case MeratSpot.TickAll: return new(CheckBox, "$s_meratmarket_check_selectall") { Wide = CheckBoxWide, Selected = view.AllTicked };
            case MeratSpot.Tick: return new(Tick) { Selected = win.RowOf(i)?.Picked == true };
            case MeratSpot.BuyTicked: return new(BigB, "$s_meratmarket_btn_buy");
            case MeratSpot.StopSale: return new(SaleStop, "$s_meratmarket_btn_stopsale");
            case MeratSpot.Resale: return new(SaleNow, "$s_meratmarket_btn_resale");
            case MeratSpot.NewDesign: return new(BigA, "$s_meratmarket_btn_addnewitem");
            case MeratSpot.Collect: return new(BigC, view.Page.CollectText.Length > 0 ? view.Page.CollectText : "$s_meratmarket_btn_calculate");
            case MeratSpot.History: return new(BigD);
            default: return null;
        }

        // the small buttons of an offer show while the mouse is on it
        Face? Small(string symbol, int index) => !Pointed(index) ? null : symbol is House or Estimate ? new Face(symbol) { Wide = SmallIcon, High = SmallIcon } : new Face(symbol);
    }

    /// <summary>The figure that tries things on, and its buttons.</summary>
    Face? FigureFace(in Place p)
    {
        int i = p.Index;
        var f = view.Figure;
        switch ((MeratSpot)p.Part)
        {
            case MeratSpot.Model: return new(Radio, i == 0 ? f.Radio1 : f.Radio2) { Selected = f.Model == i, Room = RadioRoom(i == 0 ? 86 : 150) };
            case MeratSpot.Coloring: return new(CheckBox, "$s_meratmarket_check_preview_coloring") { Wide = CheckBoxWide, Selected = f.Coloring, Room = Box(29, 3, 122, 22) };
            case MeratSpot.Bare: return new(Narrow, "$s_meratmarket_btn_unequip_all");
            case MeratSpot.OwnClothes: return new(Narrow, "$s_meratmarket_btn_myequip");
            case MeratSpot.BuyWorn: return new(Wide, "$s_meratmarket_btn_buy_equip_all");
            case MeratSpot.HouseShown: return new(Wide, "$s_meratmarket_btn_modelhouse");
            case MeratSpot.Pose: return new(PoseButton) { Selected = f.Pose == i };
            case MeratSpot.Skin: return new(SkinButton) { Selected = f.Skin == i, Part = noColor };
            case MeratSpot.Worn: return new(WornSlot) { Part = slotLight };
            case MeratSpot.Play: return new(Play) { Selected = f.Playing };
            case MeratSpot.Rewind: return new(Rewind);
            default: return null;
        }
    }

    Face? OfferFace(int i)
    {
        string on = Pointed(i) ? "over" : null;
        return view.Page.Kind switch
        {
            MarketPageKind.Cards or MarketPageKind.Sets => null,
            MarketPageKind.Basket => new Face(Line) { Part = bare, State = on, Under = true },
            MarketPageKind.MyShop => new Face(OwnLine) { Part = bare, State = on, Under = true },
            _ => new Face(Tile) { Part = lit, State = on },
        };
    }

    protected override void DrawBox(DrawLayer back, DrawLayer front)
    {
        var d = win.DropBox;
        DrawChoices(back, d.X, d.Y, d.Width, d.Rows.Count * MeratMarketWindow.ChoiceHeight + 2);
    }

    // ---- the rows

    protected override void DrawRow(int list, int row, RowView v)
    {
        if (view.Page is not { } p) return;
        if (list == 1) { if (p.Kind == MarketPageKind.Saved) DrawSeller(p.Sellers[row], v); else DrawCategory(p, p.ShownCategories[row], v); return; }
        int columns = MeratMarketWindow.ColumnsOf(p), from = list == 2 ? MeratMarketWindow.SecondFrom : 0;
        for (int i = row * columns; i < (row + 1) * columns; i++)
        {
            int column = i % columns;
            if (win.RowOf(from + i) is not { } r)
            {
                if (p.Two) DrawPicture(v.Under, Vacant(pics), At(column * MeratMarketWindow.TileX, 0));
                continue;
            }
            switch (p.Kind)
            {
                case MarketPageKind.Cards: DrawCard(v, r, HomeCard, At(column * MeratMarketWindow.CardX, 0)); break;
                case MarketPageKind.Sets: DrawCard(v, r, SetCard, At(column * MeratMarketWindow.CardX, 0)); break;
                case MarketPageKind.Basket: DrawLine(v, r, At(column * MeratMarketWindow.BasketWidth, 0)); break;
                case MarketPageKind.MyShop: DrawOwnLine(v, r); break;
                default: DrawTile(v, r, At(column * MeratMarketWindow.TileX, 0)); break;
            }
        }
    }

    void DrawCategory(MarketPage p, int row, RowView v)
    {
        var c = p.Categories[row];
        if (SymbolOf(c) is { } symbol && pics.Has(symbol)) DrawPicture(v.Over, pics.Get(symbol, row == p.Category ? pics.State(symbol, "selected_up").End : 0), At(2, 9));
        if (!c.HasLower || c.AlwaysOpen) return;
        var arrow = Only(pics, CategoryRow, "m_foldArrow");
        var at = At(MeratMarketWindow.CategoryWidth - CategoryWide, 0);
        if (p.IsOpen(row)) DrawPicture(v.Over, arrow, at);
        else DrawPicture(v.Over, pics.Part(CategoryRow, "folded", foldArrow, 0, folded), at + At(131.5 - 15, 15 + 131.5));
    }
    static readonly Transform2D folded = new(-MathF.PI / 2, Vector2.Zero);

    void DrawSeller(MarketSeller s, RowView v)
    {
        RowIcon(v, Box(4, 5, 40, 40), s.Picture.Length > 0 ? s.Picture : Ms2Godot.Net.ProfileImageService.Images.ProfileImagePath("", true));
        // a player's name: no markup, on two lines when it is long
        DrawAllLines(v.Over, Named(pics.Get(SellerRow), TextField) with { Rect = Box(48, 5, 84, 40) }, s.Name, Vector2.Zero, centred: true);
    }

    int LookOf(MarketRow r) => (r.Premium ? OfPremium : OfDesigner) + (r.Special ? OfSpecial : 0);

    void DrawItem(RowView v, MarketRow r, Vector2 icon, bool own = false)
    {
        RowIcon(v, new Rect2(icon, At(70, 70)), r.Icon);
        if (r.Greyed && !own) DrawPicture(RowLayer(v), Only(pics, Slot, "m_disable"), icon);
        if (r.Count > 1) DrawText(v.Over, Text(Slot, "m_count", TextField), r.Count.ToString(CultureInfo.InvariantCulture), icon);
    }

    void DrawTile(RowView v, MarketRow r, Vector2 at)
    {
        int look = LookOf(r);
        DrawPicture(v.Under, ChildAt(pics, Tile, "m_bg", look), at);
        if (r.Blind)
        {
            var blind = Only(pics, Tile, "m_blind");
            DrawPicture(v.Under, blind, at);
            DrawRich(v.Over, blind.Texts[0], assets.Str("$s_meratmarket_text_ban_msg"), at, middle: true, shrinks: true);
            return;
        }
        DrawPicture(v.Under, ChildAt(pics, Tile, "m_slotBg", look), at);
        DrawItem(v, r, at + At(40, 21));
        if (r.StarPoint.Length > 0)
        {
            var star = Only(pics, Tile, "m_starPoint");
            DrawPicture(v.Over, star, at);
            DrawRich(v.Over, star.Texts[0], r.StarPoint, at, shrinks: true);
        }
        DrawRich(v.Over, Text(Tile, "m_itemName"), r.Name, at, middle: true, shrinks: true);
        if (r.Gone) DrawRich(v.Over, Text(Tile, "m_soldout", TextField), assets.Str(r.LimitReached || r.Premium ? "$s_meratmarket_btn_soldout_premium" : "$s_meratmarket_btn_soldout"), at, shrinks: true);
        else DrawPrices(v.Over, Price, r, at + At(3, 143), !view.CanBuy(r) && !r.Locked);
        DrawTag(v, r, at + At(0, 1), TileTag);
        if (!r.Locked) return;
        var cover = Only(pics, Tile, "m_requireTrophy");
        DrawPicture(v.Over, cover, at);
        DrawRich(v.Over, cover.Texts[0], r.Needs, at, shrinks: true);
    }

    /// <summary>A button's price and, struck through, the one before a sale.</summary>
    void DrawPrices(DrawLayer l, string button, MarketRow r, Vector2 at, bool off, bool second = false)
    {
        var (asked, before) = second ? (r.SalePrice2, r.Price2) : (r.SalePrice, r.Price);
        var face = pics.Get(button, pics.State(button, off ? "disabled" : "up").End);
        DrawRich(l, Named(face, "m_salePrice"), asked, at, shrinks: true);
        if (before.Length == 0) return;
        var old = Named(face, "m_originalPrice");
        DrawRich(l, old, before, at, shrinks: true);
        double width = StrikeWidth(DrawnWidth(old, before) + 2), left = button == BigPrice ? old.Rect.Position.X : old.Rect.End.X + 2 - width;
        DrawPicture(l, StrikeOf(pics, Strike, width), at + new Vector2((float)left, old.Rect.Position.Y + 9));
    }

    void DrawTag(RowView v, MarketRow r, Vector2 at, Transform2D size)
    {
        if (r.SaleTag <= 0 || r.SaleTag >= tags.Length) return;
        var pic = TagOf(pics, r.SaleTag, size);
        DrawPicture(v.Over, pic, at);
        if (pic.Texts.Count > 0) DrawTurned(v, pic.Texts[0], r.SaleTagText.Length > 0 ? r.SaleTagText : assets.Str("$s_saletag_" + tags[r.SaleTag].ToLowerInvariant()), at);
    }

    void DrawLine(RowView v, MarketRow r, Vector2 at)
    {
        DrawItem(v, r, at + At(54, 12));
        DrawRich(v.Over, Text(Line, "m_itemName"), r.Name, at, shrinks: true);
        DrawRich(v.Over, Text(Line, "m_selectedOption"), r.Option, at, shrinks: true);
        if (!r.Gone) DrawPrices(v.Over, Price, r, at + At(374, 52), !view.CanBuy(r));
        DrawTag(v, r, at + At(35, 2), LineTag);
    }

    void DrawOwnLine(RowView v, MarketRow r)
    {
        int look = r.State == MarketRow.Stopped ? StoppedLine : 0;
        DrawPicture(v.Under, ChildAt(pics, OwnLine, "m_bg", look), Vector2.Zero);
        DrawItem(v, r, At(12, 13), own: true);
        DrawRich(v.Over, Text(OwnLine, "m_period"), r.Period, Vector2.Zero, shrinks: true);
        DrawRich(v.Over, Text(OwnLine, "m_price"), r.SalePrice, Vector2.Zero, shrinks: true);
        DrawRich(v.Over, Text(OwnLine, "m_sellCount"), r.Sold, Vector2.Zero, shrinks: true);
        var at = pics.PlaceOf(OwnLine, "m_saleState") ?? Vector2.Zero;
        // a long state makes its ground wider, and the name begins behind it
        var t = Text(OwnLine + "/m_saleState", TextField);
        string state = Words(r.StateText);
        float more = MathF.Ceiling(Math.Clamp(TextWidth(t, state) + 8 - StateWidth, 0, StateWidth * 2));
        DrawPicture(v.Over, SaleStateOf(pics, look, StateWidth + more), at);
        t = t with { Rect = new Rect2(t.Rect.Position, t.Rect.Size + At(more, 0)) };
        DrawTextWithin(v.Over, t, state, at, t.Rect.Size.X - 4);
        var name = Text(OwnLine, "m_itemName");
        DrawText(v.Over, name with { Rect = new Rect2(name.Rect.Position + At(more, 0), name.Rect.Size - At(more, 0)) }, r.Name, Vector2.Zero);
    }
}
