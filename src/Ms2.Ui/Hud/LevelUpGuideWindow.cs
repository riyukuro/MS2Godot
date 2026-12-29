namespace Ms2.Ui.Hud;

public enum GuideSpot
{
    None, Body, Bar, Close, Up, Down, Thumb, Track,
    Before, After, PathItem, Take, Goal, Kind, Content,
    Box, BoxBar, BoxClose, BoxBefore, BoxAfter, BoxItem, BoxTake, BoxGoal,
}

/// <summary>
/// The window of the level-up guide for a mouse, in the places of the original's: the rewards of the levels, and under them what there is
/// to do at the chosen level. The rewards of an event stand in a box of their own that lies over the window and is moved by its bar; the
/// window under it stays usable. What it shows and reports is <see cref="LevelUpGuideView"/>'s.
/// </summary>
public sealed class LevelUpGuideWindow : PlacedWindow
{
    public const double W = 884, H = 700;
    public const double PathX = 15, PathY = 86, PathWidth = 863, PageY = 214, PageSize = 36, BeforeX = 22, AfterX = 835;
    public const double KindX = 512, KindY = 266, KindStep = 120, KindSize = 22, KindWidth = 100;
    /// <summary>A picture's column and row; three rows show, each whole.</summary>
    public const int Columns = 6;
    public const double ListX = 22, ListY = 313, ListWidth = 822, ListHeight = 381, CellStep = 144, RowHigh = 127, PictureX = 15, PictureY = 3, PictureSize = 70, CellHigh = 116;
    public const double BarX = 851, BarY = 299, BarWide = 24, Arrow = 25, BarTrack = 348;
    /// <summary>The event's box: where it first stands, and its parts from its corner.</summary>
    public const double BoxX = 108, BoxY = 318, BoxW = 877, BoxH = 230, BoxHead = 44;
    const double BoxPathX = 7, BoxPathY = 64, BoxPageY = 192, BoxBeforeX = 14, BoxAfterX = 827;
    /// <summary>So much of the box's bar stays over the window.</summary>
    const double Reachable = 120;
    static readonly PathLook way = LevelUpPackageWindow.Way;

    static readonly PressSounds sounds = PressSounds.Of(
        (GuideSpot.None, "nothing"), (GuideSpot.Body, "the panel"), (GuideSpot.Bar, "the title bar"), (GuideSpot.Track, "the bar's groove"),
        (GuideSpot.PathItem, "an item's tooltip"), (GuideSpot.BoxItem, "an item's tooltip"), (GuideSpot.Box, "the panel"), (GuideSpot.BoxBar, "the title bar"),
        (GuideSpot.BoxGoal, "a goal that is only told"));

    public LevelUpGuideView View { get; }

    public LevelUpGuideWindow(LevelUpGuideView view) : base(3)
    {
        View = view;
        view.CentredSize = (W, H);     // what shows: the movie counts the event's hidden box too
        view.Beside = BoxX + BoxW - W;
        view.Moved = Moved;
        Path.Place(PathX, PathY, PathWidth, PathLook.High);
        List.Place(ListX, ListY, ListWidth, ListHeight);
        List.Bar.Place(BarX, BarY, BarWide, Arrow, BarTrack);
        List.Bar.MinThumb = 26;
        MoveBox(BoxX, BoxY);
    }

    public RowList Path => Lists[0];
    public RowList List => Lists[1];
    public RowList Event => Lists[2];
    public override double Width => W;
    public override double Height => H;
    public override PressSounds Sounds => sounds;

    // ---- the event's box

    public (double X, double Y) Corner { get; private set; }
    /// <summary>The box is another place, or shows or not.</summary>
    public Action BoxMoved = static () => { };
    void MoveBox(double x, double y)
    {
        Corner = (Math.Clamp(x, Reachable - BoxW, W - Reachable), Math.Clamp(y, 0, H - BoxHead));
        Event.Place(Corner.X + BoxPathX, Corner.Y + BoxPathY, PathWidth, PathLook.High);
        BoxMoved();
    }
    protected override void Dragged(PlaceHit part, double byX, double byY)
    {
        if (part.Part != (int)GuideSpot.BoxBar) return;
        MoveBox(Corner.X + byX, Corner.Y + byY);
        Relay();
    }
    bool InBox(double x, double y) => View.EventShown && x >= Corner.X && y >= Corner.Y && x < Corner.X + BoxW && y < Corner.Y + BoxH;
    public override int ListAt(double x, double y) => InBox(x, y) ? -1 : base.ListAt(x, y);
    public override bool Back() => View.ShutEvent();

    bool placed, eventPlaced;
    int filled;
    void Moved(GuideChange what)
    {
        if ((what & GuideChange.Path) != 0)
        {
            way.SetRows(Path, View.Path);
            if (!placed && View.Path.Count > 0) { placed = true; way.ShowBefore(Path, View.Path); }
        }
        if ((what & GuideChange.Event) != 0)
        {
            if (View.EventShown) way.SetRows(Event, View.Event); else Event.Hide();
            if (!eventPlaced && View.Event.Count > 0) { eventPlaced = true; way.ShowBefore(Event, View.Event); }
            BoxMoved();
        }
        if ((what & GuideChange.Contents) != 0)
        {
            List.SetRows((View.Contents.Count + Columns - 1) / Columns, RowHigh);
            if (filled != View.Filled) List.Bar.MoveTo(0);
            filled = View.Filled;
        }
        Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }

