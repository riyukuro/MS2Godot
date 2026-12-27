using System.Globalization;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The Korean cash shop drawn natively: the picture of <see cref="CashShopWindow"/>.</summary>
public sealed partial class CashShopCanvas : PlacedCanvas
{
    public const string Movie = "uicashshopdialog";
    const string My = "uicashshopdialog_", Body = My + "body", SalePage = My + "salepage", BasketPage = My + "basketpage", Tile = My + "renderer_cashsale_product", Line = My + "renderer_basket_product";
    const string Price = My + "btn_sale_price", HomeTab = My + "btn_home", BasketTab = My + "btn_basket", Charge = My + "btn_charge", BuyAll = My + "btn_buy_all", Before = My + "btn_prev", Next = My + "btn_next", Strike = My + "movie_strike";
    const string ToBasket = "export_btn_basket", WhiteBox = "export_checkbox_white", Tick = "export_checkbox", Coin = "export_common_icon_cash", Tag = "export_market_saletag", Light = "export_bg_goods_eff";
    const double RemoveSize = 27;
    static readonly StringName NodeName = "CashShopCanvas";
    static readonly string[] tags = ["None", "New", "Hot", "Event", "Sale", "Special"];
    static readonly Transform2D LineTag = Scaled(0.7, 0.7);
    static readonly Func<string, string, bool> bare = static (n, _) => n is null or TextField, light = static (_, c) => c == Light, ground = static (n, c) => n == null && c is not (Light or Coin);
    static readonly Vector2 Page = At(CashShopWindow.PageX, CashShopWindow.PageY);

    readonly CashShopWindow win;
    readonly CashShopView view;

    public CashShopCanvas(CashShopWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (win, view) = (host.Window, host.Window.View);
        Name = NodeName;
    }

    public CashShopWindow Window => win;

    static NativePicture Ground(NativePictures p, string symbol) => p.Part(symbol, "ground", bare, 0, Transform2D.Identity);
    static NativePicture TagOf(NativePictures p, int tag, Transform2D size) => p.Get(Tag, p.State(Tag, tags[tag]).End, size);

    /// <summary>Everything the window can show.</summary>
    public static void Ask(NativePictures p)
    {
        AskCommon(p, WoodBar, CashShopWindow.BarWide, CashShopWindow.LinesHigh - 2 * CashShopWindow.Arrow);
        foreach (string s in new[] { Body, SalePage, BasketPage }) Ground(p, s);
        Only(p, Body, "m_cash"); Only(p, Body, "m_page"); Only(p, BasketPage, "m_title"); Only(p, BasketPage, "m_notice");
        p.Part(Tile, "ground", ground, 0, Transform2D.Identity); p.Part(Line, "ground", ground, 0, Transform2D.Identity);
        foreach (string child in new[] { "m_soldout", "m_itemName" }) Only(p, Tile, child);
        Only(p, Line, "m_itemName");
        p.Get(Coin);
        foreach (string s in new[] { Exit, Price, HomeTab, BasketTab, Charge, BuyAll, Before, Next, ToBasket }) Rests(p, s);
        Rests(p, Tile, f => p.Part(Tile, "light", light, f, Transform2D.Identity));
        Rests(p, Line, f => p.Part(Line, "light", light, f, Transform2D.Identity));
        AskStretched(p, Exit, CashShopWindow.RemoveSize / RemoveSize, CashShopWindow.RemoveSize / RemoveSize);
        AskCheck(p, Tick); AskCheck(p, WhiteBox);
        for (int i = 1; i < tags.Length; i++) { TagOf(p, i, Transform2D.Identity); TagOf(p, i, LineTag); }
        AskStrikes(p, Strike, 64);
        AskSlots(p);
    }

    protected override string BarOf(int list) => WoodBar;
    protected override bool BarStays(int list) => list == 0;

