using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>
/// The pad's menu bar without its movie (ours): <see cref="GamePadMenuController"/> says the groups, their entries and where the cursor
/// stands, a canvas draws them. Its motions are the movie's own frames, measured on the running one; at rest nothing runs here. The
/// movie's list grows out of the screen when it is long: here it goes on in columns, and an entry's row is always seen.
/// The mouse goes through it, as through the movie. A phone has fingers as well: there a group or an entry can be tapped.
/// </summary>
public sealed class NativeGamePadMenu : NativeHudPart
{
    /// <summary>An entry of a list.</summary>
    public sealed class Row
    {
        public string Name { get; init; }
        public string Caption { get; init; }
        /// <summary>The key that does the same, "" for none.</summary>
        public string Key { get; init; } = "";
        public bool Enabled { get; internal set; } = true;
        public bool Chosen { get; internal set; }
        /// <summary>The frames since it looks as it does.</summary>
        public int Age { get; internal set; }
        /// <summary>The look: "up", "disabled", and both with "selected_".</summary>
        public string Look => (Enabled, Chosen) switch { (true, false) => "up", (true, true) => "selected_up", (false, false) => "disabled", _ => "selected_disabled" };
    }

    /// <summary>A group of the bar.</summary>
    public sealed class Group
    {
        public string Name { get; init; }
        public int Column { get; init; }
        /// <summary>What stands under it; empty for nothing.</summary>
        public string Caption { get; init; }
        public Row[] Rows { get; init; }
        public bool Enabled { get; internal set; } = true;
        /// <summary>The frames since it came, and since the cursor came to it or left it.</summary>
        public int Came { get; internal set; }
        public int Age { get; internal set; }
    }

    // the bar in its own units, measured on the running movie
    public const double Wide = 85, High = 100, Apart = 144, Lift = 9.1;
    const double ListLift = 117.1, ListTop = 70, FirstRow = 1;
    public const double ListEdge = 12, ListWide = 198, RowWide = 174, RowHigh = 50, ListMore = 248;
    /// <summary>A list keeps this much of the screen's edge free.</summary>
    const double Edge = 8;

    /// <summary>The frames in which a group comes, in which its picture settles with the cursor on it and without, a row's, and the list's.</summary>
    public const int Comes = 14, Settles = 55, Leaves = 18, RowSettles = 9;
    static readonly double[] Opening = [.355, .6275, .8174, .958, 1.0453, 1.0877, 1.1, 1.0882, 1.0641, 1.0342, 1.0106];
    const double ListRise = 50;

    readonly Func<uint> now;
    readonly List<Group> groups = [];
    NoticeClock clock;
    int page = -1, item, opened;
    bool runs;
    double width, height, unit = 1;

    public IReadOnlyList<Group> Groups => groups;
    /// <summary>The groups the bar has room for from the start: it does not move while they come one by one.</summary>
    public int Count { get; private set; }
    /// <summary>The group whose list is open; null before the last group has come.</summary>
    public Group Open => page >= 0 && page < groups.Count ? groups[page] : null;
    /// <summary>The entries name their keys.</summary>
    public bool NamesKeys { get => namesKeys; internal set { if (value == namesKeys) return; namesKeys = value; MarkAll(); } }
    bool namesKeys;
    public string WordsOf(Row r) => namesKeys ? GamePadMenuController.WithKey(r.Caption, r.Key) : r.Caption;
    /// <summary>The stage.</summary>
    public (double W, double H) Stage => (width, height);

    protected override int TooltipId => -39;

    /// <summary>An entry was tapped; a group was.</summary>
    internal Action<string> Chosen = static _ => { };
    internal Action<int, int> MoveTo = static (_, _) => { };

    public NativeGamePadMenu(UiHost host, AsDisplayObject clip, Func<uint> now) : base(host, clip)
    {
        (this.now, clock) = (now, new(now()));
        (width, height) = (host.Player.StageW, host.Player.StageH);
        Listen("mouseDown", () => began = UnderMouse());
    }

    public static NativePartHost NewHost(GamePadMenuController c) => new(c, NativeSystemText.StageW, NativeSystemText.StageH);

    // ---- what the controller says

