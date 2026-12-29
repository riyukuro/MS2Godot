namespace Ms2.Ui.Hud;

/// <summary>What the list of the build mode's keys shows (<see cref="ConstructHelpDialogController"/>).</summary>
public sealed class ConstructHelpView : WindowView
{
    public Action Moved = static () => { };
    /// <summary>The house is being planned: nothing in it can be used meanwhile, which the list says.</summary>
    public bool Planning { get; private set; }

    public void Show(bool planning)
    {
        if (planning == Planning) return;
        Planning = planning;
        Moved();
    }
}

public enum ConstructHelpSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Fold }

/// <summary>The list of the build mode's keys for a mouse, in the places of the original's.</summary>
public sealed class ConstructHelpWindow : PlacedWindow
{
    public const double W = 302;
    public const double FoldX = 4, FoldWidth = 294, FoldHeight = 19;
    const double High = 609, PlanningHigh = 649, FoldedHigh = 63, FoldUnder = 25;

    static readonly PressSounds sounds = PressSounds.Of(
        (ConstructHelpSpot.None, "nothing"), (ConstructHelpSpot.Body, "the list"), (ConstructHelpSpot.Bar, "the title bar"), (ConstructHelpSpot.Close, "it has no such button"),
        (ConstructHelpSpot.Up, "it has no bar"), (ConstructHelpSpot.Down, "it has no bar"), (ConstructHelpSpot.Thumb, "it has no bar"), (ConstructHelpSpot.Track, "it has no bar"));

    public ConstructHelpView View { get; }
    public Action Resized = static () => { };
    /// <summary>Only the title shows.</summary>
    public bool Folded { get; private set; }

    public ConstructHelpWindow(ConstructHelpView view)
    {
        View = view;
        view.Moved = Moved;
        view.CentredSize = (W, Height);
    }

    void Moved()
    {
        if (!Folded) View.CentredSize = (W, Height);
        Relay();
        Resized();
    }

    public void Fold(bool on)
    {
        if (on == Folded) return;
        Folded = on;
        Moved();
    }

    public override double Width => W;
    public override double Height => Folded ? FoldedHigh : View.Planning ? PlanningHigh : High;
    public override double BarHeight => 40;
    public override PressSounds Sounds => sounds;

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        into.Add((int)ConstructHelpSpot.Fold, 0, FoldX, Height - FoldUnder, FoldWidth, FoldHeight, 0, false);
    }

    protected override void Click(PlaceHit hit, bool shift) { if ((ConstructHelpSpot)hit.Part == ConstructHelpSpot.Fold) Fold(!Folded); }
    public override (int Part, int Index) PadFirst => ((int)ConstructHelpSpot.Fold, 0);
}

/// <summary>The list of the build mode's keys drawn by the engine, on the stage of the dialogs.</summary>
public sealed class ConstructHelpWindowHost : PlacedWindowHost
{
    public readonly ConstructHelpWindow Window;

    public ConstructHelpWindowHost(ConstructHelpDialogController c) : this(c, new ConstructHelpWindow(new ConstructHelpView())) { }

    ConstructHelpWindowHost(ConstructHelpDialogController c, ConstructHelpWindow window) : base(c.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (c.Native == window.View) c.Native = null; });
        c.Native = window.View;
        window.Resized = Resize;
    }

    protected override bool Fits => true;
    /// <summary>It is a part of the display: the pad's focus comes to it only when it is asked for.</summary>
    protected override bool PadEntersByItself => false;
}
