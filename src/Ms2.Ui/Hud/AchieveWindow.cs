namespace Ms2.Ui.Hud;

public enum AchieveSpot
{
    None, Body, Bar, Close, Up, Down, Thumb, Track,
    Category, Clear, Kinds, Search, Magnifier, Cross, Filter, FilterRow,
    Claim, Expand, Mark, Reward, Color, Need, Grade, Link,
    TickAll, Tick, Ok, Cancel, Many,
}

/// <summary>
/// The trophy window for a mouse, in the places of the original's: the categories left, the last trophies or the list right, and the box
/// that chooses kinds of rewards over them. What it shows and reports is <see cref="AchieveView"/>'s.
/// </summary>
public sealed class AchieveWindow : PlacedWindow
{
    public const double W = 830, H = 769;
    public const double TabsX = 14, TabsY = 74, TabWidth = 157, TabHeight = 31, TabsHigh = 680;
    /// <summary>The page right of the categories.</summary>
    public const double PageX = 178, PageY = 70;
    public const double ListX = 189, ListY = 119, RowWidth = 584, ListHeight = 586, RowHeight = 149, RowStep = 146;
    public const double BarX = 777, BarY = 121, BarWide = 22, Arrow = 22, BarTrack = 537;
    public const double KindsX = 186, KindsY = 75, KindsWidth = 177, KindsHeight = 42;
    public const double SearchX = 597, SearchY = 80, SearchWidth = 204, SearchHeight = 30, TextX = 5, TextY = 4;
    public const double GoX = 774, GoY = 83, GoWidth = 24, GoHeight = 25, CrossWidth = 22;
    public const double FilterX = 433, FilterY = 80, FilterWidth = 160, FilterHeight = 30, ChoiceHeight = 26;
    /// <summary>The box of the reward kinds.</summary>
    public const double BoxX = 251, BoxY = 134.5, BoxWidth = 328, TickX = 19, TickY = 52, TickStep = 29, TickWidth = 290, TickHeight = 27;
    /// <summary>The height of the box and of the ground behind its ticks, and where its buttons stand.</summary>
    public static double BoxHeight(int kinds) => 378 + TickStep * (kinds - 8);
    public static double KindsGround(int kinds) => 284 + TickStep * (kinds - 8);
    public static double BoxFoot(int kinds) => 326 + TickStep * (kinds - 8);
    /// <summary>An opened row: the ground of its details, their lines and the grades.</summary>
    public const double DetailX = 7, DetailY = 143, DetailWidth = 570, LineStep = 26, SlotSize = 61, SlotStep = 62, SlotInset = 7;
    /// <summary>The button under the list that takes many rewards at once.</summary>
    public const double ManyX = 667, ManyY = 713, ManyWidth = 106, ManyHeight = 42;
    public const int ClearColumns = 4, ClearPlaces = 12;

    /// <summary>The number of a part in a row: the row's place in the list and which one of the row.</summary>
    public const int InRow = 64;

    static readonly PressSounds sounds = PressSounds.Of(
        (AchieveSpot.None, "nothing"), (AchieveSpot.Body, "the panel"), (AchieveSpot.Bar, "the title bar"), (AchieveSpot.Track, "the bar's groove"),
        (AchieveSpot.Search, "a text field"), (AchieveSpot.Reward, "a text with a tooltip"), (AchieveSpot.Color, "a picture with a tooltip"));

    public AchieveView View { get; }
    /// <summary>The description of a trophy takes two lines, which the letters decide.</summary>
    public Func<int, bool> TwoLines = static _ => false;
    /// <summary>How far the text of a reward goes, which its item's tooltip stands by.</summary>
    public Func<int, double> RewardWidth = static _ => 200;
    /// <summary>Where the links of a row's description stand in the row.</summary>
    public Func<int, IReadOnlyList<LinkBox>> LinksOf = static _ => [];

