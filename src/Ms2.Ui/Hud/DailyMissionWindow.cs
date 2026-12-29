namespace Ms2.Ui.Hud;

public enum DailySpot
{
    None, Body, Bar, Close, Up, Down, Thumb, Track,
    Group, Mission, Item, Points, Exp, Claim, PathItem, Take, Info,
}

/// <summary>
/// The window of the daily missions for a mouse, in the places of the original's: what the points of the day give at the top, the groups
/// under it, and the missions of the chosen group. What it shows and reports is <see cref="DailyMissionView"/>'s.
/// </summary>
public sealed class DailyMissionWindow : PlacedWindow
{
    public const double W = 884, H = 560;
    public const double TabX = 16, TabY = 261, TabWidth = 142, TabHeight = 60, TabStep = 142;
    public const double ListX = 16, ListY = 328.5, RowWidth = 832, RowHeight = 60, ListHeight = 180;
    public const double BarX = 851, BarY = 331, BarWide = 24, Arrow = 25, BarTrack = 126;
    public const double PathX = 15, PathY = 86, PathWidth = 680;
    /// <summary>The parts of a row, from its corner.</summary>
    public const double ItemX = 701, PointsX = 650, ExpX = 599, PartY = 5, PartSize = 48, ClaimX = 756, ClaimY = 16, ClaimWidth = 62, ClaimHeight = 29;
    public const double TextX = 35, TextWidth = 560;
    public const double InfoX = 852, InfoY = 74, InfoSize = 22;
    public static readonly PathLook Way = new(149, 38);

    static readonly PressSounds sounds = PressSounds.Of(
        (DailySpot.None, "nothing"), (DailySpot.Body, "the panel"), (DailySpot.Bar, "the title bar"), (DailySpot.Track, "the bar's groove"), (DailySpot.Mission, "a row that only lights up"),
        (DailySpot.Item, "an item's tooltip"), (DailySpot.PathItem, "an item's tooltip"), (DailySpot.Points, "a picture with a tooltip"), (DailySpot.Exp, "a picture with a tooltip"), (DailySpot.Info, "a sign with a tooltip"));

    public DailyMissionView View { get; }

    public DailyMissionWindow(DailyMissionView view) : base(2)
    {
        View = view;
        view.CentredSize = (W, H);     // what shows: the movie counts what it hides too
        view.Moved = Moved;
        List.Place(ListX, ListY, RowWidth, ListHeight);
        List.Bar.Place(BarX, BarY, BarWide, Arrow, BarTrack);
        List.Bar.MinThumb = List.Bar.MaxThumb = BarTrack / 2;
        Path.Place(PathX, PathY, PathWidth, PathLook.High);
    }

    public RowList List => Lists[0];
    public RowList Path => Lists[1];
    public override double Width => W;
    public override double Height => H;
    public override PressSounds Sounds => sounds;
    public static PressSounds PartSounds => sounds;

    int filled;
    void Moved(DailyChange what)
    {
        if ((what & DailyChange.List) != 0)
        {
            List.SetRows(View.Rows.Count, RowHeight);
            if (filled != View.Filled) { List.Bar.MoveTo(0); page = new(); }
            filled = View.Filled;
        }
        if ((what & DailyChange.Rows) != 0) List.MarkAll();
        if ((what & DailyChange.Guide) != 0) Way.SetRows(Path, View.Path);
        Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }

    void Put(PlaceList into, DailySpot part, int index, double x, double y, double w, double h, long thing = 0, bool off = false, bool pad = true, bool finger = true) =>
        into.Add((int)part, index, x, y, w, h, thing, off, finger ? Touch.FingerHit.Target : Touch.FingerHit.None, pad);

    protected override void Lay(PlaceList into)
    {
        Way.Lay(into, 1, Path, View.Path, (int)DailySpot.PathItem, (int)DailySpot.Take, 0, View.CanTake);
        into.Begin();
        for (int i = 0; i < View.Groups.Count; i++) Put(into, DailySpot.Group, i, TabX + i * TabStep, TabY, TabWidth, TabHeight, i, !View.Groups[i].On);
        into.Begin(0);
        for (int row = List.First; row < List.End; row++)
        {
            into.In(row);
            var r = View.Rows[row];
            double y = List.YOf(row);
            Put(into, DailySpot.Mission, row, ListX, y, RowWidth, RowHeight, r.Id, pad: false, finger: false);
            if (r.Exp > 0) Put(into, DailySpot.Exp, row, ListX + ExpX, y + PartY, PartSize, PartSize, r.Id, pad: false);
            if (r.Points > 0) Put(into, DailySpot.Points, row, ListX + PointsX, y + PartY, PartSize, PartSize, r.Id, pad: false);
            if (r.Reward != null) Put(into, DailySpot.Item, row, ListX + ItemX, y + PartY, PartSize, PartSize, r.Id);
            if (!r.Taken) Put(into, DailySpot.Claim, row, ListX + ClaimX, y + ClaimY, ClaimWidth, ClaimHeight, r.Id, !View.CanClaim(row));
        }
        into.Begin();
        Put(into, DailySpot.Info, 0, InfoX, InfoY, InfoSize, InfoSize);
        Put(into, DailySpot.Close, 0, 852, 16, 26, 27);
    }

    static int RowOf(PlaceHit hit) => (DailySpot)hit.Part is DailySpot.Mission or DailySpot.Item or DailySpot.Points or DailySpot.Exp or DailySpot.Claim ? hit.Index : -1;
    /// <summary>The row the mouse is on, which is white.</summary>
    public int RowUnder => RowOf(Hover);
    protected override PlacedMarks HoverMarks(PlaceHit from, PlaceHit to)
    {
        if (RowOf(from) == RowOf(to)) return PlacedMarks.None;
        if (RowOf(from) >= 0) List.Mark(RowOf(from));
        if (RowOf(to) >= 0) List.Mark(RowOf(to));
        return PlacedMarks.Scrolled;
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((DailySpot)hit.Part)
        {
            case DailySpot.Group: View.PickGroup(hit.Index); break;
            case DailySpot.Claim: View.PickClaim(hit.Index); break;
            case DailySpot.Take: View.PickReward(hit.Index); break;
        }
    }

    // ---- the pad

    public override string PadWord(PlaceHit hit) => (DailySpot)hit.Part switch
    {
        DailySpot.Claim or DailySpot.Take => "$s_achieve_reward_accept",
        DailySpot.Item or DailySpot.PathItem or DailySpot.Info => null,
        _ => "ok",
    };
    public override (int Part, int Index) PadFirst => ((int)DailySpot.Item, List.First);
    object page = new();
    public override object PadPage => page;
    public override bool HasTabs => true;
    public override bool StepTab(int by)
    {
        int n = View.Groups.Count;
        for (int i = 1, at = View.Group; i <= n; i++)
        {
            at = (at + by + n) % n;
            if (!View.CanPick(at)) continue;
            View.PickGroup(at);
            return true;
        }
        return false;
    }
}
