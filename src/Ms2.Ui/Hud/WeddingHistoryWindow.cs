namespace Ms2.Ui.Hud;

public enum WeddingHistorySpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Tab }

/// <summary>
/// The window of the intimacy's history for a mouse, in the places of the original's: two tabs, and under them how the intimacy grows or
/// the lines of what it has grown by. What it shows and reports is <see cref="WeddingHistoryView"/>'s.
/// </summary>
public sealed class WeddingHistoryWindow : PlacedWindow
{
    public const double W = 488, H = 531;
    public const double TabX = 9, TabY = 47.75, TabWidth = 150, TabHigh = 31;
    /// <summary>The lines, as many as fit whole.</summary>
    public const double LinesX = 34, LinesY = 109, LinesWidth = 400, LineHigh = 23;
    public const int LinesShown = 17;
    public const double BarX = 446, BarY = 110, BarWide = 10, BarHigh = 384, ThumbHigh = 30;

    static readonly PressSounds sounds = PressSounds.Of(
        (WeddingHistorySpot.None, "nothing"), (WeddingHistorySpot.Body, "the panel"), (WeddingHistorySpot.Bar, "the title bar"), (WeddingHistorySpot.Track, "the bar's groove"));

    public WeddingHistoryView View { get; }

    public WeddingHistoryWindow(WeddingHistoryView view) : base(1)
    {
        View = view;
        view.CentredSize = (492, 535.95);     // the movie counts the shade of its frame
        view.Moved = Moved;
        List.Place(LinesX, LinesY, LinesWidth, LineHigh * LinesShown);
        List.Bar.Place(BarX, BarY, BarWide, 0, BarHigh);
        List.Bar.MinThumb = List.Bar.MaxThumb = ThumbHigh;
    }

    public RowList List => Lists[0];
    public override double Width => W;
    public override double Height => H;
    public override PressSounds Sounds => sounds;
    public static PressSounds PartSounds => sounds;

    IReadOnlyList<string> lines;
    int read;

    /// <summary>The history stays where it was read while the other page is looked at.</summary>
    void Moved()
    {
        page = new();
        if (!List.Hidden) read = List.Bar.First;
        if (lines != View.Lines) (lines, read) = (View.Lines, 0);
        if (View.Tab != 1) List.Hide();
        else
        {
            List.SetRows(View.Lines.Count, LineHigh);
            List.Bar.MoveTo(read);
        }
        Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        for (int i = 0; i < WeddingHistoryView.Tabs.Length; i++) into.Add((int)WeddingHistorySpot.Tab, i, TabX + i * TabWidth, TabY, TabWidth, TabHigh, i);
        into.Add((int)WeddingHistorySpot.Close, 0, 455, 10, 24, 24);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        if ((WeddingHistorySpot)hit.Part == WeddingHistorySpot.Tab) View.Pick(hit.Index);
    }

    public override (int Part, int Index) PadFirst => ((int)WeddingHistorySpot.Tab, View.Tab);
    object page = new();
    public override object PadPage => page;
    public override bool HasTabs => true;
    public override bool StepTab(int by)
    {
        int n = WeddingHistoryView.Tabs.Length;
        View.Pick(((View.Tab + by) % n + n) % n);
        return true;
    }
}

/// <summary>The window of the intimacy's history drawn by the engine, on the stage of the dialogs.</summary>
public sealed class WeddingHistoryWindowHost : PlacedWindowHost
{
    public readonly WeddingHistoryWindow Window;

    public WeddingHistoryWindowHost(WeddingAffinityDialogController controller) : this(controller, new WeddingHistoryWindow(new WeddingHistoryView())) { }

    WeddingHistoryWindowHost(WeddingAffinityDialogController controller, WeddingHistoryWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
    }

    protected override bool Fits => true;
}
