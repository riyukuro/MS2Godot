namespace Ms2.Ui.Hud;

public enum WeddingBookingSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Tab, Hall, Gift, Earlier, Later, Info, Hour, Public, Left, Right }

/// <summary>
/// The booking of a wedding hall for a mouse, in the places of the original's: the steps above, the page of the open one below and the two
/// buttons between the steps at the foot. What it shows and reports is <see cref="WeddingBookingView"/>'s.
/// </summary>
public sealed class WeddingBookingWindow : PlacedWindow
{
    public const double W = 824, H = 739;
    /// <summary>The page inside the window: its parts are placed from here.</summary>
    public const double PageX = 10, PageY = 131;
    public const double TabY = 62.5, TabWide = 180, TabHigh = 56, TabStep = 187;
    public const double ListX = PageX + 8, ListY = PageY + 8, ListWidth = 225, RowStep = 55;
    public const int RowsShown = 9;
    public const double BarX = PageX + 242, BarY = PageY + 3, BarWide = 24, Arrow = 25, BarTrack = 477.5;
    public const double GiftX = PageX + 451, GiftY = PageY + 413, GiftStep = 60, GiftSize = 50;
    /// <summary>So many gifts have a place.</summary>
    public const int Gifts = 5;
    public const double EarlierX = PageX + 257, LaterX = PageX + 493, DayY = PageY + 89, DayArrow = 36;
    public const double MorningX = PageX + 123.5, AfternoonX = PageX + 409.5, HoursY = PageY + 180, HourWide = 59, HourHigh = 51, HourStep = 63;
    public const int HoursInRow = 4;
    public const double PublicX = PageX + 101, PrivateX = PageX + 424, RadioY = PageY + 454, Radio = 22;
    public const double InfoSize = 22;
    public const double LeftX = 252, RightX = 424, FootY = 678, FootWide = 156, FootHigh = 42;

    static readonly PressSounds sounds = PressSounds.Of(
        (WeddingBookingSpot.None, "nothing"), (WeddingBookingSpot.Body, "the panel"), (WeddingBookingSpot.Bar, "the title bar"), (WeddingBookingSpot.Track, "the bar's groove"),
        (WeddingBookingSpot.Gift, "an item's tooltip"), (WeddingBookingSpot.Info, "a tooltip"));

    public WeddingBookingView View { get; }

    public WeddingBookingWindow(WeddingBookingView view) : base(1)
    {
        View = view;
        view.CentredSize = (W, H);
        view.Moved = Moved;
        List.Place(ListX, ListY, ListWidth, RowStep * RowsShown);
        List.Bar.Place(BarX, BarY, BarWide, Arrow, BarTrack);
        List.Bar.HalfThumb();
        List.Hide();
    }

    public RowList List => Lists[0];
    public override double Width => W;
    public override double Height => H;
    public override PressSounds Sounds => sounds;
    public static PressSounds PartSounds => sounds;

    public double TabX(int tab) => (W - (View.Tabs.Count * TabStep - (TabStep - TabWide))) / 2 + tab * TabStep;
    public static (double X, double Y) HourAt(int hour) =>
        ((hour < 12 ? MorningX : AfternoonX) + hour % HoursInRow * HourStep, HoursY + hour % 12 / HoursInRow * HourHigh);
    public (double X, double Y) InfoAt => View.OnSummary ? (PageX + 598, PageY + 342) : (PageX + 641, PageY + 95);

    IReadOnlyList<WeddingHallRow> listed;
    void Moved()
    {
        var rows = View.Page == WeddingBookingPage.Halls ? View.Halls : null;
        if (!ReferenceEquals(listed, rows))
        {
            listed = rows;
            if (rows == null) List.Hide();
            else List.SetRows(rows.Count, RowStep);
            shown = false;
        }
        if (rows != null && !shown && View.Hall is { } picked)
        {
            shown = true;
            for (int i = 0; i < rows.Count; i++) if (rows[i].Id == picked.Id) List.Show(i, RowStep);
        }
        Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }
    bool shown;

