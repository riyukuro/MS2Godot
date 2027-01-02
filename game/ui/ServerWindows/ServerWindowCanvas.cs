using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.ServerWindows;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws <see cref="ServerWindow"/>: the panel of the original's window for what is picked up, and on it the client's own tabs,
/// buttons, choices and item slots, as the server's description lays them out.</summary>
public sealed partial class ServerWindowCanvas : PlacedCanvas, IServerWindowInk
{
    public const string Movie = ServerWindowDialogController.MovieName;
    const string Dialog = "itemgetopt_dialog", Tab = "export_btn_tab", Press = "export_btn_type_d_a", Before = "export_btn_page_prev", After = "export_btn_page_next", DarkBar = "export_scroll_dark";
    const double TabOwnWidth = 72, PressWide = 70, PressHigh = 31, StepOwn = 36;
    static readonly StringName NodeName = "ServerWindowCanvas";
    static readonly Func<string, string, bool> tabParts = static (n, _) => n is null or TextField;
    static readonly Color white = Colors.White, gold = new(0xffcf4aff), soft = new(0xc8c8c8ff), own = new(0x8fc8ffff), good = new(0x7be04aff),
        rowGround = new(0x00000050), marked = new(0xffc40030), groove = new(0x00000090), done = new(0x3f86c8ff), knob = new(0xe8e8e8ff), answer = new(0x20262eff), faint = new(0x8d9299ff);

    readonly ServerWindow win;
    readonly ServerWindowView view;

    public ServerWindow Window => win;

    public ServerWindowCanvas(ServerWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        view = win.View;
        Name = NodeName;
    }

    NativePicture Panel => pics.Fitted(Dialog, "m_bg", 0, At(win.Width, win.Height));
    NativePicture Ground => pics.Fitted(Dialog, "m_bg2", 0, At(ServerWindow.FieldWidth, win.Height - ServerWindow.FieldY - ServerWindow.FieldX));
    static NativePicture Title(NativePictures p) => p.Part(Dialog, "title", static (n, _) => n == TextField, 0, Transform2D.Identity);

    protected override bool HasLight => false;
    protected override string BarOf(int list) => DarkBar;
    protected override bool BarStays(int list) => false;

    /// <summary>A row of an open list, as the library has it.</summary>
    const double ListRowHigh = 26;

    public static void Ask(NativePictures p)
    {
        AskPlain(p, DarkBar, ServerWindow.BarWidth);
        p.Fitted(Dialog, "m_bg", 0, At(ServerWindow.W, ServerWindow.MostH));
        p.Fitted(Dialog, "m_bg2", 0, At(ServerWindow.FieldWidth, ServerWindow.MostH - ServerWindow.FieldY - ServerWindow.FieldX));
        Title(p);
        Rests(p, Press);
        AskStretched(p, Tab, ServerWindow.TabWidth / TabOwnWidth, part: tabParts);
        foreach (double wide in new[] { ServerWindow.WholeWidth, ServerWindow.BarredWidth })
        {
            AskStretched(p, DropDown, wide / 2 / DropDownWide);
            AskStretched(p, ListRow, wide / 2 / ListRowWide);
        }
        Only(p, CheckBox, TextField);
        AskSlots(p);
        var sizes = new ServerWindowSizes();
        AskSlotLight(p, sizes.Slot);
        AskStretched(p, Before, sizes.Arrow / StepOwn, sizes.Arrow / StepOwn); AskStretched(p, After, sizes.Arrow / StepOwn, sizes.Arrow / StepOwn);
        foreach (var (_, symbol) in ServerSigns.Symbols) Sign(p, symbol, Box(0, 0, sizes.Picture, sizes.Picture));
    }

    // ---- the letters

    /// <summary>What the window's texts are written with, all from the text of a check box.</summary>
    sealed class Letters(PictureText field)
    {
        public readonly PictureText Normal = field, Heading = Of(field, 3), Small = Of(field, -1);
        static PictureText Of(PictureText t, float by) => t with { Style = t.Style.OfSize(t.Style.Size + by) };
        public bool Has(PaintStyle s) => Is(Normal, s) || Is(Heading, s) || Is(Small, s);
        static bool Is(PictureText t, PaintStyle s) => ReferenceEquals(t.Style, s) || ReferenceEquals(t.Style.Wrapped(), s);
    }
    Letters letters;
    int measured;

