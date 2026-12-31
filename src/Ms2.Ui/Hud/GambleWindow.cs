using Ms2.Ui.Items;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

public enum GambleSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Item }

/// <summary>The box of a talk's gamble for a mouse, in the place of the original's: over the line where the talk's lower part begins.
/// Nothing in it can be pressed; what came out tells about itself under the mouse.</summary>
public sealed class GambleWindow : PlacedWindow
{
    /// <summary>The movie's own null point in the window: what came out stands higher than the box.</summary>
    public const double OriginY = 120, Wide = 904, High = OriginY + 420;
    /// <summary>How large the client takes the movie's clip for when it places it.</summary>
    public const int MovieWide = 754, MovieHigh = 419;
    /// <summary>The box in the movie, and in it what came out.</summary>
    public const double BoxX = 150, BoxY = 48, ResultX = BoxX + 106, ResultY = BoxY - 137;
    /// <summary>Where an item's slot comes to rest in its row, and how large it is.</summary>
    public const double SlotX = -79, SlotY = 20, Tile = 60;
    const double ItemX = 174;
    static readonly double[][] rows = [[104], [63, 148], [0, 85, 170]];

    static readonly PressSounds sounds = PressSounds.Of(
        (GambleSpot.None, "nothing"), (GambleSpot.Body, "the picture"), (GambleSpot.Bar, "no title bar"), (GambleSpot.Item, "what came out, to look at"));

    /// <summary>The corner of an item's row on the movie, for one of so many.</summary>
    public static (double X, double Y) RowAt(int index, int count) => (ResultX + ItemX, ResultY + rows[count - 1][index]);

    public GambleView View { get; }

    public GambleWindow(GambleView view) : base(0)
    {
        View = view;
        view.CentredSize = (Wide, High);
        view.Moved = () => Relay(PlacedMarks.All);
        Relay(PlacedMarks.All);
    }

    public override double Width => Wide;
    public override double Height => High;
    public override double BarHeight => 0;
    protected override bool HeldAt(double x, double y) => false;
    public override PressSounds Sounds => sounds;

    protected override bool Runs => View.Film.Counts;
    protected override void Run(double dt)
    {
        int there = There;
        View.Film.Advance(dt);
        if (there != There) Relay(PlacedMarks.States);
    }

    /// <summary>How many of the items are there to be looked at: the movie's take the mouse once they have fully come in.</summary>
    int There
    {
        get
        {
            int n = 0;
            while (n < View.Results.Count && View.Film.ItemAt(n) == GambleFilm.ItemFrames - 1) n++;
            return n;
        }
    }

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        int there = There;
        for (int i = 0; i < there; i++)
        {
            if (View.Results[i].Slot == null) continue;
            var (x, y) = RowAt(i, View.Results.Count);
            into.Add((int)GambleSpot.Item, i, x + SlotX, OriginY + y + SlotY, Tile, Tile, 0, false, FingerHit.Target, true);
        }
    }

    protected override void Click(PlaceHit hit, bool shift) { }

    /// <summary>The item a place tells about, null where none is.</summary>
    public ItemInfoSlot SlotOf(PlaceHit hit) => (GambleSpot)hit.Part == GambleSpot.Item && hit.Index < View.Results.Count ? View.Results[hit.Index].Told : null;

    public override (int Part, int Index) PadFirst => There > 0 ? ((int)GambleSpot.Item, 0) : default;
    public override string PadWord(PlaceHit hit) => null;
}

/// <summary>The box of a talk's gamble drawn by the engine, on the stage of the dialogs.</summary>
public sealed class GambleWindowHost : PlacedWindowHost
{
    public readonly GambleWindow Window;

    public GambleWindowHost(GambleDialogController c) : this(c, new GambleWindow(new GambleView())) { }

    GambleWindowHost(GambleDialogController c, GambleWindow window) : base(c.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (c.Native == window.View) c.Native = null; });
        c.Native = window.View;
    }

    protected override bool Fits => true;

    protected override void ShowTooltip(in Place at)
    {
        if (Window.SlotOf(at.Hit) is { } slot && Window.View.TipOf(slot) is { } tip) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }
}
