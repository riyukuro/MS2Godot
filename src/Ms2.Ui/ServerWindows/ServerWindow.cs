using Ms2.Ui.Hud;
using Ms2.Ui.Touch;

namespace Ms2.Ui.ServerWindows;

public enum ServerSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Tab, Button, Field, Option, Less, More, Slide, Item, Cut, Foot, Line, From }

/// <summary>
/// A window a server described, for a mouse: the title, the tabs under it, one column that scrolls and the foot's buttons. It is as high as
/// it needs to be up to <see cref="MostH"/>, and only grows while it is open, so its buttons do not run away from the mouse.
/// </summary>
public sealed class ServerWindow : PlacedWindow
{
    public const double W = 520, LeastH = 190, MostH = 560, Edge = 21, FieldX = 7, FieldY = 39.1, FieldWidth = W - 2 * FieldX;
    public const double CloseX = W - 35, CloseY = 6, TabY = 48, TabWidth = 149, TabHeight = 32, FootSpace = 12;
    /// <summary>The client's own sign stands beside the cross, and the title ends before it.</summary>
    public const double FromX = CloseX - ServerMark.Apart - ServerMark.Wide, TitleEnd = FromX - 8;
    public const double BarWidth = 24, BarArrow = 25, LinePad = 8;
    /// <summary>The column's width: between the window's edges, and beside the bar when it scrolls.</summary>
    public const double WholeWidth = W - 2 * Edge, BarredWidth = WholeWidth - BarWidth - 4;
    /// <summary>The knob of a number's track.</summary>
    public const double Knob = 14;
    // the places of a block's pieces: more than one block can have
    const int Pieces = 256;

    static readonly PressSounds sounds = PressSounds.Of((ServerSpot.None, "nothing"), (ServerSpot.Body, "the panel"), (ServerSpot.Bar, "the title bar"),
        (ServerSpot.Item, "an item to look at"), (ServerSpot.Cut, "a text to read"), (ServerSpot.Line, "the server's answer"));

    /// <summary>The letters the window is drawn with, which the canvas knows.</summary>
    sealed class Letters : IServerWindowInk
    {
        public IServerWindowInk Of;
        public double Width(string text, ServerInk ink) => Of?.Width(text, ink) ?? text.Length * 8;
        public double Height(string text, ServerInk ink, double width) => Of?.Height(text, ink, width) ?? 18 * Math.Ceiling(Math.Max(1, text.Length * 8 / width));
    }
    readonly Letters letters = new();

    public ServerWindowView View { get; }
    public ServerWindowColumn Column { get; }
    /// <summary>The width the column has now.</summary>
    public double ColumnWidth => barred ? BarredWidth : WholeWidth;
    // once it needed the bar it keeps the room for it, or a list that opens and closes would move the buttons each time
    bool barred;
    public RowList List => Lists[0];
    public IReadOnlyList<ServerPiece> Foot { get; private set; } = [];
    /// <summary>The client's own line over the foot: its top and height, 0 without one.</summary>
    public (double Y, double H) Warning { get; private set; }
    public double FootY { get; private set; }
    double height = LeastH;
    /// <summary>The height goes by this much, so that few pictures serve all windows.</summary>
    const double Step = 10;

    public ServerWindow(ServerWindowView view) : base(1)
    {
        View = view;
        Column = new(new(), letters);
        view.CentredSize = (W, height);
        view.Moved = Moved;
        view.Ticked = Ticked;
        view.Back = Back;
        view.Tell = Tell;
        view.Settled = Settled;
        view.Bubbled = () => Mark(PlacedMarks.Content);
        List.Bar.MinThumb = 20;
        List.Place(Edge, TabY, WholeWidth, LeastH - TabY);
    }

    public override double Width => W;
    public override double Height => height;
    public override double BarHeight => FieldY;
    public override PressSounds Sounds => sounds;

    /// <summary>The canvas gives its letters, also when they have another size than before.</summary>
    public void Measure(IServerWindowInk ink)
    {
        letters.Of = ink;
        Column.Layout.Forget();
        View.Again();
    }

    object page = new();

