using System;
using System.Collections.Generic;
using Godot;
using Ms2.Ui.Hud;
using PieceKind = Ms2.Ui.Hud.NativeGuide.PieceKind;
using Spot = Ms2.Ui.Hud.NativeGuide.Spot;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The guide over the field, drawn from <see cref="NativeGuide"/> with the clips of the player's own movie file: the tutorial's line,
/// the summary's panel, the tip and the arrows. What they say is drawn once; then only layers move and fade.
/// </summary>
public sealed partial class GuideCanvas : NativeWindowCanvas, IGuideMeasure
{
    public const string Movie = "uiguideevent";
    static readonly StringName NodeName = "Guide";
    const string Tutorial = "guide_tutorial", Summary = "guide_summary", Container = "m_text/container", Skip = "m_text/skipIcon", Pieces = "instance";
    const string TutorialText = "guide_tutorial_text", SummaryText = "guide_summary_text", Sign = "guide_summary_icon", SummaryPlate = "guide_summary_bg", Dummy = "m_bgdummy";
    const string Key = "guide_key", KeyPlate = "guide_key/bg", KeySign = "guide_key/arrow";
    const string TipClip = "guide_textTip", TipGround = "m_bg", TipClose = "close", TipText = "textField", CloseButton = "export_btn_exit";
    const string Balloon = "guide_bodyAttach", BalloonPlate = "guide_bodyAttach/bg";
    static readonly string[] Swings = ["guide_upAni", "guide_rightAni", "guide_dnAni", "guide_leftAni"];
    static readonly string[] Tips = ["guide_upArrowAttach", "guide_rightArrowAttach", "guide_dnArrowAttach", "guide_leftArrowAttach"];
    static readonly string[] Arrows = ["guide_upArrow", "guide_rightArrow", "guide_dnArrow", "guide_leftArrow"];
    static readonly string[] Directions = ["Up", "Down", "Left", "Right"];
    static readonly Vector2[] DirectionsAt = [new(62, -30), new(62, 30), new(0, 30), new(124, 30)];
    static readonly Vector2 KeySize = new(62, 60), BalloonSize = new(74, 76), PlateSize = new(88, 90), KeySignAt = new(20, 11);
    const string KeyUp = "normal_up", KeyOver = "select_up";
    /// <summary>A field of a text whose field the movie makes as wide as it is.</summary>
    static readonly Vector2 Unbounded = new(8000, 400);

    static readonly NoticeFilm.Rules TutorialRules = new() { Holes = [Container], Moved = [Skip] };
    static readonly NoticeFilm.Rules SummaryRules = new() { Holes = [Dummy, Container] };
    static readonly NoticeFilm.Rules LineRules = new() { Holes = [Pieces] };
    static readonly NoticeFilm.Rules TipRules = new() { Holes = [TipGround, TipClose] };
    static readonly NoticeFilm.Rules SwingRules = new() { Holes = [Pieces] };

    /// <summary>A pane's layers: the tutorial's band, or the panel of a summary and of all lines on a phone.</summary>
    sealed class PaneSheet
    {
        public bool Band, Shows, Gone;
        public DrawLayer Under, Plate, Line, Pieces, Skip;
        public NoticeFilm Film, LineFilm;
        public Vector3 Stretched;
        public string SkipLook;
        public int Turn;
        public (double, double, double) Seat, LineSeat;
    }

    sealed class TipSheet
    {
        public DrawLayer Under, Ground;
        public NoticeFilm Film;
        public Part Close;
        public Vector2 Stretched;
        public int Turn;
        public (double, double, double) Seat;
    }

    /// <summary>One arrow's layers, for its direction; the next arrow that way uses them again.</summary>
    sealed class ArrowSheet
    {
        public NativeGuide.Arrow Of;
        public int Side;
        public bool Plain, Shows;
        public DrawLayer Under, Body, Tip;
        public NoticeFilm Swing, TipFilm;
        public (double, double, double) Seat, TipSeat;
    }