    PictureText Written(ServerInk ink)
    {
        letters ??= new(Field(CheckBox, TextField));
        return ink switch
        {
            ServerInk.Heading => letters.Heading,
            ServerInk.Small => letters.Small,
            ServerInk.Button => Field(Press, TextField),
            _ => letters.Normal,
        };
    }
    static Color Tint(ServerInk ink) => ink switch { ServerInk.Heading or ServerInk.Title => gold, ServerInk.Small => soft, _ => white };

    /// <summary>The layout makes the room for these letters at every text size.</summary>
    protected override bool HasRoom(PictureText t) => letters?.Has(t.Style) == true;

    double IServerWindowInk.Width(string s, ServerInk ink) => Math.Ceiling(TextWidth(Written(ink), s));
    double IServerWindowInk.Height(string s, ServerInk ink, double width) => Math.Ceiling(WrappedHeight(Broken(ink, 0, 0, width, 0), s));

    /// <summary>The field whose room inside its rim is the place given.</summary>
    static PictureText In(PictureText t, double x, double y, double w, double h) => t with { Rect = Box(x - 2, y - 2, w + 4, h + 4) };
    PictureText Broken(ServerInk ink, double x, double y, double w, double h) =>
        In(Written(ink), x, y, w, h) with { Style = Written(ink).Style.Wrapped() };

    readonly Dictionary<(PaintStyle, string, double), string> cuts = new();
    /// <summary>The text, or as much of its beginning as there is room for.</summary>
    string Cut(PictureText t, string s, double width)
    {
        if (string.IsNullOrEmpty(s)) return "";
        if (cuts.TryGetValue((t.Style, s, width), out string cut)) return cut;
        if (cuts.Count > 400) cuts.Clear();
        return cuts[(t.Style, s, width)] = TextWidth(t, s) <= width ? s : Shorter();

        string Shorter()
        {
            int fits = 0, over = s.Length;
            while (over - fits > 1)
            {
                int n = (fits + over) / 2;
                if (TextWidth(t, Start(n)) <= width) fits = n; else over = n;
            }
            return Start(fits);
        }
        // a letter of two halves stays whole
        string Start(int n) => s[..(n > 0 && char.IsHighSurrogate(s[n - 1]) ? n - 1 : n)].TrimEnd() + "\u2026";
    }

    /// <summary>One line halfway down its place, cut where that ends.</summary>
    void Say(DrawLayer l, string s, ServerInk ink, double x, double y, double w, double h, ServerSide side, Color color)
    {
        var t = Written(ink);
        s = Cut(t, s, w);
        if (s.Length == 0) return;
        double free = side == ServerSide.Left ? 0 : Math.Max(0, w - TextWidth(t, s));
        DrawText(l, Beside(In(t, x, y, w, h + 30), y, h), s, At(side == ServerSide.Middle ? Math.Floor(free / 2) : Math.Floor(free), 0), color);
    }

    /// <summary>All of a text, in the lines it was measured in.</summary>
    void Tell(DrawLayer l, string s, ServerInk ink, double x, double y, double w, double h, ServerSide side, Color color)
    {
        if (string.IsNullOrEmpty(s)) return;
        var t = Broken(ink, x, y, w, h);
        var style = StyleOf(t);
        text.Draw(l.Id, style, text.Rich(style, Plain(s), t.Rect.Size.X, static _ => default), t.Rect, t.Start, color, l.Pages,
            side switch { ServerSide.Middle => HorizontalAlignment.Center, ServerSide.Right => HorizontalAlignment.Right, _ => HorizontalAlignment.Left });
    }

    /// <summary>A server's text on a button. One that begins as the client's own keys do is not looked up.</summary>
    string Label(PictureText t, string s, double width) => "<font>" + Plain(Cut(t, s, width)) + "</font>";

    // ---- the window

    static void Fill(DrawLayer l, double x, double y, double w, double h, Color c) => RenderingServer.CanvasItemAddRect(l.Id, Box(x, y, w, h), c, false);

    DrawLayer texts, lines, sign, bubble;
    bool signed;        // the sign is drawn: a window of the client's own has none
    protected override void Make()
    {
        base.Make();
        texts = NewLayer();
        lines = NewLayer();
        // the sign and what explains it lie over everything of the server's
        sign = NewLayer();
        signed = false;
        bubble = NewLayer();
    }