    void Moved(bool other)
    {
        if (other) (page, barred) = (new(), false);
        var layout = Column.Layout;
        Foot = View.Held == null ? [] : layout.Buttons(View.Held, View.Names, WindowDescription.FootName, View.Foot, W - 2 * Edge);

        double top = View.Tabs > 0 ? TabY + TabHeight + 8 : TabY + 4, low = FootSpace;
        if (Foot.Count > 0) low += Column.Sizes.Button + 8;
        double warning = View.Warning.Length == 0 ? 0 : layout.TextHeight(View.Warning, ServerInk.Small, W - 2 * Edge);
        if (warning > 0) low += warning + 6;
        bool moved = Column.Place(View, ColumnWidth);
        if (!barred && top + Column.Height + 4 + low > MostH)
        {
            barred = true;
            Column.Place(View, ColumnWidth);
            moved = true;
        }
        double least = opened == View.Held ? height : LeastH;
        height = Math.Clamp(Math.Ceiling((top + Column.Height + 4 + low) / Step) * Step, least, MostH);
        FootY = height - FootSpace - Column.Sizes.Button;
        Warning = (height - low + 2, warning);
        View.CentredSize = (W, height);
        double high = height - low - top;
        if (moved || other || List.Height != high || List.Y != top)
        {
            var blocks = Column.Blocks;
            List.Place(Edge, top, ColumnWidth, high);
            List.Bar.Place(W - Edge - BarWidth, top, BarWidth, BarArrow, high - 2 * BarArrow);
            List.SetRows(blocks.Count, 24, i => blocks[i].Height + (i < blocks.Count - 1 ? blocks[i].Gap : 0));
        }
        else foreach (int i in Column.Changed) List.Mark(i);
        if (other) List.Bar.MoveTo(0);
        opened = View.Held;
        Relay(PlacedMarks.All);
    }
    HeldWindow opened;

    // a list that scrolled, or a change, is laid out in the frame it came in: from then on its buttons stand where they are
    void Settled() => _ = Places;

    protected override void PressBegins(PlaceHit on) => View.Begins();

    void Tell()
    {
        double low = List.Y + List.Height;
        if (LineBox is { H: > 0 } line) low = Math.Min(low, line.Y);
        for (int i = List.First; i < List.End && i < Column.Blocks.Count; i++)
        {
            var b = Column.Blocks[i];
            foreach (var p in b.Pieces)
                if (p.Kind == ServerPieceKind.Button) View.Button(b.Part, b.Row, p.Button, p.Text, List.X + p.X, List.YOf(i) + p.Y, p.W, p.H, List.Y, low);
        }
        foreach (var p in Foot) View.Button(WindowDescription.FootName, "", p.Button, p.Text, Edge + p.X, FootY, p.W, p.H);
    }

    void Ticked()
    {
        Settled();
        if (!Column.Counts) return;
        bool ended = Column.Tick(View);
        foreach (int i in Column.Ran) List.Mark(i);
        if (ended) Moved(false);
        else if (Column.Ran.Count > 0) Mark(PlacedMarks.Content);
    }

    /// <summary>The box of the server's answer, which lies over the end of the column for a while.</summary>
    public (double X, double Y, double W, double H) LineBox
    {
        get
        {
            if (View.Line is not { Length: > 0 } s) return default;
            double h = Math.Min(List.Height, Column.Layout.TextHeight(s, ServerInk.Normal, W - 2 * Edge - 2 * LinePad) + 2 * LinePad);
            return (Edge, List.Y + List.Height - h, W - 2 * Edge, h);
        }
    }

    public double TabWide => Math.Min(TabWidth, (W - 2 * Edge) / Math.Max(1, View.Tabs));

    /// <summary>The block and the piece a place of the column stands for.</summary>
    public (ServerBlock Block, ServerPiece Piece, int Row)? PieceOf(PlaceHit hit)
    {
        int row = hit.Index / Pieces, piece = hit.Index % Pieces;
        return (ServerSpot) hit.Part is >= ServerSpot.Button and <= ServerSpot.Cut && row < Column.Blocks.Count && piece < Column.Blocks[row].Pieces.Count
            ? (Column.Blocks[row], Column.Blocks[row].Pieces[piece], row) : null;
    }
    public static PlaceHit HitOf(ServerSpot spot, int row, int piece) => new((int) spot, row * Pieces + piece);

    // a press is for the button it began on, also when a change of the server put another one at its place
    static long ThingOf(string part, string row, string what) => (uint) HashCode.Combine(part, row, what) | 1L << 40;