    readonly NativeGuide part;
    readonly PaneSheet[] panes = new PaneSheet[2];
    readonly List<ArrowSheet> arrows = new();
    DrawLayer paneLayer, arrowLayer, tipLayer;
    TipSheet tip;
    PictureText tutorialText, summaryText, balloonText, keyText, tipText;
    bool phone;
    int measured;

    public GuideCanvas(NativeGuide part, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, part, assets, art, image, missing)
    {
        this.part = part;
        Name = NodeName;
    }

    public static void Ask(NativePictures pics)
    {
        NoticeFilm.Ask(pics, Tutorial, TutorialRules);
        NoticeFilm.Ask(pics, Tutorial + "/" + Container, LineRules);
        NoticeFilm.Ask(pics, Summary, SummaryRules);
        NoticeFilm.Ask(pics, Summary + "/" + Container, LineRules);
        NoticeFilm.Ask(pics, TipClip, TipRules);
        foreach (string s in new[] { TutorialText, SummaryText, Balloon, SummaryPlate, BalloonPlate, TipClip + "/" + TipGround }) pics.Get(s);
        foreach (string look in new[] { KeyUp, KeyOver }) pics.Get(KeyPlate, pics.FrameOf(KeyPlate, look));
        pics.Get(Key);
        foreach (string way in Directions) pics.Get(KeySign, pics.FrameOf(KeySign, way));
        foreach (int frame in pics.Timeline(Sign).Labels.Values) pics.Get(Sign, frame);
        foreach (string s in Swings) NoticeFilm.Ask(pics, s, SwingRules);
        foreach (string s in Tips) NoticeFilm.Ask(pics, s);
        foreach (string s in Arrows) NoticeFilm.Ask(pics, s);
        Rests(pics, CloseButton);
        FieldOf(pics, TutorialText);
        FieldOf(pics, SummaryText);
        FieldOf(pics, Balloon);
        FieldOf(pics, Key);
    }

    static PictureText FieldOf(NativePictures pics, string symbol)
    {
        foreach (var t in pics.Get(symbol).Texts) if (t.Name == TipText) return t;
        pics.Fail($"{symbol}: no text");
        return new PictureText(TipText, new Rect2(0, 0, 1, 1), default, Vector2.One, default, "");
    }

    protected override void Make()
    {
        paneLayer = NewLayer();
        arrowLayer = NewLayer();
        tipLayer = NewLayer();
        (tutorialText, summaryText, balloonText, keyText) = (Unbound(FieldOf(pics, TutorialText)), Unbound(FieldOf(pics, SummaryText)), FieldOf(pics, Balloon), FieldOf(pics, Key));
        tip = NewTip();
        foreach (var t in tip.Film.Texts) if (!IsTitle(t)) tipText = t.Field;
        phone = part.Phone;
        part.SkipWord = Bare(assets.Str("$s_guideevent_skip"));

        static PictureText Unbound(PictureText t) => t with { Rect = new Rect2(t.Rect.Position, Unbounded) };
    }

    public override void TextChanged()
    {
        base.TextChanged();
        if (Filled) part.Measure = this;
    }

    protected override void Fill()
    {
        if (measured != TextPercent) { measured = TextPercent; part.Measure = this; }
        bool anew = part.Anew;
        part.Anew = false;
        if (phone != part.Phone)
        {
            phone = part.Phone;
            foreach (var pane in panes) if (pane != null) pane.Turn = 0;
        }
        FillLine(anew);
        FillArrows(anew);
        FillTip(anew);
        part.Drawn();
    }

    static void Seat(DrawLayer layer, ref (double, double, double) had, double x, double y, double scale)
    {
        if (had == (x, y, scale)) return;
        had = (x, y, scale);
        Put(layer, new Transform2D(new Vector2((float)scale, 0), new Vector2(0, (float)scale), new Vector2((float)x, (float)y)));
    }

    static void See(DrawLayer layer, ref bool shows, bool now)
    {
        if (shows == now) return;
        shows = now;
        RenderingServer.CanvasItemSetVisible(layer.Id, now);
    }