    public AchieveWindow(AchieveView view) : base(2)
    {
        View = view;
        view.CentredSize = (830.1, 791.45);
        view.Moved = Moved;
        view.Back = Back;
        List.Place(ListX, ListY, RowWidth, ListHeight);
        List.Bar.Place(BarX, BarY, BarWide, Arrow, BarTrack);
        List.Bar.MinThumb = List.Bar.MaxThumb = BarTrack / 2;
        Tabs.Place(TabsX, TabsY, TabWidth, TabsHigh);
        List.Hide();
    }

    public RowList List => Lists[0];
    public RowList Tabs => Lists[1];
    public override double Width => W;
    public override double Height => H;
    public override PressSounds Sounds => sounds;
    public static PressSounds PartSounds => sounds;

    // ---- what changed

    int filled;
    bool filterOpen;
    public bool FilterOpen => filterOpen;

    void Moved(AchieveChange what)
    {
        if ((what & AchieveChange.Tree) != 0) Tabs.SetRows(View.Nodes.Count, TabHeight);
        if ((what & AchieveChange.Page) != 0)
        {
            filterOpen = false;
            if (filled != View.Filled || View.OnSummary) page = new();
            if (View.OnSummary || View.Count == 0) List.Hide();
            else
            {
                List.SetRows(View.Count, RowStep, StepOf, RowHeight - RowStep);
                if (filled != View.Filled) List.Bar.MoveTo(0);
            }
            filled = View.Filled;
        }
        if ((what & AchieveChange.Rows) != 0) List.MarkAll();
        if ((what & AchieveChange.Kinds) != 0) filterOpen = false;
        Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }

    /// <summary>How high the details of an open row are.</summary>
    public static double DetailHeight(AchieveRow r) => 75 + (r.Lines > 0 ? 12 + LineStep * r.Lines : 0);
    public static double OpenStep(AchieveRow r) => RowStep + 5 + DetailHeight(r);
    double StepOf(int row) => View.IsOpen(row) ? OpenStep(View.RowOf(row)) : RowStep;
    /// <summary>Where the grades of an open row begin, from the top of its details.</summary>
    public static double SlotsY(AchieveRow r) => r.Lines == 0 ? 8 : (r.Needs.Count > 0 ? 22 : 19) + LineStep * r.Lines;
    /// <summary>The place of the reward's line in a row.</summary>
    public static double RewardY(bool done, bool twoLines) => !done && twoLines ? 83.5 : 106;
    /// <summary>The line of a reward: the colours it gives, then its text, which stands so much lower.</summary>
    public const double RewardX = 113, RewardDown = 2, ColorStep = 25, ColorWidth = 22.8, ColorHeight = 21.6;
    public static double RewardTextX(AchieveRow r) => RewardX + ColorStep * r.Colors.Count;

    /// <summary>The place of one of the last trophies on the page, and of its picture's box.</summary>
    static readonly double[] clearX = [57, 198, 339, 480], clearY = [201, 361, 521];
    public static (double X, double Y) ClearAt(int i) => (PageX + clearX[i % ClearColumns], PageY + clearY[i / ClearColumns]);
    public const double ClearWidth = 96, ClearHeight = 118;

    // ---- the places

    void Put(PlaceList into, AchieveSpot part, int index, double x, double y, double w, double h, long thing = 0, bool off = false, bool pad = true, bool finger = true) =>
        into.Add((int)part, index, x, y, w, h, thing, off, finger ? Touch.FingerHit.Target : Touch.FingerHit.None, pad);

    protected override void Lay(PlaceList into)
    {
        into.Begin(1);
        for (int i = Tabs.First; i < Tabs.End; i++) { into.In(i); Put(into, AchieveSpot.Category, i, TabsX, Tabs.YOf(i), TabWidth, TabHeight, View.Nodes[i].Id); }
        if (View.OnSummary) LayClears(into); else LayList(into);
        into.Begin();
        Put(into, AchieveSpot.Close, 0, 790, 16, 26, 27);
        if (View.KindsOpen) LayKinds(into);
        else if (filterOpen)
        {
            into.Above(false);
            for (int i = 0; i < AchieveView.Filters; i++) Put(into, AchieveSpot.FilterRow, i, FilterX + 1, FilterY + FilterHeight + 2 + i * ChoiceHeight, FilterWidth - 2, ChoiceHeight);
        }
    }