    static ServerSpot SpotOf(ServerPieceKind kind) => kind switch
    {
        ServerPieceKind.Button => ServerSpot.Button, ServerPieceKind.Field => ServerSpot.Field, ServerPieceKind.Option => ServerSpot.Option, ServerPieceKind.Less => ServerSpot.Less,
        ServerPieceKind.More => ServerSpot.More, ServerPieceKind.Track => ServerSpot.Slide, ServerPieceKind.Slot => ServerSpot.Item, _ => ServerSpot.None,
    };

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        if (View.Held == null) { Close(); return; }
        for (int i = 0; i < View.Tabs; i++) into.Add((int) ServerSpot.Tab, i, Edge + i * TabWide, TabY, TabWide, TabHeight, ThingOf("", "", View.Held.Now.Tabs[i].Id));
        into.Begin(0);
        var blocks = Column.Blocks;
        for (int i = List.First; i < List.End; i++)
        {
            into.In(i);
            var b = blocks[i];
            for (int j = 0; j < b.Pieces.Count; j++)
            {
                var p = b.Pieces[j];
                var spot = SpotOf(p.Kind);
                if (spot == ServerSpot.None && p.Cut && p.Kind == ServerPieceKind.Text && !Column.Layout.Fits(p)) spot = ServerSpot.Cut;
                if (spot == ServerSpot.None) continue;
                bool off = p.Off && (spot != ServerSpot.Button || View.WhyOff(b.Part, b.Row, p.Button) == null);
                into.Add((int) spot, i * Pieces + j, List.X + p.X, List.YOf(i) + p.Y, p.W, p.H, ThingOf(p.Part ?? b.Part, b.Row, p.Button ?? p.Index.ToString()), off,
                    FingerHit.Target, spot is not (ServerSpot.Slide or ServerSpot.Cut));
            }
        }
        into.Begin();
        for (int i = 0; i < Foot.Count; i++)
        {
            var p = Foot[i];
            into.Add((int) ServerSpot.Foot, i, Edge + p.X, FootY, p.W, p.H, ThingOf(WindowDescription.FootName, "", p.Button), p.Off && View.WhyOff(WindowDescription.FootName, "", p.Button) == null);
        }
        Close();
        // what lies under the answer takes no press
        if (LineBox is { H: > 0 } l) into.Add((int) ServerSpot.Line, 0, l.X, l.Y, l.W, l.H, off: true, pad: false);
        View.Look();

        // both are there from the first frame, and nothing of the server's comes up here
        void Close()
        {
            if (View.Signed) into.Add((int) ServerSpot.From, 0, FromX, CloseY, ServerMark.Wide, ServerMark.High);
            into.Add((int) ServerSpot.Close, 0, CloseX, CloseY, 26, 27);
        }
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((ServerSpot) hit.Part)
        {
            case ServerSpot.Tab: View.ShowTab(hit.Index); break;
            case ServerSpot.Foot: View.PressButton(WindowDescription.FootName, "", Foot[hit.Index].Button); break;
            case ServerSpot.From: SignAsked(); break;
            case ServerSpot.Slide or ServerSpot.Item or ServerSpot.Cut: break;
            default:
                if (PieceOf(hit) is not var (block, piece, row)) break;
                View.Press(block, piece, shift ? 10 : 1);
                // the options that opened come into view with their line
                string choice = piece.Part ?? block.Part;
                if (piece.Kind == ServerPieceKind.Field && View.IsOpen(choice))
                {
                    int last = row;
                    while (last + 1 < Column.Blocks.Count && Column.Blocks[last + 1].Part == choice) last++;
                    List.Show(last, Column.Blocks[last].Height);
                    List.Show(row, block.Height);
                    Relay(PlacedMarks.All);
                }
                break;
        }
    }

    // ---- the client's own sign

    /// <summary>The sign was pressed: its words come at once.</summary>
    public Action SignAsked = static () => { };
    protected override bool KeepsItsTooltip(int part) => (ServerSpot) part == ServerSpot.From;
    // the sign lies on the title bar: who pulls at it moves the window
    protected override bool PulledAway(PlaceHit part)
    {
        if ((ServerSpot) part.Part != ServerSpot.From) return false;
        TakeBar();
        return true;
    }

    // ---- the track of a number

    double slideX;
    protected override void Taken(PlaceHit part, double x, double y) { slideX = x; Slide(part); }
    protected override void Dragged(PlaceHit part, double byX, double byY) { slideX += byX; Slide(part); }
    void Slide(PlaceHit part)
    {
        if ((ServerSpot) part.Part == ServerSpot.Slide && PieceOf(part) is var (block, piece, _))
            View.Slide(block.Part, (slideX - List.X - piece.X - Knob / 2) / (piece.W - Knob));
    }

    public override bool Chosen(PlaceHit hit) => (ServerSpot) hit.Part switch
    {
        ServerSpot.Tab => hit.Index == View.Tab,
        ServerSpot.Field or ServerSpot.Option => PieceOf(hit)?.Piece.Chosen == true,
        _ => false,
    };

    public override bool Back() => View.CloseChoice();

    // ---- the pad

    public override (int Part, int Index) PadFirst
    {
        get
        {
            var all = Places;
            for (int i = 0; i < all.Count; i++)
                if (!all[i].Off && (ServerSpot) all[i].Part is ServerSpot.Button or ServerSpot.Field or ServerSpot.More or ServerSpot.Foot) return (all[i].Part, all[i].Index);
            return default;
        }
    }
    public override object PadPage => page;
    public override string PadWord(PlaceHit hit) => (ServerSpot) hit.Part == ServerSpot.Item ? null : base.PadWord(hit);
    public override bool HasTabs => View.Tabs > 1;
    public override bool StepTab(int by)
    {
        if (View.Tabs < 2) return false;
        View.ShowTab((View.Tab + by + View.Tabs) % View.Tabs);
        return true;
    }
}
