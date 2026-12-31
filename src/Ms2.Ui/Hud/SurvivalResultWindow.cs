using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

public enum SurvivalResultSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Watch, Leave, Bonus, Item }

/// <summary>The end of a survival round, for a mouse. The window is the part at the lower edge of the stage, which takes the mouse; the record
/// at the upper edge only shows something and is drawn with it.</summary>
public sealed class SurvivalResultWindow : PlacedWindow
{
    /// <summary>The lower part begins under its two buttons.</summary>
    public const double Wide = 780, PanelHigh = 331, PanelY = 50, FromBottom = 391, TopWide = 866, ButtonWide = 168, ButtonHigh = 54, WatchX = 152, LeaveX = 462,
        BonusX = 41, BonusY = 103.6, BonusWide = 27, BonusHigh = 26, ItemY = 247, ItemSize = 60;
    public static readonly double[] ItemsX = [414, 482, 549, 616, 683];
    /// <summary>The file's frames a second, the last one of each part's way in, and the way out of both: the window is left when the lower part is gone.</summary>
    public const double Rate = 60;
    public const int TopOpened = 147, PanelOpened = 35, TopCloses = 148, PanelCloses = 49, PanelClosed = 66, FlashRests = 65;
    const double OpenTime = TopOpened / Rate, CloseTime = (PanelClosed - PanelCloses) / Rate;

    static readonly PressSounds sounds = PressSounds.Of((SurvivalResultSpot.None, "nothing"), (SurvivalResultSpot.Body, "the panel"), (SurvivalResultSpot.Bar, "it has no title bar"),
        (SurvivalResultSpot.Bonus, "it only explains"), (SurvivalResultSpot.Item, "it only explains"));

    public SurvivalResultView View { get; }
    double open, closing, headWide;

    public SurvivalResultWindow(SurvivalResultView view)
    {
        View = view;
        (view.CentredSize, view.FromBottom) = ((Wide, PanelY + PanelHigh), FromBottom);
        view.Moved = () => Relay(PlacedMarks.All);
    }

    public override double Width => Wide;
    public override double Height => PanelY + PanelHigh;
    public override double BarHeight => 0;
    public override PressSounds Sounds => sounds;

    /// <summary>The frame of the record, and that of the part below.</summary>
    public int TopFrame => View.Leaving ? TopCloses + (int)(Math.Min(closing, CloseTime) * Rate) : Math.Min((int)(open * Rate), TopOpened);
    public int PanelFrame => View.Leaving ? Math.Min(PanelCloses + (int)(closing * Rate), PanelClosed) : Math.Min((int)(open * Rate), PanelOpened);
    /// <summary>How many frames old the part below is: the clip of a new level in it goes on when the part itself stands.</summary>
    public int PanelClock => (int)(open * Rate);

    /// <summary>How wide the words before the level are drawn: the arrow stands behind them.</summary>
    public double HeadWide { get => headWide; set { if (Math.Abs(value - headWide) < .01) return; headWide = value; Relay(PlacedMarks.States); } }

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        if (View.CanWatch) into.Add((int)SurvivalResultSpot.Watch, 0, WatchX, 0, ButtonWide, ButtonHigh, off: View.NobodyLeft || View.Leaving);
        into.Add((int)SurvivalResultSpot.Leave, 0, LeaveX, 0, ButtonWide, ButtonHigh, off: View.Leaving);
        if (View.Bonus) into.Add((int)SurvivalResultSpot.Bonus, 0, BonusX + HeadWide, PanelY + BonusY, BonusWide, BonusHigh, pad: false);
        for (int i = 0; i < View.Items.Count; i++)
            if (View.Items[i] is { } item) into.Add((int)SurvivalResultSpot.Item, i, ItemsX[i], PanelY + ItemY, ItemSize, ItemSize, item.Item?.ItemId ?? 0);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((SurvivalResultSpot)hit.Part)
        {
            case SurvivalResultSpot.Watch: View.PressWatch(); break;
            case SurvivalResultSpot.Leave: View.Press(); break;
        }
    }
    public override (int Part, int Index) PadFirst => ((int)SurvivalResultSpot.Leave, 0);

    protected override bool Runs => View.Leaving ? closing < CloseTime : View.Seen && open < OpenTime;
    protected override void Run(double dt)
    {
        if (!Runs) return;
        if (!View.Leaving) { open = Math.Min(open + dt, OpenTime); return; }
        closing += dt;
        if (closing >= CloseTime) View.Left();
    }
}

/// <summary>That window on the stage of the dialogs.</summary>
public sealed class SurvivalResultWindowHost : PlacedWindowHost
{
    public readonly SurvivalResultWindow Window;
    protected override bool Fits => true;

    public SurvivalResultWindowHost(SurvivalGameResultDialogController c, SurvivalResultView view, Action released) : this(c, new SurvivalResultWindow(view), released) { }
    SurvivalResultWindowHost(SurvivalGameResultDialogController c, SurvivalResultWindow window, Action released) : base(c.Movie, window)
    {
        Window = window;
        Join(window.View, released);
        window.CloseAsked = window.View.Press;
    }

    // its parts come and go by the file's own timeline
    protected override (double Open, double Close)? FadeOnly => (0, 0);
    protected override bool FadesItself => true;

    protected override void ShowTooltip(in Place at)
    {
        var tip = (SurvivalResultSpot)at.Part switch
        {
            SurvivalResultSpot.Item => Window.View.TipOf(Window.View.Items[at.Index]),
            SurvivalResultSpot.Bonus => Window.View.BonusTip(),
            _ => null,
        };
        if (tip != null) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }
}