    // ---- the lines

    void FillLine(bool anew)
    {
        var line = part.OnlyArrows ? null : part.Shown;
        bool band = line is { Tutorial: true } && !phone;
        for (int i = 0; i < panes.Length; i++)
            if (panes[i] is { Shows: true } other && (line == null || other.Band != band)) { See(other.Under, ref other.Shows, false); other.Turn = 0; }
        if (line == null) return;
        ref var pane = ref panes[band ? 0 : 1];
        pane ??= NewPane(band);
        See(pane.Under, ref pane.Shows, true);
        var (x, y, scale) = part.LineSeat;
        Seat(pane.Under, ref pane.Seat, x, y, scale);
        pane.Film.Show(line.Frame);
        pane.LineFilm.Show(line.LineFrame);
        if (!band) DrawPlate(pane, line, anew);
        if (band && anew) PlaceSkip(pane);
        if (anew || pane.Turn != line.Turn || pane.Gone != line.Leaving)
        {
            (pane.Turn, pane.Gone) = (line.Turn, line.Leaving);
            if (band) PlaceSkip(pane);
            pane.Pieces.Clear();
            if (pieceLayers.TryGetValue(pane.Pieces, out var had))
            {
                foreach (var layer in had.Layers) layer.Clear();
                pieceLayers[pane.Pieces] = (had.Layers, 0);
            }
            // the movie takes a line's words away as its pane begins to go
            if (!line.Leaving) foreach (var p in line.Pieces) DrawPiece(pane.Pieces, p, line.Tutorial && band);
            pane.SkipLook = null;
        }
        Seat(pane.Line, ref pane.LineSeat, line.X, line.Y, line.Scale);
        FillSkip(pane, line);
    }

    PaneSheet NewPane(bool band)
    {
        var pane = new PaneSheet { Band = band, Under = NewLayer(paneLayer) };
        if (!band) pane.Plate = NewLayer(pane.Under);
        string clip = band ? Tutorial : Summary;
        pane.Film = new NoticeFilm(this, pics, pane.Under, clip, band ? TutorialRules : SummaryRules);
        pane.Line = NewLayer(pane.Film.Hole(Container));
        pane.LineFilm = new NoticeFilm(this, pics, pane.Line, clip + "/" + Container, LineRules);
        pane.Pieces = NewLayer(pane.LineFilm.Hole(Pieces));
        if (!band) pane.Skip = NewLayer(pane.Film.Hole(Container));
        RenderingServer.CanvasItemSetVisible(pane.Under.Id, false);
        return pane;
    }

    /// <summary>The key's sign at the band's end, which stands at the screen's edge.</summary>
    void PlaceSkip(PaneSheet pane)
    {
        var at = pics.PlaceOf(Tutorial + "/m_text", "skipIcon") ?? Vector2.Zero;
        Put(pane.Film.Hole(Skip), new Transform2D(0, new Vector2((float)part.SkipX - at.X, 0)));
        foreach (var t in pane.Film.Texts) t.Say(assets.Str(t.Field.Initial));
        pane.Film.Renew();
        pane.Film.Write((t, _) => DrawText(t.Layer, t.Field, t.Text, Vector2.Zero, whole: true));
    }

    /// <summary>The panel's plate, which opens and closes from its middle.</summary>
    void DrawPlate(PaneSheet pane, NativeGuide.Line line, bool anew)
    {
        if (pics.PlaceAt(Summary, Dummy, line.Frame) is not { } at) return;
        float tall = (float)(line.PlateH / NativeGuide.PlateHeight);
        var size = new Vector3((float)line.PlateW / PlateSize.X, at.At.Y.Length() * tall, at.Alpha);
        if (size == pane.Stretched && !anew) return;
        pane.Stretched = size;
        pane.Plate.Clear();
        DrawPicture(pane.Plate, pics.Get(SummaryPlate, 0, Sized(size.X, size.Y)), new Vector2(0, at.At.Origin.Y * tall));
        RenderingServer.CanvasItemSetModulate(pane.Plate.Id, new Color(1, 1, 1, at.Alpha));
    }