    void LayClears(PlaceList into)
    {
        into.Begin();
        for (int i = 0; i < Math.Min(ClearPlaces, View.Clears.Count); i++)
        {
            var (x, y) = ClearAt(i);
            Put(into, AchieveSpot.Clear, i, x - 8, y, ClearWidth, ClearHeight, ((long)View.Clears[i].Id << 8) + View.Clears[i].Grade);
        }
    }

    void LayList(PlaceList into)
    {
        into.Begin();
        Put(into, AchieveSpot.Kinds, 0, KindsX, KindsY, KindsWidth, KindsHeight);
        if (View.HasFilter) Put(into, AchieveSpot.Filter, 0, FilterX, FilterY, FilterWidth, FilterHeight);
        Put(into, AchieveSpot.Search, 0, SearchX, SearchY, SearchWidth, SearchHeight);
        if (View.Search.Length > 0) Put(into, AchieveSpot.Cross, 0, GoX - CrossWidth - 2, GoY + 1, CrossWidth, 23);
        Put(into, AchieveSpot.Magnifier, 0, GoX, GoY, GoWidth, GoHeight);
        if (View.ManyShown) Put(into, AchieveSpot.Many, 0, ManyX, ManyY, ManyWidth, ManyHeight, off: !View.CanMany);
        if (List.Hidden) return;
        into.Begin(0);
        for (int row = List.First; row < List.End; row++)
        {
            into.In(row);
            LayRow(into, row, ListX, List.YOf(row));
        }
    }

    void LayRow(PlaceList into, int row, double x, double y)
    {
        var r = View.RowOf(row);
        int first = row * InRow;
        Put(into, AchieveSpot.Mark, first, x + 518, y + 8, 28, 26, r.Id);
        Put(into, AchieveSpot.Expand, first, x + 552, y + 10, 22, 22, r.Id);
        if (r.Links.Count > 0)
        {
            var links = LinksOf(row);
            for (int i = 0; i < links.Count; i++) Put(into, AchieveSpot.Link, first + i, x + links[i].X, y + links[i].Y, links[i].Width, links[i].Height, r.Id);
        }
        double reward = y + RewardY(r.Done, TwoLines(row)), text = x + RewardTextX(r);
        if (r.Item != 0) Put(into, AchieveSpot.Reward, first, text, reward + RewardDown + 2, RewardWidth(row), 23, r.Id, pad: false, finger: false);
        for (int i = 0; i < r.Colors.Count; i++) Put(into, AchieveSpot.Color, first + i, x + RewardX + ColorStep * i, reward, ColorWidth, ColorHeight, r.Id, pad: false);
        Put(into, AchieveSpot.Claim, first, x + 495, y + 104, 72, 29, r.Id, !View.CanClaim(row));
        if (!View.IsOpen(row)) return;
        double dx = x + DetailX, dy = y + DetailY, slots = dy + SlotsY(r);
        for (int i = 0; i < r.Needs.Count; i++) Put(into, AchieveSpot.Need, first + i, dx + 4, dy + 8 + LineStep * i, 550, LineStep, r.Needs[i].Id);
        for (int i = 0; i < r.Grades.Count; i++) Put(into, AchieveSpot.Grade, first + i, dx + SlotInset + SlotStep * i, slots, SlotSize, SlotSize, ((long)r.Id << 8) + r.Grades[i].Grade);
    }