    internal void Begin(int count) { groups.Clear(); (Count, page) = (count, -1); MarkAll(); HitsChanged(); }

    internal void Add(Group g)
    {
        groups.Add(g);
        Run();
    }

    /// <summary>The cursor: a group's list is open, one of its rows is chosen (none with <paramref name="at"/> -1).</summary>
    internal void Move(int to, int at)
    {
        if (page != to)
        {
            if (Open is { } left) { left.Age = 0; foreach (var r in left.Rows) (r.Chosen, r.Age) = (false, RowSettles); }
            // the movie takes a frame more for the first one
            opened = page < 0 ? -1 : 0;
            page = to;
            if (Open is { } come) come.Age = 0;
        }
        item = at;
        if (Open is { } open)
            for (int i = 0; i < open.Rows.Length; i++)
                if (open.Rows[i] is var r && r.Chosen != (i == item)) (r.Chosen, r.Age) = (i == item, 0);
        Run();
        HitsChanged();
    }

    /// <summary>An entry or a whole group is on or off; false when it has none of that name.</summary>
    internal bool SetEnabled(string group, string name, bool on)
    {
        foreach (var g in groups)
        {
            if (g.Name != group) continue;
            if (name == group) g.Enabled = on;
            foreach (var r in g.Rows) if (Same(r.Name, name) && r.Enabled != on) (r.Enabled, r.Age) = (on, 0);
            Run();
            return true;
        }
        return false;
    }

    const string Marked = "_event";
    static bool Same(string shown, string name) => shown.StartsWith(name, StringComparison.Ordinal)
        && (shown.Length == name.Length || shown.Length == name.Length + Marked.Length && shown.EndsWith(Marked, StringComparison.Ordinal));

    /// <summary>The entry under the cursor, null for none or one that is off.</summary>
    internal string Current => Open is { Enabled: true } g && item >= 0 && item < g.Rows.Length && g.Rows[item] is { Enabled: true } r ? r.Name : null;

    bool anew;
    public override void MarkAll() { anew = true; Mark(); }
    /// <summary>Everything is to be drawn anew (once).</summary>
    public bool TakeAnew() { bool was = anew; anew = false; return was; }

    // ---- time

    void Run()
    {
        if (!runs) { runs = true; clock.Rest(now()); }
        Mark();
    }

    /// <summary>A frame of the display.</summary>
    public void Step()
    {
        var (w, h) = (Host.Player.StageW, Host.Player.StageH);
        if (w != width || h != height) { (width, height) = (w, h); MarkAll(); HitsChanged(); }
        if (!runs) return;
        for (int n = clock.Frames(now(), PicturesComing); n > 0 && runs; n--) Turn();
    }

    void Turn()
    {
        runs = false;
        foreach (var g in groups)
        {
            if (g.Came < Comes) { g.Came++; runs = true; }
            if (g.Age < (g == Open ? Settles : Leaves)) { g.Age++; runs = true; }
        }
        if (Open is { } open)
        {
            if (opened <= Opening.Length) { opened++; runs = true; }
            foreach (var r in open.Rows) if (r.Age < RowSettles) { r.Age++; runs = true; }
        }
        Mark();
    }

    // ---- places

    /// <summary>How much larger than on a PC everything is; a phone's rows have the height of a finger.</summary>
    public double Unit
    {
        get => unit;
        set { if (value == unit) return; unit = value; MarkAll(); HitsChanged(); }
    }

    double side;
    /// <summary>What a list leaves free at the left and the right edge of the stage: a phone's camera and round corners.</summary>
    public double Side
    {
        get => side;
        set { if (value == side) return; side = value; MarkAll(); HitsChanged(); }
    }

    bool fingers;
    /// <summary>The groups and the entries can be tapped.</summary>
    public bool Fingers
    {
        get => fingers;
        set { if (value == fingers) return; fingers = value; HitsChanged(); }
    }

    /// <summary>Where the bar begins on the stage: in the middle, on the line of its lower third.</summary>
    public (double X, double Y) Bar => ((width - ((Count - 1) * Apart + Wide) * unit) / 2, (height + 1) * 2 / 3);