    PictureText Text(string symbol, string child) => Named(Only(pics, symbol, child), child);

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var body = Ground(pics, Body);
        DrawPicture(back, body, Vector2.Zero);
        DrawText(back, Named(pics.Get("export_label_title"), TextField), assets.Str("$s_cashshop_title"), At(78, 19));
        for (int i = 0; i < Math.Min(body.Texts.Count, storage.Length); i++)
        {
            var t = body.Texts[i];
            // the global window has no line about refunds: the note may take its room
            if (i == 1 && body.Texts.Count == 2) t = t with { Rect = t.Rect with { Size = t.Rect.Size * new Vector2(1, 2) }, Style = t.Style.Wrapped() };
            DrawRich(back, t, assets.Str(storage[i]), Vector2.Zero, shrinks: true, freely: true);
        }
        DrawText(back, Text(Body, "m_cash"), AchieveTexts.Group(view.Cash), Vector2.Zero);
        DrawText(back, Text(Body, "m_page"), view.Page.ToString(CultureInfo.InvariantCulture), Vector2.Zero);
        for (int i = 0; i < 2; i++)
            if (view.Banner(i).Length > 0) GroundIcon(Box(i == 0 ? CashShopWindow.BannerX : CashShopWindow.SecondBannerX, CashShopWindow.BannerY, CashShopWindow.BannerWidth, CashShopWindow.BannerHeight), view.Banner(i));
        if (!view.BasketShown) { DrawPicture(back, Ground(pics, SalePage), Page); return; }
        DrawPicture(back, Ground(pics, BasketPage), Page);
        PictureText title = Text(BasketPage, "m_title"), notice = Text(BasketPage, "m_notice");
        string s = assets.Str("$s_meratmarket_title_basket");
        DrawText(back, title, s, Page);
        // the notice stands behind the title, whatever that is long
        double from = Math.Max(notice.Rect.Position.X, title.Rect.Position.X + TextWidth(title, s) + 10);
        DrawRich(back, notice with { Rect = Box(from, notice.Rect.Position.Y, CashShopWindow.AllX - CashShopWindow.PageX - 6 - from, notice.Rect.Size.Y) }, assets.Str("$s_cashshop_text_basket_notice"), Page, shrinks: true);
    }
    /// <summary>The room for a tab's name: the tab's picture stands right of it.</summary>
    static readonly Rect2 beside = Box(22, 6, 138, CashShopWindow.TabHeight - 12);
    static readonly string[] storage = ["$s_cashshop_inven_name", "$s_cashshop_inven_info", "$s_cashshop_refund"];

    bool Pointed(int index) => win.Hover is { Any: true } h && h.Index == index && (CashSpot)h.Part is CashSpot.Product or CashSpot.Line or CashSpot.Buy or CashSpot.ToBasket or CashSpot.Tick or CashSpot.Remove;

    protected override Face? FaceOf(in Place p)
    {
        int i = p.Index;
        switch ((CashSpot)p.Part)
        {
            case CashSpot.Close: return new(Exit);
            case CashSpot.Home: return new(HomeTab, "$s_cashshop_btn_home") { Selected = !view.BasketShown, Broken = beside, Least = 1 };
            case CashSpot.Basket: return new(BasketTab, "$s_cashshop_btn_basket") { Selected = view.BasketShown, Broken = beside, Least = 1 };
            case CashSpot.Charge: return new(Charge, "$s_cashshop_btn_cash_charge");
            case CashSpot.Before: return new(Before);
            case CashSpot.Next: return new(Next);
            case CashSpot.All: return new(WhiteBox, "$s_cashshop_basket_select_all") { Selected = view.AllTicked, Room = Box(28, 2, CashShopWindow.AllWidth - 28, 22), Broken = Box(28, -9, CashShopWindow.AllWidth - 28, 42), Least = 0.75f };
            case CashSpot.BuyTicked: return new(BuyAll, "$s_cashshop_basket_buy") { Broken = Box(6, 4, CashShopWindow.BuyAllWidth - 12, CashShopWindow.ChargeHeight - 8), Least = 0.6f };
            case CashSpot.Product: return new(Tile) { Part = light, State = Pointed(i) ? "over" : null };
            case CashSpot.Line: return new(Line) { Part = light, State = Pointed(i) ? "over" : null };
            case CashSpot.Buy: return new(Price);
            case CashSpot.ToBasket: return new(ToBasket);
            case CashSpot.Tick: return new(Tick) { Selected = win.RowOf(i) is { } r && view.IsTicked(r) };
            case CashSpot.Remove: return new(Exit) { Wide = RemoveSize, High = RemoveSize };
            default: return null;
        }
    }

    protected override void DrawRow(int list, int row, RowView v)
    {
        switch (list)
        {
            case 0:
                for (int i = 2 * row; i < Math.Min(2 * row + 2, view.Basket.Count); i++) DrawLine(v, view.Basket[i], At(i % 2 * CashShopWindow.LinePitchX, 0));
                break;
            case 1:
                for (int i = 0; i < CashShopView.Columns; i++) if (view.At(row * CashShopView.Columns + i) is { } r) DrawTile(v, r, At(i * CashShopWindow.TileX, 0));
                break;
            default:
                for (int i = 0; i < CashShopWindow.SlotColumns; i++) RowSlot(v, At(i * CashShopWindow.SlotX, 0), (float)CashShopWindow.SlotSize, view, view.Held(row * CashShopWindow.SlotColumns + i));
                break;
        }
    }

    void DrawTile(RowView v, CashRow r, Vector2 at)
    {
        DrawPicture(v.Under, pics.Part(Tile, "ground", ground, 0, Transform2D.Identity), at);
        RowIcon(v, new Rect2(at + At(40, 21), At(70, 70)), r.Icon);
        DrawPicture(v.Over, pics.Get(Coin), at + At(37, 79));
        DrawRich(v.Over, Text(Tile, "m_itemName"), r.Name, at, middle: true, shrinks: true);
        if (r.Gone) DrawTextWithin(v.Over, Text(Tile, "m_soldout"), assets.Str("$s_meratmarket_btn_soldout_premium"), at, 142);
        else DrawPrices(v.Over, r, at + At(CashShopWindow.PriceX, CashShopWindow.PriceY));
        DrawTag(v, r, at + At(1, 2), Transform2D.Identity);
    }

    void DrawLine(RowView v, CashRow r, Vector2 at)
    {
        DrawPicture(v.Under, pics.Part(Line, "ground", ground, 0, Transform2D.Identity), at);
        RowIcon(v, new Rect2(at + At(62, 15), At(70, 70)), r.Icon);
        DrawRich(v.Over, Text(Line, "m_itemName"), r.Name, at, shrinks: true);
        DrawPrices(v.Over, r, at + At(CashShopWindow.LinePriceX, CashShopWindow.LinePriceY));
        DrawTag(v, r, at + At(35.1, 1.8), LineTag);
    }

    /// <summary>What a product costs and, struck through, what it cost before its sale.</summary>
    void DrawPrices(DrawLayer l, CashRow r, Vector2 at)
    {
        var face = pics.Get(Price);
        DrawRich(l, Named(face, "m_salePrice"), r.Price, at, shrinks: true);
        if (r.Before.Length == 0) return;
        var old = Named(face, "m_originalPrice");
        DrawRich(l, old, r.Before, at, shrinks: true);
        DrawPicture(l, StrikeOf(pics, Strike, Math.Min(64, DrawnWidth(old, r.Before) + 2)), at + new Vector2(old.Rect.Position.X, old.Rect.Position.Y + 9));
    }

    void DrawTag(RowView v, CashRow r, Vector2 at, Transform2D size)
    {
        if (r.SaleTag <= 0 || r.SaleTag >= tags.Length) return;
        var pic = TagOf(pics, r.SaleTag, size);
        DrawPicture(v.Over, pic, at);
        if (pic.Texts.Count > 0) DrawTurned(v, pic.Texts[0], assets.Str("$s_saletag_" + tags[r.SaleTag].ToLowerInvariant()), at);
    }
}
