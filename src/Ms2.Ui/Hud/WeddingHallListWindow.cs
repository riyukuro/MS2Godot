namespace Ms2.Ui.Hud;

public enum WeddingHallListSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Enter }

/// <summary>
/// The list of weddings for a mouse, in the places of the original's: the weddings to come above, those under way below, each with its own
/// bar and a button per wedding. What it shows and reports is <see cref="WeddingHallListView"/>'s.
/// </summary>
public sealed class WeddingHallListWindow : PlacedWindow
{
    public const double W = 440, H = 557;
    public const double ListX = 13, ListWidth = 389, ListHigh = 183, RowStep = 61;
    public const double EnterX = 300, EnterY = 13, EnterWide = 83, EnterHigh = 31;
    public const double BarX = 407, BarWide = 24, Arrow = 25, BarTrack = 135;
    static readonly double[] listY = [96, 327], barY = [94, 325];

    static readonly PressSounds sounds = PressSounds.Of(
        (WeddingHallListSpot.None, "nothing"), (WeddingHallListSpot.Body, "the panel"), (WeddingHallListSpot.Bar, "the title bar"), (WeddingHallListSpot.Track, "the bar's groove"));

    public WeddingHallListView View { get; }

    public WeddingHallListWindow(WeddingHallListView view) : base(listY.Length)
    {
        View = view;
        view.CentredSize = (444, 561.95);     // the movie counts the shade of its frame
        view.Moved = Moved;
        for (int i = 0; i < listY.Length; i++)
        {
            Lists[i].Place(ListX, listY[i], ListWidth, ListHigh);
            Lists[i].Bar.Place(BarX, barY[i], BarWide, Arrow, BarTrack);
            Lists[i].Bar.MinThumb = Lists[i].Bar.MaxThumb = BarTrack / 2;
        }
    }

    public override double Width => W;
    public override double Height => H;
    public override PressSounds Sounds => sounds;
    public static PressSounds PartSounds => sounds;

    /// <summary>The number of a wedding's button: its list and its row.</summary>
    public static int IndexOf(int list, int row) => row * 2 + list;

    void Moved()
    {
        for (int i = 0; i < Lists.Count; i++) Lists[i].SetRows(View.Of(i).Count, RowStep);
        Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        bool off = View.Waits();
        for (int l = 0; l < Lists.Count; l++)
        {
            var list = Lists[l];
            into.Begin(l);
            for (int i = list.First; i < list.End; i++)
            {
                into.In(i);
                into.Add((int)WeddingHallListSpot.Enter, IndexOf(l, i), ListX + EnterX, list.YOf(i) + EnterY, EnterWide, EnterHigh, unchecked((long)View.Of(l)[i].Sn), off);
            }
        }
        into.Begin();
        into.Add((int)WeddingHallListSpot.Close, 0, 402, 15, 24, 24);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        if ((WeddingHallListSpot)hit.Part == WeddingHallListSpot.Enter) View.Enter(hit.Index % 2, hit.Index / 2);
    }

    public override (int Part, int Index) PadFirst =>
        View.Of(0).Count > 0 ? ((int)WeddingHallListSpot.Enter, IndexOf(0, 0)) : View.Of(1).Count > 0 ? ((int)WeddingHallListSpot.Enter, IndexOf(1, 0)) : ((int)WeddingHallListSpot.Close, 0);
}

/// <summary>The list of weddings drawn by the engine, on the stage of its movie.</summary>
public sealed class WeddingHallListWindowHost : PlacedWindowHost
{
    public readonly WeddingHallListWindow Window;

    public WeddingHallListWindowHost(WeddingHallListDialogController controller) : this(controller, new WeddingHallListWindow(new WeddingHallListView())) { }

    WeddingHallListWindowHost(WeddingHallListDialogController controller, WeddingHallListWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
    }

    protected override bool Fits => true;
}