    /// <summary>A group's place in the bar.</summary>
    public static double Left(Group g) => g.Column * Apart;

    /// <summary>How many rows stand under one another, and how many columns there are.</summary>
    public (int Rows, int Columns) ListShape(Group g)
    {
        int most = Math.Max(3, (int)((Bar.Y - Edge) / unit - (Lift + ListLift - ListTop - FirstRow)) / (int)RowHigh), count = g.Rows.Length;
        int columns = Math.Max(1, (count + most - 1) / most);
        return ((count + columns - 1) / columns, columns);
    }

    /// <summary>The list in the bar's units, with how much of it shows.</summary>
    public (RectD Box, double Alpha) ListBox(Group g)
    {
        var (rows, columns) = ListShape(g);
        double w = ListWide + (columns - 1) * RowWide, x = Left(g) + Wide / 2 - .5 - w / 2, left = (side - Bar.X) / unit;
        x = Math.Max(left, Math.Min(x, left + (width - 2 * side) / unit - w));
        double way = opened > Opening.Length ? 1 : opened <= 0 ? 0 : Opening[opened - 1];
        return (new(x, ListRise * (1 - way) - Lift - ListLift - RowHigh * rows, w, ListMore + RowHigh * rows), Math.Min(1, way));
    }

    /// <summary>A row's place in its list. The last one stands lowest at the right, a column that is not full stands first.</summary>
    public RectD RowBox(Group g, int row)
    {
        var (rows, columns) = ListShape(g);
        int at = row + rows * columns - g.Rows.Length;
        // only the first column may lack rows
        return new(ListEdge + at / rows * RowWide, ListTop + FirstRow + at % rows * RowHigh, RowWide, RowHigh);
    }

    // ---- taps

    object began;
    readonly Dictionary<int, object> spots = [];
    /// <summary>A place that can be tapped: a group with row -1, or a row of the open one.</summary>
    public readonly record struct Spot(int Group, int Row);
    object Boxed(Spot s)
    {
        int key = s.Group * 1000 + s.Row + 1;
        return spots.TryGetValue(key, out var o) ? o : spots[key] = s;
    }

    /// <summary>The place of a group or a row on the stage.</summary>
    public RectD Box(Spot s)
    {
        var g = groups[s.Group];
        var (x, y) = Bar;
        RectD b;
        if (s.Row < 0) b = new(Left(g), -Lift, Wide, High);
        else
        {
            var list = ListBox(g).Box;
            var row = RowBox(g, s.Row);
            b = new(list.X + row.X, Rest(list) + row.Y, row.W, row.H);
        }
        return new(x + b.X * unit, y + b.Y * unit, b.W * unit, b.H * unit);
    }

    /// <summary>The list's place once it has come: the fingers go by it.</summary>
    static double Rest(RectD list) => ListMore - ListLift - Lift - list.H;

    IEnumerable<Spot> Spots()
    {
        if (!fingers || Host.Controller.IsClosed) yield break;
        if (Open is { } open) for (int i = 0; i < open.Rows.Length; i++) yield return new(page, i);
        for (int i = 0; i < groups.Count; i++) yield return new(i, -1);
    }

    protected override void AddHits(AsGraphics g)
    {
        foreach (var s in Spots()) { var b = Box(s); g.drawRect(b.X, b.Y, b.W, b.H); }
    }

    public override object At(double x, double y)
    {
        foreach (var s in Spots())
            if (Box(s) is var b && x >= b.X && x < b.X + b.W && y >= b.Y && y < b.Y + b.H) return Boxed(s);
        return null;
    }

    protected override void Clicked(object hit) { if (hit.Equals(began)) Press(hit); }

    public override void Press(object hit)
    {
        // the cursor is not there yet while the groups still come
        if (hit is not Spot s || Open == null) return;
        if (s.Row < 0) { if (s.Group != page) MoveTo(s.Group, groups[s.Group].Rows.Length - 1); return; }
        MoveTo(s.Group, s.Row);
        if (Current is { } name) Chosen(name);
    }

    public override AsTooltip TooltipOf(object hit) => null;
    public override RectD PlaceOf(object hit) => hit is Spot s ? Box(s) : default;
}
