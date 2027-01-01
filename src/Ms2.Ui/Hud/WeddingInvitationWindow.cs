namespace Ms2.Ui.Hud;

public enum WeddingInvitationSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Add, Send }

/// <summary>
/// The wedding invitation for a mouse, in the places of the original's: who gets one above, in a page that rolls when the names are many,
/// and the card below. What it shows and reports is <see cref="WeddingInvitationView"/>'s.
/// </summary>
public sealed class WeddingInvitationWindow : PlacedWindow
{
    public const double W = 460, H = 607;
    public const double NamesX = 27, NamesY = 104, NamesWide = 390, NamesHigh = 90;
    public const double BarWide = 24, Arrow = 25, BarTrack = 48;

    static readonly PressSounds sounds = PressSounds.Of(
        (WeddingInvitationSpot.None, "nothing"), (WeddingInvitationSpot.Body, "the panel"), (WeddingInvitationSpot.Bar, "the title bar"), (WeddingInvitationSpot.Track, "the bar's groove"));

    public WeddingInvitationView View { get; }
    /// <summary>The names, a row for each line of them: they roll by whole lines, and no line shows cut.</summary>
    public RowList Names => Lists[0];

    public WeddingInvitationWindow(WeddingInvitationView view) : base(1)
    {
        View = view;
        view.CentredSize = (464, 611.9);      // the movie counts the shade of its frame
        view.Moved = Moved;
        Names.Place(NamesX, NamesY, NamesWide, NamesHigh);
        Names.Bar.Place(423, 95, BarWide, Arrow, BarTrack);
    }

    public override double Width => W;
    public override double Height => H;
    public override PressSounds Sounds => sounds;
    public static PressSounds PartSounds => sounds;

    void Moved()
    {
        if (View.Receivers.Length == 0) SetNames(0, lineHigh);
        Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }
    int lineHigh = 20;

    /// <summary>The room above the first line and under the last.</summary>
    const int Room = 4;

    /// <summary>The names are so many lines of this height at the text size of now, which only the drawing side knows.</summary>
    public void SetNames(int lines, int high)
    {
        if (lines == Names.Count && high == lineHigh) return;
        lineHigh = high;
        Names.Place(NamesX, NamesY, NamesWide, Math.Max(1, (int)(NamesHigh - Room) / high) * high + Room);
        Names.SetRows(lines, high, null, Room);
        Mark(PlacedMarks.States);
    }

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        into.Add((int)WeddingInvitationSpot.Add, 0, 350, 60, 94, 31);
        into.Add((int)WeddingInvitationSpot.Send, 0, 154, 555, 156, 42, 0, View.Waits());
        into.Add((int)WeddingInvitationSpot.Close, 0, 422, 15, 24, 24);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((WeddingInvitationSpot)hit.Part)
        {
            case WeddingInvitationSpot.Add: View.PopupAsked(); break;
            case WeddingInvitationSpot.Send: View.Send(); break;
        }
    }

    public override (int Part, int Index) PadFirst => ((int)(View.Count == 0 ? WeddingInvitationSpot.Add : WeddingInvitationSpot.Send), 0);
}

/// <summary>The wedding invitation drawn by the engine, on the stage of its movie.</summary>
public sealed class WeddingInvitationWindowHost : PlacedWindowHost
{
    public readonly WeddingInvitationWindow Window;

    public WeddingInvitationWindowHost(WeddingInvitationDialogController controller) : this(controller, new WeddingInvitationWindow(new WeddingInvitationView())) { }

    WeddingInvitationWindowHost(WeddingInvitationDialogController controller, WeddingInvitationWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
    }

    protected override bool Fits => true;
}
