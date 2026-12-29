using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

public enum DuelSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Tab, Shop, Act, Observe, ObserveInfo, Grades, GradeInfo }

/// <summary>The window of the ranked fights between two players, for a mouse, in the places of the original's.</summary>
public sealed class RankDuelWindow : PlacedWindow
{
    public const double Wide = 928, High = 785, PageX = 199, PageY = 80, ListX = 206, ListY = 88, TabX = 14, TabY = 75, TabStep = 31, TabWide = 167, TabHigh = 31, ShopX = 19, ShopY = 726, ShopWide = 156, ShopHigh = 42,
        ActX = PageX + 427, ActY = PageY + 278, ActWide = 258, ActHigh = 92, CheckX = PageX + 433, CheckY = PageY + 249, CheckWide = 218, CheckHigh = 26, InfoSize = 22,
        GradesX = PageX + 489, GradesY = PageY + 638, GradesWide = 127, GradesHigh = 31;

    static readonly PressSounds sounds = PressSounds.Of((DuelSpot.None, "nothing"), (DuelSpot.Body, "the panel"), (DuelSpot.Bar, "the title bar, which is dragged"),
        (DuelSpot.ObserveInfo, "a sign that only explains"), (DuelSpot.GradeInfo, "a sign that only explains"));

    public RankDuelView View { get; }

    public RankDuelWindow(RankDuelView view)
    {
        View = view;
        view.CentredSize = (Wide, High);
        view.Moved = () => Relay(PlacedMarks.All);
    }

    public override double Width => Wide;
    public override double Height => High;
    public override double BarHeight => 60;
    public override PressSounds Sounds => sounds;

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        for (int i = 0; i < RankDuelView.Tabs; i++) into.Add((int)DuelSpot.Tab, i, TabX, TabY + i * TabStep, TabWide, TabHigh);
        into.Add((int)DuelSpot.Shop, 0, ShopX, ShopY, ShopWide, ShopHigh);
        if (View.Tab == 0)
        {
            into.Add((int)DuelSpot.Observe, 0, CheckX, CheckY, CheckWide, CheckHigh);
            into.Add((int)DuelSpot.ObserveInfo, 0, PageX + 656, PageY + 249, InfoSize, InfoSize, pad: false);
            into.Add((int)DuelSpot.Act, 0, ActX, ActY, ActWide, ActHigh, View.Registered ? 1 : 0);
            into.Add((int)DuelSpot.GradeInfo, 0, PageX + 674, PageY + 400.85, InfoSize, InfoSize, pad: false);
            into.Add((int)DuelSpot.Grades, 0, GradesX, GradesY, GradesWide, GradesHigh);
        }
        into.Add((int)DuelSpot.Close, 0, 890, 16, 26, 27, pad: false);
    }

    public override bool Chosen(PlaceHit hit) => (DuelSpot)hit.Part == DuelSpot.Tab && hit.Index == View.Tab;

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((DuelSpot)hit.Part)
        {
            case DuelSpot.Tab: View.PickTab(hit.Index); break;
            case DuelSpot.Shop: View.Shop(); break;
            case DuelSpot.Act: View.Press(); break;
            case DuelSpot.Observe: View.PickObserve(); break;
            case DuelSpot.Grades: View.ShowGrades(); break;
            case DuelSpot.Close: CloseAsked?.Invoke(); break;
        }
    }

    static readonly object[] pages = [new(), new()];
    public override object PadPage => pages[View.Tab];
    public override (int Part, int Index) PadFirst => View.Tab == 0 ? ((int)DuelSpot.Act, 0) : ((int)DuelSpot.Tab, 1);
    public override bool HasTabs => true;
    public override bool StepTab(int by) { View.PickTab((View.Tab + by + RankDuelView.Tabs) % RankDuelView.Tabs); return true; }
}

/// <summary>That window on the stage of the dialogs.</summary>
public sealed class RankDuelWindowHost : PlacedWindowHost
{
    public readonly RankDuelWindow Window;
    protected override bool Fits => true;

    public RankDuelWindowHost(RankPvPDialogController c, RankDuelView view, Action released) : this(c, new RankDuelWindow(view), released) { }
    RankDuelWindowHost(RankPvPDialogController c, RankDuelWindow window, Action released) : base(c.Movie, window)
    {
        Window = window;
        Join(window.View, released);
    }

    protected override void ShowTooltip(in Place at)
    {
        switch ((DuelSpot)at.Part)
        {
            case DuelSpot.ObserveInfo: TextTooltip(Localize(RankDuelView.ObserveTipKey), at.X, at.Y, at.Width, at.Height, 5); break;
            case DuelSpot.GradeInfo when Window.View.GradeTip() is { } tip: Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height); break;
        }
    }
}
