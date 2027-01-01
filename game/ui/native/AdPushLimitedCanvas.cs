using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Shop;

namespace Ms2Godot.Ui.Native;

/// <summary>The window of a limited offer drawn natively: the picture of <see cref="AdPushLimitedWindow"/>. Its card is the market's own.</summary>
public sealed partial class AdPushLimitedCanvas : PlacedCanvas
{
    public const string Movie = "uiadpushlimiteddialog";
    const string Dialog = "UIAdvertisingPush_limited_max", Card = "UIAdvertisingPush_renderer_limited", Ground = Card + "/m_bg", Words = Card + "/m_content", Price = "UIAdvertisingPush_btn_price_big",
        Board = "UIMeratMarketDialog_limited_", Close = "export_btn_minimize",
        Title = "m_title", ItemName = "m_itemName", About = "m_desc", LeftGround = "m_remainBg", Left = "m_remain", GoneGround = "m_buyBg", Gone = "m_tfSoldOut", Cafe = "m_pcBang", Cover = "m_soldOut", CoverWords = "textField", Asked = "m_salePrice", Before = "m_originalPrice";
    static readonly StringName NodeName = "AdPushLimitedCanvas";
    static readonly Vector2 CardAt = At(AdPushLimitedWindow.CardX, AdPushLimitedWindow.CardY), PriceAt = At(AdPushLimitedWindow.CardX + 340, AdPushLimitedWindow.CardY + 232);

    readonly LimitedOfferView view;
    DrawLayer prices;

    public AdPushLimitedCanvas(AdPushLimitedWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        view = host.Window.View;
        Name = NodeName;
    }

    static NativePicture Paper(NativePictures p) => p.Part(Dialog, "paper", static (n, _) => n is null, 0, Transform2D.Identity);

    /// <summary>The ground of an offer that brings no board: without the box that stands in the movie until a board is there.</summary>
    static NativePicture Bare(NativePictures p) => p.Part(Ground, "default", static (n, _) => n == "m_defaultBg", 0, Transform2D.Identity);

    string AskedOf(MarketRow r) => r.Free ? assets.Str(MarketRow.Receive) : r.SalePrice;

    public static void Ask(NativePictures p)
    {
        Paper(p); Only(p, Dialog, Title); Bare(p);
        foreach (string n in new[] { ItemName, About }) Only(p, Words, n);
        foreach (string n in new[] { LeftGround, Left, GoneGround, Gone, Cafe }) Only(p, Card, n);
        if (p.Global) Only(p, Card, Cover);
        for (int i = 1; i <= 2; i++) p.Get(Board + "bg" + (char)('0' + i));
        Rests(p, Price);
        Rests(p, Close);
        AskCoins(p);
    }

    protected override bool HasLight => false;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Paper(pics), Vector2.Zero);
        var title = Named(Only(pics, Dialog, Title), Title);
        DrawTextWithin(back, title, assets.Str(view.Title), Vector2.Zero, title.Rect.Size.X - 4);
        if (view.Row is not { } r) return;
        string board = Board + r.Ground;
        if (r.Banner) GroundIcon(new Rect2(CardAt, At(MeratMarketWindow.CardWidth, MeratMarketWindow.CardHeight)), r.Ground);
        else DrawPicture(back, r.Ground.Length > 0 && pics.Has(board) ? pics.Get(board) : Bare(pics), CardAt);
        // the original's dark ground of the prices is seen around their buttons too
        DrawPicture(front, Only(pics, Card, GoneGround), CardAt);
        if (r.TwoPrices && !r.Gone) DrawPicture(front, Only(pics, Card, GoneGround), CardAt - At(MeratMarketWindow.SecondPrice, 0));
        if (r.Name.Length > 0)
        {
            var name = Named(Only(pics, Words, ItemName), ItemName);
            // the movie makes a name smaller as the column it broke into, however narrow that is
            DrawRich(front, name, r.Name, CardAt, shrinks: true, freely: TooSmall(name, r.Name));
        }
        if (r.Desc.Length > 0) DrawRich(front, Named(Only(pics, Words, About), About), r.Desc, CardAt, shrinks: true);
        if (r.Remain.Length > 0)
        {
            DrawPicture(front, Only(pics, Card, LeftGround), CardAt);
            DrawRich(front, Named(Only(pics, Card, Left), Left), r.Remain, CardAt, middle: true, shrinks: true);
        }
        if (r.PcBang) DrawPicture(front, Only(pics, Card, Cafe), CardAt);
        if (view.InsteadOfPrice is { } words) DrawRich(front, Named(Only(pics, Card, Gone), Gone), assets.Str(words), CardAt, middle: true, shrinks: true);
        if (view.Covered) DrawCover(front, r);
    }

    /// <summary>The global movie's dark ground over a card of which none is left or whose time is over. Its price is still seen under it.</summary>
    void DrawCover(DrawLayer l, MarketRow r)
    {
        if (view.InsteadOfPrice == null)
        {
            DrawOffer(l, AskedOf(r), r.Price, PriceAt);
            if (r.TwoPrices) DrawOffer(l, r.SalePrice2, r.Price2, PriceAt - At(MeratMarketWindow.SecondPrice, 0));
        }
        var cover = Only(pics, Card, Cover);
        DrawPicture(l, cover, CardAt);
        DrawRich(l, Named(cover, CoverWords), assets.Str(view.Cover), CardAt, shrinks: true);
    }

    void DrawOffer(DrawLayer l, string asked, string before, Vector2 at)
    {
        DrawPicture(l, pics.Get(Price, pics.State(Price, "up").End), at);
        DrawPrice(l, asked, before, at, "up");
    }

    protected override void Make()
    {
        base.Make();
        prices = NewLayer(inside: ButtonsIn);
    }

    /// <summary>The prices lie on their buttons, and stay where they are when one is pressed.</summary>
    protected override void FillMore(PlacedMarks m)
    {
        if ((m & PlacedMarks.Content) == 0) return;
        prices.Clear();
        if (view.Row is not { Gone: false } r) return;
        string look = view.CanBuy ? "up" : "disabled";
        DrawPrice(prices, AskedOf(r), r.Price, PriceAt, look);
        if (r.TwoPrices) DrawPrice(prices, r.SalePrice2, r.Price2, PriceAt - At(MeratMarketWindow.SecondPrice, 0), look);
    }

    /// <summary>What a button asks and, struck through, what it asked before the sale.</summary>
    void DrawPrice(DrawLayer l, string asked, string before, Vector2 at, string look)
    {
        var face = pics.Get(Price, pics.State(Price, look).End);
        // the movie never makes a price smaller, and drops the coin behind seven wide digits
        var now = Named(face, Asked);
        bool loses = LosesRows(now, asked);
        DrawRich(l, now, asked, at, shrinks: loses, freely: loses);
        if (before.Length == 0) return;
        var old = Named(face, Before);
        DrawRich(l, old, before, at, shrinks: true);
        DrawStrike(l, old, before, at);
    }

    protected override Face? FaceOf(in Place p) => (LimitedOfferSpot)p.Part switch
    {
        LimitedOfferSpot.Close => new(Close),
        LimitedOfferSpot.Buy or LimitedOfferSpot.Buy2 => new(Price) { State = view.CanBuy ? null : "disabled" },
        _ => null,
    };
}
