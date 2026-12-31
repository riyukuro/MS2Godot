using Ms2.Ui.Items;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

public enum TreasureMapSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Item, Shown, Submit }

/// <summary>The appraise of a treasure map for a mouse, in the places of the original's: the board with the map left, the maps of the bag
/// right. It has no close button and nothing drags it: it stands beside the talk it belongs to.</summary>
public sealed class ItemTreasureMapWindow : PlacedWindow
{
    public const int Columns = 5, Rows = 7;
    /// <summary>The movie's own null point in the window: its light reaches further up than its ground.</summary>
    public const double OriginX = 74, OriginY = 104, Wide = 1043, High = 661,
        ListX = OriginX + 546, ListY = OriginY + 33 + 34, Step = 63, Tile = 60, ListHigh = Rows * Step - (Step - Tile), BarX = ListX + 316,
        BoardX = OriginX + 39, BoardY = OriginY + 121, SlotX = BoardX + 186.5, SlotY = BoardY + 6, SlotIn = 13,
        SubmitX = BoardX + 145.5, SubmitY = BoardY + 298.95, SubmitWide = 168, SubmitHigh = 54;

    static readonly PressSounds sounds = PressSounds.Of(
        (TreasureMapSpot.None, "nothing"), (TreasureMapSpot.Body, "the panel"), (TreasureMapSpot.Bar, "no title bar"), (TreasureMapSpot.Track, "the bar itself"),
        (TreasureMapSpot.Shown, "the map on the board, to look at"),
        (TreasureMapSpot.Item, "a map of the list: the movie picks it without a sound"));

    public ItemTreasureMapView View { get; }
    public RowList Grid => Lists[0];

    public ItemTreasureMapWindow(ItemTreasureMapView view) : base(1)
    {
        View = view;
        view.CentredSize = (Wide, High);
        view.Moved = Fill;
        Grid.Place(ListX, ListY, Step * Columns, ListHigh);
        Grid.Bar.Place(BarX, ListY, EmoteWindow.BarWide, EmoteWindow.Arrow, ListHigh - 2 * EmoteWindow.Arrow);
        Fill();
    }

    public override double Width => Wide;
    public override double Height => High;
    public override double BarHeight => 0;
    /// <summary>How high the movie's own clip is when the client places it: its lower edge, not the picture's, goes by the talk's line.</summary>
    public const int MovieHigh = 641;
    protected override bool HeldAt(double x, double y) => false;
    public override PressSounds Sounds => sounds;

    /// <summary>The light that flashes up over a map that became an item: a frame of its clip, -1 while it is not there.</summary>
    public int StampFrame { get; private set; } = -1;
    public const int StampFrames = 60;
    const double Rate = 60;
    double stamped;
    int stamps;

    protected override bool Runs => StampFrame >= 0;
    protected override void Run(double dt)
    {
        stamped += dt;
        int frame = (int)(stamped * Rate);
        StampFrame = frame < StampFrames ? frame : -1;
    }

    void Fill()
    {
        if (stamps != View.Stamps) (stamps, stamped, StampFrame) = (View.Stamps, 0, 0);
        int rows = (View.Items.Count + Columns - 1) / Columns;
        if (Grid.Count != rows) Grid.SetRows(rows, Step, end: Tile - Step); else Grid.MarkAll();
        Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }

    protected override void Lay(PlaceList into)
    {
        into.Begin(0);
        for (int row = Grid.First; row < Grid.End; row++)
        {
            into.In(row);
            for (int c = 0, i = row * Columns; c < Columns && i < View.Items.Count; c++, i++)
                into.Add((int)TreasureMapSpot.Item, i, ListX + c * Step, Grid.YOf(row), Tile, Tile, i + 1, false, FingerHit.Target, true);
        }
        into.Begin();
        if (View.Shown != null) into.Add((int)TreasureMapSpot.Shown, 0, SlotX + SlotIn, SlotY + SlotIn, Tile, Tile, 0, false, FingerHit.Target, true);
        into.Add((int)TreasureMapSpot.Submit, 0, SubmitX, SubmitY, SubmitWide, SubmitHigh, 0, !View.Ready, FingerHit.Target, true);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((TreasureMapSpot)hit.Part)
        {
            case TreasureMapSpot.Item: View.Pick(hit.Index); break;
            case TreasureMapSpot.Submit: View.Press(); break;
        }
    }

    /// <summary>The item of a place, null where none is.</summary>
    public ItemInfoSlot SlotOf(PlaceHit hit) => (TreasureMapSpot)hit.Part switch
    {
        TreasureMapSpot.Item when hit.Index < View.Items.Count => View.Items[hit.Index],
        TreasureMapSpot.Shown => View.Shown,
        _ => null,
    };

    public override (int Part, int Index) PadFirst => View.Ready ? ((int)TreasureMapSpot.Submit, 0) : View.Items.Count > 0 ? ((int)TreasureMapSpot.Item, Math.Max(0, View.Picked)) : default;
    public override string PadWord(PlaceHit hit) => (TreasureMapSpot)hit.Part == TreasureMapSpot.Shown ? null : "ok";
}

/// <summary>The appraise of a treasure map drawn by the engine, on the stage of the dialogs. What the window reports reaches
/// <see cref="ItemTreasureMapDialogController"/>.</summary>
public sealed class ItemTreasureMapWindowHost : PlacedWindowHost
{
    public readonly ItemTreasureMapWindow Window;

    public ItemTreasureMapWindowHost(ItemTreasureMapDialogController c) : this(c, new ItemTreasureMapWindow(new ItemTreasureMapView())) { }

    ItemTreasureMapWindowHost(ItemTreasureMapDialogController c, ItemTreasureMapWindow window) : base(c.Movie, window)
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
