using System.Globalization;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The premium club's shop drawn natively: the picture of <see cref="VipGoodsShopWindow"/>. The lights on the cards are the movie's
/// own frames; the cards show them all at once, so each light is one layer with its picture once per card.</summary>
public sealed partial class VipGoodsShopCanvas : PlacedCanvas
{
    public const string Movie = "uivipgoodsshopdialog";
    const string Dialog = "UIVIPGoodsShopDialog", Card = Dialog + "_GoodsListRenderer", Film = Card + "/@1,0", BuyButton = Dialog + "_btn_merat", Strike = Dialog + "_mc_textstrike",
        FirstPage = Dialog + "_btn_page_first", PrevPage = "export_btn_page_prev", NextPage = "export_btn_page_next", Bar = "export_scroll", Tag = "export_market_saletag", Sparks = "export_effect_particle3",
        Paper = "ikNode_1", About = "m_benefitDesc", Number = "m_page", Effect = "m_vipEffectIcon",
        ItemName = "m_goodsName", Period = "m_salesDuration", Limit = "m_buyLimit", ItemsText = "m_bonusItemText", ItemsGround = "m_itemBg";
    const double AboutLine = 20, MostStrike = 160;
    const float SparksBy = 1.942f;
    static readonly StringName NodeName = "VipGoodsShopCanvas";
    static readonly Vector2 SparksAt = new(25.5f, 113.5f);
    /// <summary>The title and the two texts of the movie that have no name.</summary>
    static readonly string[] texts = ["m_title", "$s_vip_dialog_benefit_title", "$s_vip_goods_dialog_desc"];
    static readonly string[] cardTexts = [ItemName, Period, Limit, ItemsText];
    /// <summary>The original shows no ribbon for the fifth, "Special".</summary>
    static readonly string[] tags = ["None", "New", "Hot", "Event", "Sale"];
    static readonly Transform2D buySize = Scaled(VipGoodsShopWindow.BuyBy, 1);

    readonly VipGoodsShopWindow win;
    readonly VipGoodsView view;
    readonly List<Light> lights = new();
    DrawLayer boards, sparks;
    NativeSweep film;
    double clock;
    int cards = -1;

    /// <summary>One child of the cards' ground on all cards.</summary>
    sealed class Light { public DrawLayer Layer, Cut; public NativeSweep.Part Part; public LayerTrack Track; }

    public VipGoodsShopCanvas(VipGoodsShopWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        view = win.View;
        Name = NodeName;
    }

    public static void Ask(NativePictures p)
    {
        AskCommon(p, null, 0);
        AskBar(p, Bar, VipGoodsShopWindow.BarWide, VipGoodsShopWindow.AboutBarHigh - 2 * VipGoodsShopWindow.Arrow);
        Boards(p); TextsOf(p); Only(p, Dialog, Effect); Only(p, Dialog, About); Only(p, Dialog, Number);
        p.Tracks(Film, stencils: true);
        p.Sweep(Sparks);
        Only(p, Card, ItemsGround);
        foreach (string s in cardTexts) Only(p, Card, s);
        Rests(p, BuyButton, f => p.Get(BuyButton, f, buySize)); AskStrikes(p, Strike, MostStrike);
        Rests(p, FirstPage); Rests(p, PrevPage); Rests(p, NextPage);
        for (int i = 1; i < tags.Length; i++) TagOf(p, i);
        AskSlots(p); AskSlotLight(p, VipGoodsShopWindow.ItemSize);
    }

    static NativePicture Boards(NativePictures p) => p.Part(Dialog, "boards", static (n, _) => n is null or Paper, 0, Transform2D.Identity);
    static NativePicture TagOf(NativePictures p, int tag) => p.Get(Tag, p.State(Tag, tags[tag]).End);
    static NativePicture TextsOf(NativePictures p) => Boards(p);

    protected override string BarOf(int list) => list == 0 ? Bar : null;
    protected override bool HasLight => false;

    // ---- the lights of the cards

