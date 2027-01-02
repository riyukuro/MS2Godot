using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2.Ui.ServerWindows;

/// <summary>
/// A window a server described laid out for fingers: one column, whose rows stand two by two on a wide page, the tabs over it and the
/// foot's buttons under it. What it shows and what a press does is <see cref="ServerWindowView"/>'s, and the places in the column are
/// <see cref="ServerWindowLayout"/>'s, as for the window with a mouse.
/// </summary>
public sealed class PhoneServerWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    /// <summary>The widest a line of text gets, the least width of a row beside another, and a button of the foot, in the page's own pixels.</summary>
    const double Widest = 1700, RowLeast = 1000, FootButton = 560;
    const double NormalText = 42, HeadingText = 48, SmallText = 38, GaugeText = 34;
    const double TitleSign = 56;

    /// <summary>The page's letters. A text is broken into lines once, not again with every change around it.</summary>
    sealed class Letters(PhoneKit kit) : IServerWindowInk
    {
        const int Most = 2000;
        readonly Dictionary<(string Text, ServerInk Ink, int Width), PhoneRun[][]> lines = new();

        /// <summary>What is read goes by the text size option; a button keeps its height, and so its text.</summary>
        public int Size(ServerInk ink) => ink switch { ServerInk.Heading => kit.M.Text(HeadingText), ServerInk.Small => kit.M.Text(SmallText), ServerInk.Button => kit.M.S(NormalText), _ => kit.M.Text(NormalText) };
        public int Pitch(ServerInk ink) => PhoneKit.LinePitch(Size(ink));
        public static uint Color(ServerInk ink) => ink switch { ServerInk.Heading or ServerInk.Title => PhoneKit.Gold, ServerInk.Small => Soft, _ => PhoneKit.White };
        public double Width(string text, ServerInk ink) => Math.Ceiling(kit.Advance(text, Size(ink)));
        public double Height(string text, ServerInk ink, double width) => Lines(text, ink, width).Length * Pitch(ink);

        public PhoneRun[][] Lines(string text, ServerInk ink, double width)
        {
            var key = (text, ink, (int) Math.Ceiling(width));
            if (lines.TryGetValue(key, out var had)) return had;
            if (lines.Count >= Most) lines.Clear();
            var all = new List<PhoneRun[]>();
            foreach (string line in text.Split('\n'))
            {
                if (line.Length == 0) all.Add([]);
                // a box as wide as its line holds it: the breaker adds up the words, which can come to some pixels more
                else if (Width(line, ink) <= key.Item3) all.Add([new PhoneRun(line, Color(ink))]);
                else all.AddRange(kit.Wrap([new PhoneRun(line, Color(ink))], Size(ink), key.Item3));
            }
            return lines[key] = [.. all];
        }
    }

    /// <summary>The pictures the page needs, loaded before it opens.</summary>
    public static readonly string[] Pictures = [.. ServerSigns.Symbols.Select(s => Drawn(s.Symbol))];
    /// <summary>The clock is made of several pieces, which a page has as one picture.</summary>
    static string Drawn(string picture) => picture == ServerSigns.Clock ? picture + ":all" : picture;

    readonly PhoneArea main, bubble;
    readonly Letters letters;
    int wide;       // the column's width: the page's for a window with rows that share it, else a text's
    public ServerWindowView View { get; } = new();
    public ServerWindowColumn Column { get; }
    public override WindowView Shown => View;
    public PhoneArea Main => main;

    public PhoneServerWindow(PhoneKit kit) : base(kit)
    {
        main = AddArea("main", Inside.X, Inside.W, true);
        bubble = AddArea("bubble", Inside.X, Inside.W);
        (bubble.Airy, bubble.Hidden, bubble.Look) = (true, true, PhoneLook.None);
        letters = new(kit);
        Column = new(SizesOf(M), letters);
        View.Moved = Moved;
        View.Ticked = Ticked;
        View.Tell = Tell;
        View.Settled = Settled;
        View.Bubbled = () => { bubble.Hidden = !View.Bubble.Shows; Mark(bubble); };
        Take(View);
        // the sign and the cross are two buttons of one size
        CloseEdges = new PhoneRect(Inside.Right - M.Button, 0, M.Button, M.Button);
        View.Back = () => View.CloseChoice() || StepBack();
    }

    static ServerWindowSizes SizesOf(PhoneMetrics m) => new()
    {
        Gap = m.S(24), RowGap = m.S(12), Space = m.S(16), Apart = m.S(56), Pad = m.S(16), Edge = m.S(16), Inset = m.Gap + m.Rim, OptionLeast = m.Tap, Line = m.S(6), Picture = m.S(110), BigPicture = m.S(200), Slot = Math.Max(m.S(110), m.Tap),
        Bar = Math.Max(m.S(40), PhoneKit.LinePitch(m.Text(GaugeText))), Button = m.Tap, ButtonLeast = Math.Max(m.S(220), m.Tap), ButtonMost = m.S(520), ButtonPad = m.S(36), ButtonStep = 1, Entry = Math.Max(m.Tap, PhoneKit.LinePitch(m.Text(NormalText)) + m.Gap), Arrow = m.Tap, Value = m.Text(200), Track = m.Tap, TableRow = m.Tap, Columns = 3, RowLeast = m.Text(RowLeast), Read = m.Text(Widest),
    };

    public override void Start() { WriteTitle(); MarkAll(); }

    void WriteTitle()
    {
        signed = View.SignWords;
        OwnEdges = View.Signed ? new PhoneRect(CloseEdges.X - M.Gap - M.Button, 0, M.Button, M.Button) : default;
        SetTitle(titled = View.Title, null);
    }

    string titled, signed;
    bool opens;     // a choice was opened: its options come into sight
    void Moved(bool other)
    {
        // the sign's words are others in another language, and none in a window of the client's own
        if (titled != View.Title || signed != View.SignWords) WriteTitle();
        Mark(main);
        if (!other) return;
        ClosePopup();
        main.List.Scroll.Jump(0);
    }

    // ---- the client's own sign

    /// <summary>The name the sign's picture has, which the canvas draws itself.</summary>
    public const string SignPicture = "server sign";

    /// <summary>The sign beside the cross, in the title bar: nothing of the server's comes there.</summary>
    protected override void BuildOwn(PhoneRect box)
    {
        var p = Kit.Button("from", box, null, () => Say(View.SignWords), row: "title bar");
        p.Label = View.SignWords;
        int edge = Math.Max(1, M.S(3)), side = M.S(TitleSign);
        p.Icons.Add(new(PhoneIcon.Fill, box, ServerMark.Color));
        p.Icons.Add(new(PhoneIcon.Fill, new PhoneRect(box.X + edge, box.Y + edge, box.W - 2 * edge, box.H - 2 * edge), ServerMark.Ground));
        p.Icons.Add(new(SignPicture, new PhoneRect(box.X + (box.W - side) / 2, box.Y + (box.H - side) / 2, side, side), ServerMark.Color));
        Bar.Parts.Add(p);
    }

    void BuildBubble()
    {
        string text = View.BubbleText;
        if (text.Length == 0) return;
        int size = M.Text(44), pad = 2 * M.Gap, most = (int) (Inside.W * 0.6), pitch = PhoneKit.LinePitch(size);
        var lines = Kit.Wrap([new PhoneRun(text, ServerMark.Color)], size, most);
        int w = 2 * pad, edge = Math.Max(1, M.S(3));
        foreach (var line in lines) w = Math.Max(w, 2 * pad + (int) Math.Ceiling(Kit.Width(line[0].Text, size)));
        int h = lines.Count * pitch + 2 * M.Gap, right = Math.Min(OwnEdges.Right + M.Button / 2, Inside.Right);
        var box = bubble.Box = new PhoneRect(right - w, TitleBar.Bottom - M.Gap / 2, w, h);
        var p = new PhonePart { Name = "bubble", Kind = PhoneKind.Panel, Look = PhoneLook.None, Box = box, Label = text, LabelSize = size };
        p.Icons.Add(new(PhoneIcon.Fill, box, ServerMark.Color));
        p.Icons.Add(new(PhoneIcon.Fill, new PhoneRect(box.X + edge, box.Y + edge, box.W - 2 * edge, box.H - 2 * edge), ServerMark.Ground));
        for (int i = 0; i < lines.Count; i++)
            p.Texts.Add(new PhoneText(lines[i][0].Text, size, ServerMark.Color, box.X + w / 2, box.Y + M.Gap + pitch / 2 + i * pitch, PhoneAlign.Middle));
        bubble.Parts.Add(p);
    }

    // ---- the buttons, as the player sees them

    readonly List<(string Part, string Row, string Button, string Text, PhonePart On)> buttons = new();
    (double Scroll, bool Covered) told;

    protected override void PressBegins() => View.Begins();

    void Settled()
    {
        Settle();
        if (told != (main.List.Scroll.Offset, !Popup.Hidden)) View.Look();
    }

    void Tell()
    {
        var l = main.List;
        told = (l.Scroll.Offset, !Popup.Hidden);
        if (told.Covered) return;
        foreach (var (part, row, id, text, on) in buttons)
        {
            var box = on.Box;
            if (part == WindowDescription.FootName) View.Button(part, row, id, text, box.X, box.Y, box.W, box.H);
            else View.Button(part, row, id, text, l.View.X + box.X, l.View.Y + box.Y - told.Scroll, box.W, box.H, l.View.Y, l.View.Bottom);
        }
    }

    // ---- the clocks

    readonly List<(int Block, ServerPiece Piece, PhonePart Part)> clocks = new();

    void Ticked()
    {
        if (!main.Stale) Settled();
        if (!Column.Counts || main.Stale) return;
        bool ended = Column.Tick(View);
        foreach (int block in Column.Ran) WriteClocks(block);
        if (ended) Mark(main);
        else if (Column.Ran.Count > 0)
        {
            main.Dirty = true;
            Changed?.Invoke();
        }
    }

    void WriteClocks(int block)
    {
        foreach (var (at, piece, part) in clocks)
        {
            if (at != block) continue;
            part.Texts.Clear();
            WriteClock(at, piece, part);
        }
    }

    void WriteClock(int block, ServerPiece piece, PhonePart part) =>
        Kit.Put(part, ServerWindowLayout.Clock(Column.Left(View, block, piece)), letters.Size(piece.Ink), Letters.Color(piece.Ink), part.Box.X, part.Box.Y + part.Box.H / 2, part.Box.W + M.Gap);

    // ---- the page

    protected override void Build(PhoneArea area)
    {
        if (area == bubble) { BuildBubble(); return; }
        buttons.Clear();
        BuildPage();
        View.Look();
    }

    void BuildPage()
    {
        var l = main.List;
        l.Clear();
        clocks.Clear();
        if (View.Held == null) { l.Content = 0; Barred(main); return; }
        var c = ContentOf(main);
        wide = Column.Layout.Pairs(View.Held, c.W) ? c.W : Math.Min(c.W, M.Text(Widest));
        int g = M.Gap, x = c.X + (c.W - wide) / 2, y = c.Y, own = M.Text(56), bottom = FootTop + M.Foot;
        if (View.Tabs > 0)
        {
            var tabs = new PhoneKit.Cell[View.Tabs];
            for (int i = 0; i < tabs.Length; i++)
            {
                int n = i;
                tabs[i] = new("tab " + Id(i), View.TabTitle(i), () => View.ShowTab(n));
            }
            Kit.TabRow(main.Parts, "tabs", new PhoneRect(x, y, wide, M.Tap), tabs, View.Tab, M.S(NormalText));
            y += M.Tap + g;
        }
        if (View.Foot.Count > 0)
        {
            var foot = FootOf(main);
            int n = View.Foot.Count, across = Math.Min(wide, n * M.S(FootButton) + (n - 1) * g);
            Kit.ButtonRow(main.Parts, "foot", foot with { X = foot.X + (foot.W - across) / 2, W = across }, [.. View.Foot.Select(FootCell)], M.S(46));
            foreach (var b in View.Foot)
                if (main.Find("foot " + b.Id) is { } on) buttons.Add((WindowDescription.FootName, "", b.Id, b.Text.Line(View.Names, WindowLimits.ShortText), on));
            bottom = foot.Y - g;
        }
        if (View.Warning is { Length: > 0 } warning)
        {
            bottom -= own;
            main.Parts.Add(Kit.Text("warning", warning, M.Text(SmallText), ServerMark.Color, x + wide / 2, bottom + own / 2, PhoneAlign.Middle, width: wide));
        }
        if (View.Line is { Length: > 0 } line) bottom = BuildLine(line, x, bottom) - g;
        l.View = new PhoneRect(x, y, wide, bottom - y);
        l.Row = 0;
        Column.Place(View, wide);
        double top = 0;
        PhonePart field = null, last = null;
        for (int i = 0; i < Column.Blocks.Count; i++)
        {
            var b = Column.Blocks[i];
            BuildBlock(b, i, (int) Math.Round(top), ref field, ref last);
            top += b.Step;
        }
        l.Content = (int) Math.Ceiling(Column.Height);
        Barred(main);
        if (!opens) return;
        opens = false;
        if (last != null) l.Show(last);
        if (field != null) l.Show(field);
    }

    PhoneKit.Cell FootCell(ServerButton b) => new("foot " + b.Id, b.Text.Line(View.Names, WindowLimits.ShortText), () => View.PressButton(WindowDescription.FootName, "", b.Id),
        WhyOff(WindowDescription.FootName, "", b), Key: b.On ? "on" : "off");

    /// <summary>Null for a button that takes a press; else the server's reason, "" without one.</summary>
    string WhyOff(string part, string row, ServerButton b) => View.Held.Takes(part, row, b) ? null : View.WhyOff(part, row, b.Id) ?? "";

    /// <summary>The server's answer to a press, between the column and what lies under it; returns its top.</summary>
    int BuildLine(string line, int x, int bottom)
    {
        const ServerInk ink = ServerInk.Normal;
        int pad = M.S(16), inner = wide - 4 * pad, pitch = letters.Pitch(ink);
        var lines = letters.Lines(line, ink, inner);
        // the longest answer leaves the column more than half of the page
        int count = Math.Min(lines.Length, Math.Max(1, (ContentOf(main).H / 3 - 2 * pad) / pitch)), high = count * pitch + 2 * pad, top = bottom - high;
        main.Parts.Add(new PhonePart { Name = "line", Kind = PhoneKind.Panel, Look = PhoneLook.CardHead, Box = new PhoneRect(x, top, wide, high), Tap = count < lines.Length ? () => Say(line) : null });
        for (int i = 0; i < count; i++)
            main.Parts.Add(Kit.Line("line " + Id(i), Tinted(lines[i], View.LineIsGood ? Good : PhoneKit.White), letters.Size(ink), x + 2 * pad, top + pad + i * pitch, pitch));
        return top;
    }

    /// <summary>A text of a block. It has the room it was measured in; a tap on its row says all of one that is cut.</summary>
    void BuildText(List<PhonePart> parts, string name, ServerPiece p, PhoneRect box, bool lit = false)
    {
        int size = letters.Size(p.Ink), pitch = letters.Pitch(p.Ink);
        uint color = p.Kind == ServerPieceKind.Value ? PhoneKit.White : Letters.Color(p.Ink);
        if (p.Cut || p.Kind == ServerPieceKind.Value)
        {
            var one = new PhonePart { Name = "text " + name, Kind = p.Kind == ServerPieceKind.Value ? PhoneKind.Field : PhoneKind.Text, Look = p.Kind == ServerPieceKind.Value ? PhoneLook.Field : PhoneLook.None, Box = box };
            var (align, x) = p.Kind == ServerPieceKind.Value || p.Side == ServerSide.Middle ? (PhoneAlign.Middle, box.X + box.W / 2) : p.Side == ServerSide.Right ? (PhoneAlign.Right, box.Right) : (PhoneAlign.Left, box.X);
            Kit.Put(one, p.Text, size, color, x, box.Y + box.H / 2, box.W, cut: true, align: align);
            parts.Add(one);
            return;
        }
        var lines = letters.Lines(p.Text, p.Ink, box.W);
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].Length == 0) continue;
            var line = lit ? Array.ConvertAll(lines[i], r => r with { Color = PhoneKit.InkOn(PhoneLook.CellOn) }) : lines[i];      // dark on the light cell
            int x = box.X;
            if (p.Side != ServerSide.Left)
            {
                int free = box.W - (int) lines[i].Sum(r => Kit.Advance(r.Text, size));
                x += Math.Max(0, p.Side == ServerSide.Middle ? free / 2 : free);
            }
            parts.Add(Kit.Line("text " + name + " " + Id(i), line, size, x, box.Y + i * pitch, pitch));
        }
    }

    static PhonePart Shape(string name, PhoneRect box, PhoneIcon icon)
    {
        var p = new PhonePart { Name = name, Kind = PhoneKind.Picture, Look = PhoneLook.None, Box = box };
        p.Icons.Add(icon);
        return p;
    }

    static PhoneRun[] Tinted(PhoneRun[] runs, uint color) => [.. runs.Select(r => r with { Color = color })];

    // a half always goes up: Math.Round takes the even number, which makes a button between two halves a pixel smaller than a finger needs
    static int Whole(double at) => (int) Math.Floor(at + .5);

    void BuildBlock(ServerBlock b, int block, int top, ref PhonePart field, ref PhonePart last)
    {
        var parts = main.List.Parts;
        string of = b.Part == null ? Id(block) : b.Row.Length == 0 ? b.Part : b.Part + "/" + b.Row;
        if (b.Ground)
        {
            string cut = string.Join("\n", b.Pieces.Where(p => p.Kind == ServerPieceKind.Text && !Column.Layout.Fits(p)).Select(p => p.Text));
            parts.Add(Card("row " + of, new PhoneRect(Whole(b.X), top, Whole(b.W), (int) Math.Round(b.Height)), cut.Length > 0 ? () => Say(cut) : null, b.Mark ? PhoneLook.CardOn : PhoneLook.Card));
        }
        for (int i = 0; i < b.Pieces.Count; i++)
        {
            var p = b.Pieces[i];
            // the edges are rounded, not the size: a piece that ends at the column's edge stays inside it
            int x = Whole(b.X + p.X), y = Whole(p.Y);
            var box = new PhoneRect(x, top + y, Whole(b.X + p.X + p.W) - x, Whole(p.Y + p.H) - y);
            string name = of + " " + Id(i);
            switch (p.Kind)
            {
                case ServerPieceKind.Text: BuildText(parts, name, p, box); break;
                case ServerPieceKind.Picture:
                    if (View.PictureOf(p.Picture) is { Length: > 0 } picture)
                        parts.Add(Shape("picture " + name, box, new PhoneIcon(Drawn(picture), box) { WhenRead = !picture.Contains('#') }));
                    break;
                case ServerPieceKind.Slot:
                    if (View.SlotOf(p.Item) is { } slot) parts.Add(ItemAt("item " + of + " " + Id(p.Index), box, slot, main));
                    break;
                case ServerPieceKind.Bar: Gauge(parts, name, box, p.Share, p.Text, M.Text(GaugeText)); break;
                case ServerPieceKind.Time:
                    var clock = new PhonePart { Name = "time " + name, Kind = PhoneKind.Text, Look = PhoneLook.None, Box = box };
                    WriteClock(block, p, clock);
                    parts.Add(clock);
                    clocks.Add((block, p, clock));
                    break;
                case ServerPieceKind.Button:
                {
                    string why = p.Off ? View.WhyOff(b.Part, b.Row, p.Button) ?? "" : null;
                    var button = Kit.Button("button " + of + "/" + p.Button, box, p.Text, () => View.Press(b, p), b.Mark ? PhoneLook.Yellow : PhoneLook.Grey, why, letters.Size(p.Ink));
                    button.Key = p.Off ? "off" : "on";
                    parts.Add(button);
                    buttons.Add((b.Part, b.Row, p.Button, p.Text, button));
                    break;
                }
                case ServerPieceKind.Field:
                    var shut = Card("choice " + (p.Part ?? of), box, p.Off ? null : () => { opens = !p.Chosen; View.Press(b, p); }, PhoneLook.Field);
                    int sign = M.S(48);
                    Kit.Put(shut, p.Text, letters.Size(p.Ink), p.Off ? PhoneKit.OffInk : PhoneKit.White, box.X + M.Gap, box.Y + box.H / 2, box.W - 3 * M.Gap - sign, cut: true);
                    if (!p.Off) shut.Icons.Add(new PhoneIcon(p.Chosen ? "up" : "down", new PhoneRect(box.Right - M.Gap - sign, box.Y + (box.H - sign) / 2, sign, sign)));
                    parts.Add(shut);
                    if (p.Chosen) field = shut;
                    break;
                case ServerPieceKind.Option:
                    box = new(box.X + M.Rim, box.Y, box.W - 2 * M.Rim, box.H);      // the list ends at the column's edge: room for the frame of the chosen one
                    last = Card("option " + b.Part + " " + Id(p.Index), box, () => View.Press(b, p), p.Chosen ? PhoneLook.CellOn : PhoneLook.Cell);
                    last.Chosen = p.Chosen;
                    parts.Add(last);
                    int high = (int) letters.Height(p.Text, p.Ink, box.W - 2 * M.Gap);
                    BuildText(parts, name, p, new(box.X + M.Gap, box.Y + (box.H - high) / 2, box.W - 2 * M.Gap, high), p.Chosen);
                    break;
                case ServerPieceKind.Less or ServerPieceKind.More:
                {
                    bool less = p.Kind == ServerPieceKind.Less;
                    var step = Kit.Button((less ? "less " : "more ") + of, box, less ? "\u2212" : "+", () => View.Press(b, p), why: p.Off ? "" : null, size: M.S(64));
                    step.Again = true;
                    step.Repeat = step.Tap;
                    parts.Add(step);
                    break;
                }
                case ServerPieceKind.Value: BuildText(parts, name, p, box); break;
                case ServerPieceKind.Track: Kit.Slider(parts, of, box, p.Share, share => View.Slide(b.Part, share)); break;
            }
        }
    }
}