    void LayKinds(PlaceList into)
    {
        into.Above(true);
        for (int i = 0; i <= View.KindRows.Length; i++)
            Put(into, i == 0 ? AchieveSpot.TickAll : AchieveSpot.Tick, Math.Max(0, i - 1), BoxX + TickX, BoxY + TickY + TickStep * i, TickWidth, TickHeight);
        into.Begin();
        Put(into, AchieveSpot.Ok, 0, BoxX + 58, BoxY + BoxFoot(View.KindRows.Length), 106, 42, off: !View.CanSetKinds);
        Put(into, AchieveSpot.Cancel, 0, BoxX + 164, BoxY + BoxFoot(View.KindRows.Length), 106, 42);
    }

    // ---- what a press does

    protected override void Click(PlaceHit hit, bool shift)
    {
        int row = hit.Index / InRow, n = hit.Index % InRow;
        switch ((AchieveSpot)hit.Part)
        {
            case AchieveSpot.Category: View.PickTab(hit.Index); break;
            case AchieveSpot.Clear: View.PickClear(hit.Index); break;
            case AchieveSpot.Kinds: View.OpenKinds(); break;
            case AchieveSpot.Magnifier: View.PickSearch(); break;
            case AchieveSpot.Cross: View.ClearSearch(); break;
            case AchieveSpot.Filter: filterOpen = !filterOpen; Relay(); break;
            case AchieveSpot.FilterRow: filterOpen = false; Relay(); View.PickFilter(hit.Index); break;
            case AchieveSpot.Claim: View.PickClaim(row); break;
            case AchieveSpot.Mark: View.PickMark(row); break;
            case AchieveSpot.Expand:
                View.PickOpen(row);
                if (View.IsOpen(row)) List.Show(row, StepOf(row));
                break;
            case AchieveSpot.Need: View.PickNeed(row, n); break;
            case AchieveSpot.Link when LinksOf(row) is var links && n < links.Count: View.Follow(links[n].Address); break;
            case AchieveSpot.Grade: if (shift) View.PickLink(row, View.RowOf(row).Grades[n].Grade); break;
            case AchieveSpot.TickAll: View.TickAll(); break;
            case AchieveSpot.Tick: View.Tick(View.KindRows[hit.Index]); break;
            case AchieveSpot.Ok: View.SetKinds(); break;
            case AchieveSpot.Cancel: View.CloseKinds(); break;
            case AchieveSpot.Many: View.PickMany(); break;
        }
    }

    protected override bool CloseOver()
    {
        if (!filterOpen) return false;
        filterOpen = false;
        Relay();
        return true;
    }

    public override bool Back()
    {
        if (!View.KindsOpen) return CloseOver();
        View.CloseKinds();
        return true;
    }

    // the tooltip of one of the last trophies is a part of the window
    protected override PlacedMarks HoverMarks(PlaceHit from, PlaceHit to) => from.Part == (int)AchieveSpot.Clear || to.Part == (int)AchieveSpot.Clear ? PlacedMarks.Own : PlacedMarks.None;

    protected override int FieldPart => (int)AchieveSpot.Search;
    protected override void Typed() => Relay(PlacedMarks.Search | PlacedMarks.States);

    // ---- the pad

    public override string PadWord(PlaceHit hit) => (AchieveSpot)hit.Part switch
    {
        AchieveSpot.Claim => "$s_achieve_reward_accept",
        AchieveSpot.Many => View.ManyText,
        AchieveSpot.Grade => null,
        _ => "ok",
    };
    public override (int Part, int Index) PadFirst => View.OnSummary ? ((int)AchieveSpot.Clear, 0) : ((int)AchieveSpot.Expand, List.First * InRow);
    object page = new();
    public override object PadPage => page;
    public override bool HasTabs => true;
    public override bool StepTab(int by)
    {
        int n = View.Nodes.Count;
        if (n == 0) return false;
        View.PickTab((View.Tab + by + n) % n);
        Tabs.Show(View.Tab, TabHeight);
        return true;
    }
}