    protected override void Make()
    {
        boards = NewLayer();
        NativeSweep.Cover cover = null;
        DrawLayer cut = null;
        film = pics.Tracks(Film, stencils: true);
        foreach (var part in film.Parts)
        {
            if (part.Pictures == null) continue;
            if (part.Behind != cover) (cover, cut) = (part.Behind, part.Behind == null ? null : NewLayer());
            var layer = NewLayer(part.Add, cut);
            lights.Add(new Light { Layer = layer, Cut = cut, Part = part, Track = new LayerTrack(layer, part) });
        }
        base.Make();
        sparks = NewLayer(true);
        RenderingServer.CanvasItemSetTransform(sparks.Id, new Transform2D(new Vector2(SparksBy, 0), new Vector2(0, SparksBy), SparksAt));
        Pose();
    }

    protected override bool Moves => cards > 0 && !Still || base.Moves;
    /// <summary>The lights of the cards stand: for the check of what the window does without them.</summary>
    internal bool Still { get => still; set { still = value; if (!value) Wake(); } }
    bool still;
    protected override void Move(double delta)
    {
        base.Move(delta);
        if (cards <= 0 || Still) return;
        clock = (clock + delta) % (film.Frames / film.Fps);
        Pose();
    }
    void Pose()
    {
        int frame = (int)(clock * film.Fps);
        foreach (var l in lights) l.Track.Show(frame);
    }

    /// <summary>The lights stand on as many cards as the page has.</summary>
    void LightCards(int count)
    {
        if (count == cards) return;
        cards = count;
        DrawLayer cut = null;
        foreach (var l in lights)
        {
            if (l.Cut != cut && l.Cut != null)
            {
                l.Cut.Clear();
                if (count > 0) NativeSweep.FillStencil(l.Cut, OnCards(ShapeOf(l.Part.Behind), count));
            }
            cut = l.Cut;
            l.Layer.Clear();
            // the layer moves by the frame, which turns and stretches the way from card to card too
            var way = l.Part.Frames[l.Part.First];
            for (int i = 0; i < count; i++) DrawPicture(l.Layer, l.Part.Pictures[0], way.Xf.AffineInverse().BasisXform(CardAt(i)), l.Part.Add);
        }
    }

    static Vector2 CardAt(int i) { var (x, y) = VipGoodsShopWindow.CardAt(i); return At(VipGoodsShopWindow.CardsX + x, VipGoodsShopWindow.CardsY + y); }

    /// <summary>The masks of the lights stand still: a shape, or a plain box.</summary>
    static Vector2[] ShapeOf(NativeSweep.Cover mask)
    {
        var (a, d) = (mask.Box.Position, mask.Box.End);
        var shape = mask.Shape ?? [a, new(d.X, a.Y), d, a, d, new(a.X, d.Y)];
        return mask.Frames is [var xf, ..] ? Array.ConvertAll(shape, p => xf * p) : shape;
    }

    static Vector2[] OnCards(Vector2[] shape, int count)
    {
        var all = new Vector2[shape.Length * count];
        for (int i = 0; i < all.Length; i++) all[i] = shape[i % shape.Length] + CardAt(i / shape.Length);
        return all;
    }