    static Transform2D Sized(float x, float y) => new(new Vector2(x, 0), new Vector2(0, y), Vector2.Zero);

    void DrawPiece(DrawLayer under, NativeGuide.Piece p, bool tutorial)
    {
        var at = new Vector2((float)p.X, (float)p.Y);
        if (p.Kind == PieceKind.Words)
        {
            Words(under, tutorial ? tutorialText : summaryText, p.Text, at);
            return;
        }
        var layer = NewPieceLayer(under, at, (float)p.Scale);
        switch (p.Kind)
        {
            case PieceKind.Key: DrawKey(layer, p.Text, (float)p.W, Vector2.Zero, KeyUp); break;
            case PieceKind.Directions: for (int i = 0; i < Directions.Length; i++) DrawKey(layer, Directions[i], KeySize.X, DirectionsAt[i], KeyUp); break;
            default: DrawPicture(layer, pics.Get(Sign, SignFrame(p.Text)), Vector2.Zero); break;
        }
    }

    readonly Dictionary<DrawLayer, (List<DrawLayer> Layers, int Used)> pieceLayers = new();

    /// <summary>A layer for a piece that is drawn at its own size; a pane's next line takes the same ones again.</summary>
    DrawLayer NewPieceLayer(DrawLayer under, Vector2 at, float scale)
    {
        var (layers, used) = pieceLayers.TryGetValue(under, out var had) ? had : (new List<DrawLayer>(), 0);
        if (used == layers.Count) layers.Add(NewLayer(under));
        pieceLayers[under] = (layers, used + 1);
        var layer = layers[used];
        Put(layer, new Transform2D(new Vector2(scale, 0), new Vector2(0, scale), at));
        return layer;
    }

    void Words(DrawLayer layer, PictureText field, string html, Vector2 at)
    {
        if (html.Contains('<')) DrawRich(layer, field, html, at);
        else DrawText(layer, field, html, at, whole: true);
    }

    /// <summary>A key with its name, or with the sign of a direction.</summary>
    void DrawKey(DrawLayer layer, string name, float width, Vector2 at, string look)
    {
        DrawPicture(layer, pics.Get(KeyPlate, pics.FrameOf(KeyPlate, look), Sized(width / KeySize.X, 1)), at);
        int way = Array.IndexOf(Directions, name);
        if (way >= 0) DrawPicture(layer, pics.Get(KeySign, pics.FrameOf(KeySign, name)), at + KeySignAt);
        else if (TextPercent == 100) DrawText(layer, keyText with { Rect = new Rect2(0, keyText.Rect.Position.Y, width, keyText.Rect.Size.Y) }, name, at);
        // larger letters have the whole face of the key
        else DrawTextWithin(layer, keyText with { Rect = new Rect2(0, -2, width, 47) }, name, at, width, middle: true, most: KeyLetters);
    }

    /// <summary>A key's face is no higher than for letters half as large again.</summary>
    float KeyLetters => Math.Min(1f, 150f / TextPercent);

    int SignFrame(string name) => pics.Timeline(Sign).Labels.TryGetValue(name, out int frame) ? frame : 0;

    void FillSkip(PaneSheet pane, NativeGuide.Line line)
    {
        if (pane.Skip == null) return;
        string look = !line.Tutorial ? "" : part.LookOf(Spot.Skip) == "over" ? KeyOver : KeyUp;
        if (look == pane.SkipLook) return;
        pane.SkipLook = look;
        pane.Skip.Clear();
        if (look.Length == 0) return;
        var box = part.SkipBox;
        float s = (float)box.H / KeySize.Y;
        Put(pane.Skip, new Transform2D(new Vector2(s, 0), new Vector2(0, s), new Vector2((float)box.X, (float)box.Y)));
        DrawKey(pane.Skip, part.SkipWord, (float)box.W / s, Vector2.Zero, look);
    }