    public override void TextChanged()
    {
        base.TextChanged();
        if (Filled) Measure();
    }
    void Measure()
    {
        measured = TextPercent;
        letters = null;
        cuts.Clear();
        win.Measure(this);
    }
    protected override void Fill()
    {
        if (measured != TextPercent) Measure();
        base.Fill();
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Panel, Vector2.Zero);
        DrawPicture(back, Ground, At(ServerWindow.FieldX, ServerWindow.FieldY));
        // who speaks here is said by the sign beside the cross, whatever the server calls its window
        const double room = ServerWindow.TitleEnd - ServerWindow.Edge;
        var title = Named(Title(pics), TextField);
        title = title with { Rect = new Rect2(At(ServerWindow.Edge - 2, 0) with { Y = title.Rect.Position.Y }, At(room + 4, 0) with { Y = title.Rect.Size.Y }) };
        DrawText(back, title, Cut(title, view.Title, room), Vector2.Zero);
    }

    protected override void FillMore(PlacedMarks marks)
    {
        if ((marks & PlacedMarks.Content) == 0) return;
        texts.Clear();
        lines.Clear();
        if (signed != view.Signed)
        {
            signed = view.Signed;
            sign.Clear();
            if (signed) ServerMarkArt.Sign(sign, Box(ServerWindow.FromX, ServerWindow.CloseY, ServerMark.Wide, ServerMark.High), (float) ServerMark.Side, 1);
        }
        bubble.Clear();
        if (view.BubbleText is { Length: > 0 } means) DrawBubble(means);
        if (win.Warning is { H: > 0 } w) Tell(texts, view.Warning, ServerInk.Small, ServerWindow.Edge, w.Y, ServerWindow.W - 2 * ServerWindow.Edge, w.H, ServerSide.Middle, own);
        if (win.LineBox is { H: > 0 } b)
        {
            const double Pad = ServerWindow.LinePad;
            Fill(lines, b.X, b.Y, b.W, b.H, answer);
            Outline(lines, Box(b.X, b.Y, b.W, b.H), view.LineIsGood ? good : gold);
            Tell(lines, view.Line, ServerInk.Normal, b.X + Pad, b.Y + Pad, b.W - 2 * Pad, b.H - 2 * Pad, ServerSide.Left, view.LineIsGood ? good : white);
        }
    }

    void DrawBubble(string s)
    {
        const double Pad = ServerWindow.LinePad, Most = 260;
        double wide = Math.Min(Most, Math.Ceiling(TextWidth(Written(ServerInk.Normal), s)) + 2), high = ((IServerWindowInk) this).Height(s, ServerInk.Normal, wide);
        double right = ServerWindow.FromX + ServerMark.Wide, x = right - wide - 2 * Pad, y = ServerWindow.CloseY + ServerMark.High + 4;
        ServerMarkArt.Plate(bubble, Box(x, y, wide + 2 * Pad, high + 2 * Pad), 1);
        Tell(bubble, s, ServerInk.Normal, x + Pad, y + Pad, wide, high, ServerSide.Left, own);
    }

    static void Outline(DrawLayer l, Rect2 r, Color c) => ServerCanvas.Outline(l, r, 1, c);

    protected override Face? FaceOf(in Place p)
    {
        switch ((ServerSpot)p.Part)
        {
            case ServerSpot.Close: return new(Exit);
            case ServerSpot.From: return null;
            case ServerSpot.Tab:
            {
                var t = Named(pics.Part(Tab, "face", tabParts, 0, Transform2D.Identity), TextField);
                return new(Tab, Label(t, view.TabTitle(p.Index), t.Rect.Size.X - 4 + p.Width - TabOwnWidth)) { Html = true, Wide = TabOwnWidth, Part = tabParts, Selected = p.Index == view.Tab };
            }
            case ServerSpot.Foot: return p.Index < win.Foot.Count ? Pressed(win.Foot[p.Index]) : null;
            case ServerSpot.Button: return win.PieceOf(p.Hit) is var (_, button, _) ? Pressed(button) : null;
            case ServerSpot.Field: return win.PieceOf(p.Hit) is var (_, field, _) ? new(DropDown) { Wide = DropDownWide, Selected = field.Chosen, State = field.Off ? "disabled" : null } : null;
            case ServerSpot.Option: return win.PieceOf(p.Hit) is var (_, option, _) ? new(ListRow) { Wide = ListRowWide, High = ListRowHigh, Selected = option.Chosen } : null;
            case ServerSpot.Less: return new(Before) { Wide = StepOwn, High = StepOwn };
            case ServerSpot.More: return new(After) { Wide = StepOwn, High = StepOwn };
            case ServerSpot.Item: return SlotFace(p);
            default: return null;
        }

        // one that is off but says why when it is pressed looks off all the same
        Face Pressed(ServerPiece b) => new(Press, Label(Written(ServerInk.Button), b.Text, b.W - 2 * ServerWindowLayout.Inset)) { Html = true, Wide = PressWide, High = PressHigh, State = b.Off ? "disabled" : null };
    }

    protected override void DrawRow(int list, int row, RowView v)
    {
        var b = win.Column.Blocks[row];
        var l = v.Under;
        if (b.Ground)
        {
            Fill(l, 0, 0, b.W, b.Height, rowGround);
            if (b.Mark)
            {
                Fill(l, 0, 0, b.W, b.Height, marked);
                Fill(l, 0, 0, 3, b.Height, gold);
            }
        }
        foreach (var p in b.Pieces)
            switch (p.Kind)
            {
                case ServerPieceKind.Text:
                    if (p.Cut) Say(l, p.Text, p.Ink, p.X, p.Y, p.W, p.H, p.Side, Tint(p.Ink));
                    else Tell(l, p.Text, p.Ink, p.X, p.Y, p.W, p.H, p.Side, Tint(p.Ink));
                    break;
                case ServerPieceKind.Picture:
                    if (view.PictureOf(p.Picture) is not { Length: > 0 } picture) break;
                    if (picture.Contains('#')) DrawSign(l, picture, Box(p.X, p.Y, p.W, p.H));
                    else RowIcon(v, Box(p.X, p.Y, p.W, p.H), picture);
                    break;
                case ServerPieceKind.Slot:
                    RowSlot(v, At(p.X, p.Y), p.W, view, view.SlotOf(p.Item));
                    break;
                case ServerPieceKind.Bar:
                    Fill(l, p.X, p.Y, p.W, p.H, groove);
                    Fill(l, p.X + 1, p.Y + 1, (p.W - 2) * p.Share, p.H - 2, done);
                    Say(l, p.Text, p.Ink, p.X, p.Y, p.W, p.H, ServerSide.Middle, white);
                    break;
                case ServerPieceKind.Time:
                    Say(l, ServerWindowLayout.Clock(win.Column.Left(view, row, p)), p.Ink, p.X, p.Y, p.W, p.H, p.Side, Tint(p.Ink));
                    break;
                case ServerPieceKind.Field:
                    Say(v.Over, p.Text, p.Ink, p.X + Sizes.Pad, p.Y, p.W - Sizes.Pad - Sizes.Entry, p.H, ServerSide.Left, p.Off ? faint : Tint(p.Ink));
                    break;
                case ServerPieceKind.Option:
                    Fill(l, p.X, p.Y, p.W, p.H, groove);
                    Tell(v.Over, p.Text, p.Ink, p.X + Sizes.Inset, p.Y + Sizes.Line, p.W - 2 * Sizes.Inset, p.H - 2 * Sizes.Line, p.Side, p.Chosen ? gold : white);
                    break;
                case ServerPieceKind.Value:
                    Fill(l, p.X, p.Y + 2, p.W, p.H - 4, groove);
                    Say(l, p.Text, p.Ink, p.X, p.Y, p.W, p.H, ServerSide.Middle, white);
                    break;
                case ServerPieceKind.Track:
                    DrawTrack(l, p);
                    break;
            }
    }

    ServerWindowSizes Sizes => win.Column.Sizes;

    static void DrawTrack(DrawLayer l, ServerPiece p)
    {
        const double High = 6, Half = ServerWindow.Knob / 2;
        double y = p.Y + (p.H - High) / 2, at = p.X + Half + p.Share * (p.W - ServerWindow.Knob);
        Fill(l, p.X, y, p.W, High, groove);
        Fill(l, p.X, y, at - p.X, High, done);
        RenderingServer.CanvasItemAddCircle(l.Id, At(at, p.Y + p.H / 2), (float)Half, knob, true);
    }

    /// <summary>A sign of the game, as large as its place lets it be.</summary>
    static (NativePicture Picture, Vector2 At) Sign(NativePictures p, string sign, Rect2 box)
    {
        string symbol = sign.Replace('#', ':');
        if (!p.Has(symbol)) return default;
        int frame = p.FrameOf(symbol, "ready");
        var own = p.Get(symbol, frame).Bounds;
        if (own.Size.X <= 0 || own.Size.Y <= 0) return default;
        float by = Math.Min(box.Size.X / own.Size.X, box.Size.Y / own.Size.Y);
        return (p.Get(symbol, frame, Scaled(by, by)), box.Position + (box.Size - own.Size * by) / 2 - own.Position * by);
    }
    void DrawSign(DrawLayer l, string sign, Rect2 box)
    {
        if (Sign(pics, sign, box) is { Picture: { } picture } at) DrawPicture(l, picture, at.At);
    }
}
