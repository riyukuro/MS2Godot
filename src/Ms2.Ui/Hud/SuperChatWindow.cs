using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

public enum SuperChatSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Item, Accept }

/// <summary>The window that chooses the item for the world chat for a mouse, in the places of the original's: the items, what they are for,
/// and the button that takes the choice.</summary>
public sealed class SuperChatWindow : PlacedWindow
{
    public const int Columns = 6;
    public const double Wide = 421, High = 393, ListX = 9, ListY = 48, Step = 63, Tile = 60, ListHigh = 186, BarX = 386.95, NoteX = 14, NoteY = 278, AcceptX = 118, AcceptY = 342, AcceptWide = 186, AcceptHigh = 42;

    static readonly PressSounds sounds = PressSounds.Of(
        (SuperChatSpot.None, "nothing"), (SuperChatSpot.Body, "the panel"), (SuperChatSpot.Bar, "the title bar"), (SuperChatSpot.Track, "the bar itself")).With("select_check", SuperChatSpot.Item);

    public SuperChatView View { get; }
    public RowList Grid => Lists[0];

    public SuperChatWindow(SuperChatView view) : base(1)
    {
        View = view;
        view.CentredSize = (Wide, 392.95);       // as high as the movie says it is
        view.Moved = Fill;
        Grid.Place(ListX, ListY, Step * Columns, ListHigh);
        Grid.Bar.Place(BarX, ListY, EmoteWindow.BarWide, EmoteWindow.Arrow, ListHigh - 2 * EmoteWindow.Arrow);
        Fill();
    }

    public override double Width => Wide;
    public override double Height => High;
    public override double BarHeight => 42;
    public override PressSounds Sounds => sounds;

    void Fill()
    {
        // the places without an item show as well
        int rows = (Math.Max(View.Items.Count, SelectSuperWorldChatController.MinRows) + Columns - 1) / Columns;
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
                into.Add((int)SuperChatSpot.Item, i, ListX + c * Step, Grid.YOf(row), Tile, Tile, i + 1, false, FingerHit.Target, true);
        }
        into.Begin();
        into.Add((int)SuperChatSpot.Accept, 0, AcceptX, AcceptY, AcceptWide, AcceptHigh, 0, false, FingerHit.Target, true);
        into.Add((int)SuperChatSpot.Close, 0, 385, 11, 26, 27, 0, false, FingerHit.Target, true);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((SuperChatSpot)hit.Part)
        {
            case SuperChatSpot.Item: View.Choose(hit.Index); break;
            case SuperChatSpot.Accept: View.Accept(); break;
        }
    }

    public override (int Part, int Index) PadFirst => View.Items.Count > 0 ? ((int)SuperChatSpot.Item, Math.Max(0, View.Chosen)) : ((int)SuperChatSpot.Accept, 0);
}