    // ---- the tip

    TipSheet NewTip()
    {
        var sheet = new TipSheet { Under = NewLayer(tipLayer) };
        sheet.Ground = NewLayer(sheet.Under);
        sheet.Film = new NoticeFilm(this, pics, sheet.Under, TipClip, TipRules);
        sheet.Close = NewPart(CloseButton, (int)Spot.Close, p => DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame), Vector2.Zero), NewLayer(sheet.Film.Hole(TipClose)));
        RenderingServer.CanvasItemSetVisible(sheet.Under.Id, false);
        return sheet;
    }

    static bool IsTitle(NoticeFilm.Words t) => t.Field.Initial.StartsWith('$');

    void FillTip(bool anew)
    {
        if (part.OnlyArrows || part.ShownTip is not { } shown)
        {
            if (tip.Turn == 0) return;
            tip.Turn = 0;
            RenderingServer.CanvasItemSetVisible(tip.Under.Id, false);
            return;
        }
        bool comes = tip.Turn != shown.Turn;
        if (comes) RenderingServer.CanvasItemSetVisible(tip.Under.Id, true);
        tip.Turn = shown.Turn;
        var (x, y, scale) = part.TipSeat;
        Seat(tip.Under, ref tip.Seat, x, y, scale);
        tip.Film.Show(shown.Frame);
        if (pics.PlaceAt(TipClip, TipGround, shown.Frame) is { } at)
        {
            // once it is wide it opens to the height of its words and stays so: going, it only fades
            bool wide = shown.Frame >= NativeGuide.TipOpens;
            var size = wide ? new Vector2((float)NativeGuide.TipWidth, (float)shown.GroundH) / 100 : new Vector2(at.At.X.Length(), at.At.Y.Length());
            var corner = wide ? Vector2.Zero : at.At.Origin;
            if (comes || anew || tip.Stretched != size)
            {
                tip.Stretched = size;
                tip.Ground.Clear();
                DrawPicture(tip.Ground, pics.Get(TipClip + "/" + TipGround, 0, Sized(size.X, size.Y)), corner);
            }
            RenderingServer.CanvasItemSetModulate(tip.Ground.Id, new Color(1, 1, 1, at.Alpha));
        }
        if (comes || anew)
        {
            foreach (var t in tip.Film.Texts) t.Say(IsTitle(t) ? assets.Str(t.Field.Initial) : shown.Text);
            tip.Film.Renew();
            tip.Film.Write((t, _) =>
            {
                if (IsTitle(t)) DrawRich(t.Layer, t.Field, t.Text, Vector2.Zero);
                else DrawRich(t.Layer, Tall(t.Field), t.Text, Vector2.Zero);
            });
            var close = phone ? NativeGuide.PhoneClose : default;
            float large = phone ? (float)close.W / 26 : 1;
            Put(tip.Close.Layer, new Transform2D(new Vector2(large, 0), new Vector2(0, large), phone ? new Vector2((float)close.X - 649, (float)close.Y - 16) : Vector2.Zero));
        }
        if (part.LookOf(Spot.Close) is var look && (comes || anew || tip.Close.State != look)) Show(tip.Close, look);
    }

    static PictureText Tall(PictureText t) => t with { Rect = new Rect2(t.Rect.Position, new Vector2(t.Rect.Size.X, 2000)) };

    // ---- the arrows

    void FillArrows(bool anew)
    {
        var all = part.Arrows;
        foreach (var sheet in arrows)
        {
            if (sheet.Of is not { } a) continue;
            if (a.Side == sheet.Side && Has(a)) continue;
            sheet.Of = null;
            See(sheet.Under, ref sheet.Shows, false);
        }
        for (int i = 0; i < all.Count; i++)
        {
            var a = all[i];
            ArrowSheet sheet = null;
            foreach (var s in arrows) if (s.Of == a) sheet = s;
            if (!a.Seen)
            {
                if (sheet != null) See(sheet.Under, ref sheet.Shows, false);
                continue;
            }
            bool comes = sheet == null;
            if (comes) (sheet = FreeSheet(a.Side, a.Plain)).Of = a;
            if (comes || anew) DrawBalloon(sheet, a);
            Seat(sheet.Under, ref sheet.Seat, a.X, a.Y, part.ArrowScale);
            sheet.Swing.Show(a.Frame);
            if (sheet.TipFilm != null)
            {
                Seat(sheet.Tip, ref sheet.TipSeat, a.TipX, a.TipY, 1);
                sheet.TipFilm.Show(a.Frame);
            }
            See(sheet.Under, ref sheet.Shows, true);
        }

        bool Has(NativeGuide.Arrow a)
        {
            for (int i = 0; i < all.Count; i++) if (all[i] == a) return true;
            return false;
        }
    }

    ArrowSheet FreeSheet(int side, bool plain)
    {
        foreach (var s in arrows) if (s.Of == null && s.Side == side && s.Plain == plain) return s;
        var sheet = new ArrowSheet { Side = side, Plain = plain, Under = NewLayer(arrowLayer) };
        RenderingServer.CanvasItemSetVisible(sheet.Under.Id, false);
        sheet.Swing = new NoticeFilm(this, pics, sheet.Under, plain ? Arrows[side] : Swings[side], plain ? null : SwingRules);
        if (!plain)
        {
            sheet.Body = NewLayer(sheet.Swing.Hole(Pieces));
            sheet.Tip = NewLayer(sheet.Swing.Hole(Pieces));
            sheet.TipFilm = new NoticeFilm(this, pics, sheet.Tip, Tips[side]);
        }
        arrows.Add(sheet);
        return sheet;
    }

    void DrawBalloon(ArrowSheet sheet, NativeGuide.Arrow a)
    {
        if (sheet.Plain) return;
        sheet.Body.Clear();
        DrawPicture(sheet.Body, pics.Get(BalloonPlate, 0, Sized((float)a.W / BalloonSize.X, (float)a.H / BalloonSize.Y)), Vector2.Zero);
        if (a.Key != null) DrawKey(sheet.Body, a.Key, (float)a.KeyW, new Vector2((float)(a.W - a.KeyW) / 2, 18), KeyUp);
        else if (a.Text.Length > 0)
        {
            var field = balloonText with { Rect = new Rect2(balloonText.Rect.Position, new Vector2((float)a.W - 25, (float)a.H - 65)) };
            DrawBlock(sheet.Body, field, BlockOf(field, Plain(a.Text)), Vector2.Zero);
        }
    }

    static PictureText Free(PictureText t) => t with { Rect = new Rect2(t.Rect.Position, Unbounded) };

    // ---- measures

    double IGuideMeasure.Words(bool tutorial, string html) => FieldWidth(tutorial ? tutorialText : summaryText, Bare(html));
    double IGuideMeasure.KeyName(string key) => Array.IndexOf(Directions, key) >= 0 ? 0 : FieldWidth(Free(keyText), key) * KeyLetters;
    double IGuideMeasure.Sign(string name) => pics.Get(Sign, SignFrame(name)).Bounds.Size.X;
    double IGuideMeasure.Tip(string html) => BlockOf(Tall(tipText), html).Height * tipText.Scale.Y;

    (double W, double H) IGuideMeasure.Balloon(string words)
    {
        var field = Free(balloonText);
        double wide = 0;
        foreach (string row in words.Split('\n')) wide = Math.Max(wide, FieldWidth(field, row));
        return (wide, words.Length == 0 ? 0 : BlockOf(field, Plain(words)).Height * field.Scale.Y);
    }

    /// <summary>A text without its markup.</summary>
    static string Bare(string html)
    {
        if (!html.Contains('<')) return html;
        var bare = new System.Text.StringBuilder(html.Length);
        bool inside = false;
        foreach (char c in html)
            if (c == '<') inside = true;
            else if (c == '>') inside = false;
            else if (!inside) bare.Append(c);
        return bare.ToString();
    }
}
