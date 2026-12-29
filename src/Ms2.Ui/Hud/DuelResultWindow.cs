using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

public enum DuelResultSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Leave }

/// <summary>The window of a ranked fight's end, for a mouse: only its button is pressed, and only that closes it.</summary>
public sealed class DuelResultWindow : PlacedWindow
{
    public const double Wide = 974, High = 708, LeaveX = 394, LeaveY = 623, LeaveWide = 186, LeaveHigh = 42;
    static readonly PressSounds sounds = PressSounds.Of((DuelResultSpot.None, "nothing"), (DuelResultSpot.Body, "the panel"));

    public DuelResultView View { get; }

    public DuelResultWindow(DuelResultView view)
    {
        View = view;
        view.CentredSize = (Wide, High);
        view.Moved = () => Relay(PlacedMarks.All);
    }

    public override double Width => Wide;
    public override double Height => High;
    public override double BarHeight => 0;
    public override PressSounds Sounds => sounds;

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        into.Add((int)DuelResultSpot.Leave, 0, LeaveX, LeaveY, LeaveWide, LeaveHigh);
    }

    protected override void Click(PlaceHit hit, bool shift) { if ((DuelResultSpot)hit.Part == DuelResultSpot.Leave) View.Leave(); }
    public override (int Part, int Index) PadFirst => ((int)DuelResultSpot.Leave, 0);
}

/// <summary>That window on the stage of the dialogs.</summary>
public sealed class DuelResultWindowHost : PlacedWindowHost
{
    public readonly DuelResultWindow Window;
    protected override bool Fits => true;

    public DuelResultWindowHost(PvPRankDuelResultDialogController c, DuelResultView view, Action released) : this(c, new DuelResultWindow(view), released) { }
    DuelResultWindowHost(PvPRankDuelResultDialogController c, DuelResultWindow window, Action released) : base(c.Movie, window)
    {
        Window = window;
        Join(window.View, released);
    }
}
