using System.Globalization;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The film of a drawn coupon, drawn from <see cref="NativeRandomCoupon"/>. The card and its lights are drawn once and each frame sets
/// their places and colours; only the clips that play frames of their own (the sparks, the fireworks) draw a picture anew. A film that
/// stands draws nothing. The pictures and how they move come from the player's own movie files.
/// </summary>
public sealed partial class RandomCouponCanvas : NativeWindowCanvas
{
    public const string Movie = "uirandomcoupon";
    const string Back = "UIRandomCoupon_fla.bg_2", Payback = "RandomCouponUI/m_couponPayback", Sale = "RandomCouponUI/m_couponSale", Button = "UIRandomCoupon_Button";
    const string Lights = "m_eff1", Fireworks = "m_eff2", Until = "m_expiredDate", ButtonPart = "m_button";
    const string PaybackTitle = "$s_random_coupon_payback_text", SaleTitle = "$s_random_coupon_sale_text", ButtonText = "$s_common_confirm";
    /// <summary>The ground's own size, which it is stretched from.</summary>
    static readonly Vector2 Whole = new(1920, 1200);
    /// <summary>The part of the card the light that runs over it is seen in.</summary>
    static readonly Rect2 Seen = new(4, 2, 580, 310);
    /// <summary>The depths that part covers.</summary>
    const int FirstSeen = 17, LastSeen = 19;
    static readonly Vector2 ButtonAt = new(0, 1.9f);
    static readonly StringName NodeName = "RandomCoupon";

    /// <summary>A child of a clip: it moves with the clip's frames, and when it is a clip itself it plays its own from the frame it comes in.</summary>
    sealed class Moving
    {
        public LayerTrack Track;
        public NativePicture[] Pictures;
        public NativePicture Drawn;
        public int First;
        public List<Moving> Inside;
        /// <summary>The frame it is in when its clip is in <paramref name="frame"/>: it is made and steps on at once, but for one that is there from the start.</summary>
        public int Of(int frame, int count) => Math.Clamp(frame - First + (First > 0 ? 1 : 0), 0, count - 1);
    }

    sealed class Card
    {
        public DrawLayer Layer;
        public readonly List<Moving> Parts = new();
        public Moving Lights, Fireworks;
        public readonly List<DrawLayer> Numbers = new();
        public DrawLayer Until, Button;
    }

    readonly NativeRandomCoupon film;
    readonly Card[] cards = new Card[2];
    DrawLayer ground;
    LayerTrack groundTrack;
    int look = -1;

    public RandomCouponCanvas(NativeRandomCoupon film, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, film, assets, art, image, missing)
    {
        this.film = film;
        Name = NodeName;
    }

    /// <summary>The pictures of both cards, flattened before the film is made.</summary>
    public static void Ask(NativePictures pics)
    {
        pics.Tracks(Back);
        foreach (string card in new[] { Payback, Sale }) foreach (var p in pics.Tracks(card).Parts) AskPart(pics, card, p);
        foreach (string state in new[] { "up", "over", "down" }) for (int f = pics.State(Button, state).First; f <= pics.State(Button, state).End; f++) pics.Get(Button, f);
        Shade(pics, Payback); Shade(pics, Sale);
    }

    static void AskPart(NativePictures pics, string clip, NativeSweep.Part p)
    {
        if (p.Pictures != null || p.Name == ButtonPart) return;
        string path = PathOf(clip, p);
        if (p.Name is Lights or Fireworks) { foreach (var inside in pics.Tracks(path).Parts) AskPart(pics, path, inside); return; }
        for (int f = pics.Timeline(path).Frames - 1; f >= 0; f--) pics.Get(path, f);
    }

    static string PathOf(string clip, NativeSweep.Part p) => p.Name != null ? clip + "/" + p.Name : clip + "/" + NativeArt.Standing + p.Depth.ToString(CultureInfo.InvariantCulture) + "," + p.First.ToString(CultureInfo.InvariantCulture);

    /// <summary>What lies under the button on its own ground.</summary>
    static NativePicture Shade(NativePictures pics, string card) => pics.Part(card + "/" + ButtonPart, "shade", static (n, _) => string.IsNullOrEmpty(n), 0, Transform2D.Identity);

    protected override void Make()
    {
        ground = NewLayer();
        var back = pics.Tracks(Back).Parts[0];
        var dark = NewLayer(ground);
        DrawPicture(dark, back.Pictures[0], Vector2.Zero);
        groundTrack = new LayerTrack(dark, back);
        for (int i = 0; i < cards.Length; i++) cards[i] = NewCard(i == 0 ? Payback : Sale, i == 0 ? PaybackTitle : SaleTitle);
    }