    protected override bool Runs => View.Counting;
    protected override void Run(double dt) => View.Run(dt);
    public override string PressSound(double x, double y) => View.Waits((WeddingBookingSpot)HitTest(x, y).Part) ? null : base.PressSound(x, y);

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        for (int i = 0; i < View.Tabs.Count; i++) into.Add((int)WeddingBookingSpot.Tab, i, TabX(i), TabY, TabWide, TabHigh, off: !View.CanOpen(i));
        switch (View.Page)
        {
            case WeddingBookingPage.Halls: LayHalls(into); break;
            case WeddingBookingPage.Day: LayDay(into); break;
        }
        into.Begin();
        if (View.Page != WeddingBookingPage.Halls) into.Add((int)WeddingBookingSpot.Info, 0, InfoAt.X, InfoAt.Y, InfoSize, InfoSize);
        into.Add((int)WeddingBookingSpot.Left, 0, LeftX, FootY, FootWide, FootHigh, View.Waits(WeddingBookingSpot.Left) ? 1 : 0, !View.LeftOn);
        into.Add((int)WeddingBookingSpot.Right, 0, RightX, FootY, FootWide, FootHigh, View.Waits(WeddingBookingSpot.Right) ? 1 : 0);
        into.Begin();       // by itself: with the last step shut nothing of the page lies under it
        into.Add((int)WeddingBookingSpot.Close, 0, 782, 15, 24, 24);
    }

    void LayHalls(PlaceList into)
    {
        into.Begin(0);
        for (int i = List.First; i < List.End; i++)
        {
            into.In(i);
            into.Add((int)WeddingBookingSpot.Hall, i, ListX, List.YOf(i), ListWidth, RowStep, View.Halls[i].Id, !View.Halls[i].Enabled);
        }
        into.Begin();
        for (int i = 0; i < Math.Min(Gifts, View.Hall?.Gifts.Count ?? 0); i++)
            into.Add((int)WeddingBookingSpot.Gift, i, GiftX + i * GiftStep, GiftY, GiftSize, GiftSize, View.Hall.Gifts[i].Item?.Data.Id ?? 0);
    }

    void LayDay(PlaceList into)
    {
        into.Begin();
        into.Add((int)WeddingBookingSpot.Earlier, 0, EarlierX, DayY, DayArrow, DayArrow, off: !View.Day.Earlier);
        into.Add((int)WeddingBookingSpot.Later, 0, LaterX, DayY, DayArrow, DayArrow, off: !View.Day.Later);
        for (int i = 0; i < WeddingBookingView.Hours; i++)
        {
            var (x, y) = HourAt(i);
            into.Add((int)WeddingBookingSpot.Hour, i, x, y, HourWide, HourHigh, off: !View.Day.Open(i));
        }
        into.Add((int)WeddingBookingSpot.Public, 0, PublicX, RadioY, Radio, Radio);
        into.Add((int)WeddingBookingSpot.Public, 1, PrivateX, RadioY, Radio, Radio);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((WeddingBookingSpot)hit.Part)
        {
            case WeddingBookingSpot.Tab: View.PickTab(hit.Index); break;
            case WeddingBookingSpot.Hall: if (hit.Index < View.Halls.Count) View.PickHall(View.Halls[hit.Index].Id); break;
            case WeddingBookingSpot.Earlier: View.PickDay(-1); break;
            case WeddingBookingSpot.Later: View.PickDay(1); break;
            case WeddingBookingSpot.Hour: View.PickHour(hit.Index); break;
            case WeddingBookingSpot.Public: View.PickPublic(hit.Index == 0); break;
            case WeddingBookingSpot.Left: View.PickLeft(); break;
            case WeddingBookingSpot.Right: View.PickRight(); break;
        }
    }

    public override string PadWord(PlaceHit hit) => (WeddingBookingSpot)hit.Part is WeddingBookingSpot.Gift or WeddingBookingSpot.Info ? null : "ok";
    public override (int Part, int Index) PadFirst => View.Page switch
    {
        WeddingBookingPage.Halls when RowOf(View.Hall) is >= 0 and var row => ((int)WeddingBookingSpot.Hall, row),
        WeddingBookingPage.Day when FirstHour is >= 0 and var hour => ((int)WeddingBookingSpot.Hour, hour),
        _ => ((int)WeddingBookingSpot.Right, 0),
    };
    int RowOf(WeddingHallCard hall)
    {
        for (int i = 0; hall != null && i < View.Halls.Count; i++) if (View.Halls[i].Id == hall.Id) return i;
        return -1;
    }
    int FirstHour
    {
        get
        {
            if (View.Hour >= 0) return View.Hour;
            for (int i = 0; i < WeddingBookingView.Hours; i++) if (View.Day.Open(i)) return i;
            return -1;
        }
    }
    static readonly object[] pages = [.. Enumerable.Range(0, 5).Select(static _ => new object())];
    public override object PadPage => pages[(int)View.Page];
    public override bool HasTabs => View.Tabs.Count > 1;
    public override bool StepTab(int by)
    {
        int count = View.Tabs.Count;
        for (int i = 1, at = View.Tab; i < count; i++)
        {
            at = (at + by + count) % count;
            if (!View.CanOpen(at)) continue;
            View.PickTab(at);
            return true;
        }
        return false;
    }
}

/// <summary>The booking of a wedding hall drawn by the engine, on the stage of its movie.</summary>
public sealed class WeddingBookingWindowHost : PlacedWindowHost
{
    public readonly WeddingBookingWindow Window;

    public WeddingBookingWindowHost(WeddingHallReservationDialogController controller) : this(controller, new WeddingBookingWindow(new WeddingBookingView())) { }

    WeddingBookingWindowHost(WeddingHallReservationDialogController controller, WeddingBookingWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
    }

    protected override bool Fits => true;

    protected override void ShowTooltip(in Place at)
    {
        switch ((WeddingBookingSpot)at.Part)
        {
            case WeddingBookingSpot.Gift when Window.View.Hall is { } hall && at.Index < hall.Gifts.Count && Window.View.TipOf(hall.Gifts[at.Index]) is { } tip:
                Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
                break;
            case WeddingBookingSpot.Info:
                TextTooltip(Localize(Window.View.OnSummary ? WeddingBookingView.SummaryTip : WeddingBookingView.DayTip), at.X, at.Y, at.Width, at.Height, 5);
                break;
        }
    }
}