    // ---- the window

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        boards.Clear(); sparks.Clear();
        DrawPicture(boards, Boards(pics), Vector2.Zero);
        LightCards(view.End - view.First);
        if (view.EffectIcon.Length > 0) GroundIcon(Box(41, 128, 60, 60), view.EffectIcon); else DrawPicture(back, Only(pics, Dialog, Effect), Vector2.Zero);
        pics.Sweep(Sparks).Draw(sparks);
        foreach (string s in texts)
        {
            var t = s[0] == '$' ? TextsOf(pics).Texts.Find(x => x.Initial == s) : Named(Only(pics, Dialog, s), s);
            DrawTextWithin(front, t, assets.Str(t.Initial), Vector2.Zero, t.Rect.Size.X - 4);
        }
        DrawText(front, Named(Only(pics, Dialog, Number), Number), (view.Page + 1).ToString(CultureInfo.InvariantCulture), Vector2.Zero);
    }

    protected override Face? FaceOf(in Place p) => (ClubShopSpot)p.Part switch
    {
        ClubShopSpot.Close => new(Exit),
        ClubShopSpot.Item => SlotFace(p),
        ClubShopSpot.Buy => new(BuyButton) { Wide = VipGoodsShopWindow.BuyWide },
        ClubShopSpot.First => new(FirstPage),
        ClubShopSpot.Prev => new(PrevPage),
        ClubShopSpot.Next => new(NextPage),
        _ => null,
    };

    protected override void DrawRow(int list, int index, RowView v)
    {
        if (list == 0)
        {
            var t = Named(Only(pics, Dialog, About), About);
            var block = BlockOf(t, assets.Str(t.Initial).TrimEnd());
            t = t with { Rect = new Rect2(0, 0, t.Rect.Size.X, block.Height + 4) };
            DrawBlock(v.Over, t, block, Vector2.Zero, v.Top);
            win.SetAbout(block.Height + 4, block.Count > 1 ? block.Lines[1].Top - block.Lines[0].Top : AboutLine);
            return;
        }
        for (int i = view.First + index * VipGoodsShopWindow.InRow; i < Math.Min(view.End, view.First + (index + 1) * VipGoodsShopWindow.InRow); i++)
            DrawCard(v, view.Rows[i], i, At(i % VipGoodsShopWindow.InRow * VipGoodsShopWindow.CardX, 0));
    }

    void DrawCard(RowView v, ClubGoodsRow r, int row, Vector2 at)
    {
        int items = Math.Min(VipGoodsShopWindow.Items, r.Items.Count);
        if (items > 0)
        {
            DrawPicture(v.Under, Only(pics, Card, ItemsGround), at);
            var t = CardText(ItemsText);
            DrawTextWithin(v.Over, t, assets.Str(t.Initial), at, t.Rect.Size.X - 4);
        }
        for (int k = 0; k < items; k++) RowSlot(v, at + At(VipGoodsShopWindow.ItemAt(k, items), VipGoodsShopWindow.ItemY), VipGoodsShopWindow.ItemSize, view, r.Items[k].Slot);
        DrawRich(v.Over, CardText(ItemName), r.Name, at, shrinks: true);
        if (r.Period.Length > 0) DrawRich(v.Over, CardText(Period), r.Period, at, shrinks: true);
        if (r.Limit.Length > 0) DrawRich(v.Over, CardText(Limit), r.Limit, at, shrinks: true);
        DrawPrices(v.Over, r, at + At(VipGoodsShopWindow.BuyX, VipGoodsShopWindow.BuyY), !view.CanBuy(row));
        DrawTag(v, r, at + At(1, 1));
    }

    PictureText CardText(string name) => Named(Only(pics, Card, name), name);

    /// <summary>The button's price and, struck through, the one before a reduction.</summary>
    void DrawPrices(DrawLayer l, ClubGoodsRow r, Vector2 at, bool off)
    {
        var face = pics.Get(BuyButton, pics.State(BuyButton, off ? "disabled" : "up").End, buySize);
        DrawRich(l, Named(face, "m_salePrice"), r.PriceText, at, shrinks: true);
        if (r.OldPrice <= 0) return;
        var old = Named(face, "m_originalPrice");
        string before = r.OldPrice.ToString(CultureInfo.InvariantCulture);
        DrawRich(l, old, before, at, shrinks: true);
        DrawPicture(l, StrikeOf(pics, Strike, Math.Min(MostStrike, DrawnWidth(old, before) + 2)), at + new Vector2(old.Rect.Position.X, old.Rect.Position.Y + 9));
    }

    void DrawTag(RowView v, ClubGoodsRow r, Vector2 at)
    {
        if (r.SaleTag <= 0 || r.SaleTag >= tags.Length) return;
        var pic = TagOf(pics, r.SaleTag);
        DrawPicture(v.Over, pic, at);
        if (pic.Texts.Count > 0) DrawTurned(v, pic.Texts[0], assets.Str("$s_saletag_" + tags[r.SaleTag].ToLowerInvariant()), at);
    }
}