    Card NewCard(string clip, string title)
    {
        var c = new Card { Layer = NewLayer() };
        RenderingServer.CanvasItemSetVisible(c.Layer.Id, false);
        DrawLayer seen = null;
        foreach (var p in pics.Tracks(clip).Parts.OrderBy(static p => p.Depth))
        {
            var under = c.Layer;
            if (p.Depth is >= FirstSeen and <= LastSeen)
            {
                if (seen == null)
                {
                    seen = NewLayer(c.Layer);
                    RenderingServer.CanvasItemSetCustomRect(seen.Id, true, Seen);
                    RenderingServer.CanvasItemSetClip(seen.Id, true);
                }
                under = seen;
            }
            var m = NewMoving(under, clip, p, title);
            c.Parts.Add(m);
            if (p.Name == Lights) c.Lights = m;
            else if (p.Name == Fireworks) c.Fireworks = m;
            else if (p.Name == Until) c.Until = NewLayer(m.Track.Layer);
            else if (p.Name == ButtonPart)
            {
                DrawPicture(m.Track.Layer, Shade(pics, clip), Vector2.Zero);
                c.Button = NewLayer(m.Track.Layer);
            }
            else if (p.Name != null && p.Name != "m_bg") c.Numbers.Add(m.Track.Layer);
        }
        return c;
    }

    Moving NewMoving(DrawLayer under, string clip, NativeSweep.Part p, string title)
    {
        var l = NewLayer(under, p.Add);
        var m = new Moving { Track = new LayerTrack(l, p, adds: true), First = p.First };
        if (p.Name is Lights or Fireworks)
        {
            m.Inside = new();
            foreach (var inside in pics.Tracks(PathOf(clip, p)).Parts.OrderBy(static x => x.Depth)) m.Inside.Add(NewMoving(l, PathOf(clip, p), inside, null));
            return m;
        }
        if (p.Pictures == null && p.Name != ButtonPart)
        {
            string path = PathOf(clip, p);
            var all = new NativePicture[pics.Timeline(path).Frames];
            for (int f = 0; f < all.Length; f++) all[f] = pics.Get(path, f);
            if (all.Length > 1) { m.Pictures = all; return m; }
            Still(all[0]);
        }
        else if (p.Pictures != null) Still(p.Pictures[0]);
        return m;

        void Still(NativePicture picture)
        {
            DrawPicture(l, picture, Vector2.Zero);
            // the card and its lights have the title on them
            if (title != null && p.Name is null or "m_bg" && picture.Texts.Count > 0) DrawText(l, picture.Texts[0], assets.Str(title), Vector2.Zero);
        }
    }

    protected override void Fill()
    {
        var marks = film.TakeMarks();
        var card = cards[film.Payback ? 0 : 1];
        if ((marks & NativeRandomCoupon.Marks.Place) != 0)
        {
            RenderingServer.CanvasItemSetTransform(ground.Id, new Transform2D(0, new Vector2((float)film.StageWidth, (float)film.StageHeight) / Whole, 0, Vector2.Zero));
            foreach (var c in cards) RenderingServer.CanvasItemSetTransform(c.Layer.Id, new Transform2D(0, new Vector2((float)film.X, (float)film.Y)));
        }
        if ((marks & NativeRandomCoupon.Marks.Texts) != 0)
        {
            foreach (var c in cards) RenderingServer.CanvasItemSetVisible(c.Layer.Id, c == card);
            DrawTexts(card);
        }
        groundTrack.Show(film.GroundFrame);
        foreach (var m in card.Parts)
            if (m == card.Lights && !film.Lit || m == card.Fireworks && !film.Fireworks) m.Track.Show(-1);
            else Step(m, film.Frame);
        if (look != film.ButtonLook)
        {
            look = film.ButtonLook;
            foreach (var c in cards) DrawButton(c.Button);
        }
        film.Drawn();
    }

    static void Step(Moving m, int frame)
    {
        m.Track.Show(frame);
        if (!m.Track.Seen(frame)) return;
        if (m.Inside != null) { foreach (var inside in m.Inside) Step(inside, Math.Max(0, frame - m.First + 1)); return; }
        if (m.Pictures == null) return;
        var now = m.Pictures[m.Of(frame, m.Pictures.Length)];
        if (now == m.Drawn) return;
        m.Drawn = now;
        m.Track.Layer.Clear();
        DrawPicture(m.Track.Layer, now, Vector2.Zero);
    }

    void DrawTexts(Card c)
    {
        string number = film.Number.ToString(CultureInfo.InvariantCulture);
        string clip = film.Payback ? Payback : Sale;
        var text = film.Payback ? pics.Get(clip + "/m_merat").Texts[0] : pics.Get(clip + "/m_sale").Texts[0];
        string html = film.Payback ? number + " <IMG SRC='export_common_icon_bluemerat_large' VSPACE='-4'>" : number + "%";
        foreach (var l in c.Numbers) { l.Clear(); DrawRich(l, text, html, Vector2.Zero, middle: true, shrinks: true); }
        c.Until.Clear();
        DrawRich(c.Until, pics.Get(clip + "/" + Until).Texts[0], film.Until, Vector2.Zero, middle: true, shrinks: true);
    }

    void DrawButton(DrawLayer l)
    {
        l.Clear();
        var p = pics.Get(Button, look);
        DrawPicture(l, p, ButtonAt);
        if (p.Texts.Count > 0) DrawText(l, p.Texts[0], assets.Str(ButtonText), ButtonAt);
    }
}