    void Put(PlaceList into, GuideSpot part, int index, double x, double y, double w, double h, long thing = 0, bool off = false, bool pad = true, bool finger = true) =>
        into.Add((int)part, index, x, y, w, h, thing, off, finger ? Touch.FingerHit.Target : Touch.FingerHit.None, pad);

    protected override void Lay(PlaceList into)
    {
        way.Lay(into, 0, Path, View.Path, (int)GuideSpot.PathItem, (int)GuideSpot.Take, (int)GuideSpot.Goal, View.CanTake, pick: true, first: true);
        into.Begin();
        Put(into, GuideSpot.Before, 0, BeforeX, PageY, PageSize, PageSize, off: Path.Bar.First <= 0);
        Put(into, GuideSpot.After, 0, AfterX, PageY, PageSize, PageSize, off: Path.Bar.First >= Path.Bar.Last);
        for (int i = 0; i < LevelUpGuideView.Kinds; i++) Put(into, GuideSpot.Kind, i, KindX + i * KindStep, KindY, KindWidth, KindSize);
        into.Begin(1);
        for (int row = List.First; row < List.End; row++)
        {
            into.In(row);
            for (int i = row * Columns; i < Math.Min(View.Contents.Count, (row + 1) * Columns); i++)
                Put(into, GuideSpot.Content, i, ListX + PictureX + i % Columns * CellStep, List.YOf(row) + PictureY, PictureSize, PictureSize, View.Contents[i].Id);
        }
        into.Begin();
        Put(into, GuideSpot.Close, 0, 852, 16, 26, 27);
        if (!View.EventShown) return;
        var (x, y) = Corner;
        into.Above(false);
        Put(into, GuideSpot.Box, 0, x, y, BoxW, BoxH, pad: false, finger: false);
        Put(into, GuideSpot.BoxBar, 0, x, y, BoxW, BoxHead, pad: false, finger: false);
        way.Lay(into, 2, Event, View.Event, (int)GuideSpot.BoxItem, (int)GuideSpot.BoxTake, (int)GuideSpot.BoxGoal, View.CanTakeEvent);
        into.Begin();
        Put(into, GuideSpot.BoxBefore, 0, x + BoxBeforeX, y + BoxPageY, PageSize, PageSize, off: Event.Bar.First <= 0);
        Put(into, GuideSpot.BoxAfter, 0, x + BoxAfterX, y + BoxPageY, PageSize, PageSize, off: Event.Bar.First >= Event.Bar.Last);
        Put(into, GuideSpot.BoxClose, 0, x + 841, y + 10, 26, 27);
    }

    /// <summary>The picture the mouse is on, -1 for none.</summary>
    public int Under => UnderOf(Hover);
    static int UnderOf(PlaceHit hit) => hit.Part == (int)GuideSpot.Content ? hit.Index : -1;
    protected override PlacedMarks HoverMarks(PlaceHit from, PlaceHit to)
    {
        var (a, b) = (UnderOf(from), UnderOf(to));
        if (a == b) return PlacedMarks.None;
        if (a >= 0) List.Mark(a / Columns);
        if (b >= 0) List.Mark(b / Columns);
        return PlacedMarks.Scrolled;
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((GuideSpot)hit.Part)
        {
            case GuideSpot.Before: Step(Path, -1); break;
            case GuideSpot.After: Step(Path, 1); break;
            case GuideSpot.Take: View.PickReward(hit.Index); break;
            case GuideSpot.Goal: View.PickLevel(hit.Index); break;
            case GuideSpot.Kind: View.PickKind(hit.Index); break;
            case GuideSpot.Content: View.PickContent(hit.Index); break;
            case GuideSpot.BoxClose: View.ShutEvent(); break;
            case GuideSpot.BoxBefore: Step(Event, -1); break;
            case GuideSpot.BoxAfter: Step(Event, 1); break;
            case GuideSpot.BoxTake: View.PickEventReward(hit.Index); break;
        }
    }

    /// <summary>A way goes on by one reward.</summary>
    void Step(RowList list, int by)
    {
        if (list.Bar.MoveTo(list.Bar.First + by * list.Bar.Unit)) Relay(PlacedMarks.Scrolled | PlacedMarks.States);
    }

    // ---- the pad

    public override string PadWord(PlaceHit hit) => (GuideSpot)hit.Part switch
    {
        GuideSpot.Take or GuideSpot.BoxTake => "$s_levelup_guide_receive_reward",
        GuideSpot.PathItem or GuideSpot.BoxItem => null,
        GuideSpot.Content when !View.Contents[hit.Index].Opens => null,
        _ => "ok",
    };
    public override (int Part, int Index) PadFirst => View.EventShown ? ((int)GuideSpot.BoxItem, View.Event.Next) : ((int)GuideSpot.PathItem, View.Path.Next);
    /// <summary>The box takes the focus while it is open.</summary>
    public override object PadPage => View.EventShown ? inBox : onWindow;
    static readonly object inBox = new(), onWindow = new();
}
