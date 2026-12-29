using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

public enum PetUseSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Slot, When, WhenRow, Accept, Cancel }

/// <summary>What the pet uses by itself for a mouse, in the places of the original's: two items, and below which health each is used.</summary>
public sealed class PetUseWindow : PlacedWindow
{
    public const double Wide = 358, High = 281.95, SlotX = 31, SlotY = 62, Step = 80, SlotSize = 60, CaptionX = 100, CaptionY = 66, WhenX = 99, WhenY = 92, WhenWide = 227.95, WhenHigh = 30,
        RowIn = 4, RowStep = 28, RowWide = WhenWide - 2 * RowIn, RowHigh = 26, ListDown = 31, ListHigh = PetUseView.Whens * RowStep + 6, ButtonWide = 106, ButtonHigh = 42, OkX = 73, CancelX = 179, ButtonY = 231;

    static readonly PressSounds sounds = PressSounds.Of((PetUseSpot.None, "nothing"), (PetUseSpot.Body, "the panel"), (PetUseSpot.Bar, "the title bar"), (PetUseSpot.Slot, "an item, which is only dragged"));

    public PetUseView View { get; }
    /// <summary>The row whose choices are open, -1 for none.</summary>
    public int Open { get; private set; } = -1;
    /// <summary>The item of a row leaves it with the mouse.</summary>
    public Action<int> ItemDrag = static _ => { };

    public PetUseWindow(PetUseView view)
    {
        View = view;
        view.CentredSize = (Wide, High);
        view.Moved = () =>
        {
            if (Open >= 0 && !view.Enabled(Open)) Open = -1;
            Relay(PlacedMarks.All & ~PlacedMarks.Own);
        };
        view.Back = Back;
    }

    public override double Width => Wide;
    public override double Height => High;
    /// <summary>The movie's title bar is nearly the whole window.</summary>
    public override double BarHeight => 260;
    public override PressSounds Sounds => sounds;
    public double ListY(int row) => WhenY + row * Step + ListDown;

    protected override void Lay(PlaceList into)
    {
        void Put(PetUseSpot part, int index, double x, double y, double w, double h, long thing = 0, bool off = false) => into.Add((int)part, index, x, y, w, h, thing, off, FingerHit.Target, true);
        into.Begin();
        for (int i = 0; i < PetUseView.Rows; i++)
        {
            Put(PetUseSpot.Slot, i, SlotX, SlotY + i * Step, SlotSize, SlotSize, View.Enabled(i) ? View.Item(i)?.Item?.ItemId ?? 0 : 0);
            Put(PetUseSpot.When, i, WhenX, WhenY + i * Step, WhenWide, WhenHigh, off: !View.Enabled(i));
        }
        Put(PetUseSpot.Accept, 0, OkX, ButtonY, ButtonWide, ButtonHigh);
        Put(PetUseSpot.Cancel, 0, CancelX, ButtonY, ButtonWide, ButtonHigh);
        if (Open < 0) return;
        into.Above(false);
        for (int i = 0; i < PetUseView.Whens; i++) Put(PetUseSpot.WhenRow, i, WhenX + RowIn, ListY(Open) + RowIn + i * RowStep, RowWide, RowHigh);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((PetUseSpot)hit.Part)
        {
            case PetUseSpot.Slot: if (shift) View.Link(hit.Index); break;
            case PetUseSpot.When: Show(Open == hit.Index ? -1 : hit.Index); break;
            case PetUseSpot.WhenRow: int row = Open; Show(-1); if (row >= 0) View.Pick(row, hit.Index); break;
            case PetUseSpot.Accept: View.Ok(); break;
            case PetUseSpot.Cancel: CloseAsked?.Invoke(); break;
        }
    }

    public override bool HasRightClick(PlaceHit hit) => (PetUseSpot)hit.Part == PetUseSpot.Slot && View.Holds(hit.Index);
    protected override void RightClick(PlaceHit hit, double x, double y) { if (!ShiftDown()) View.Take(hit.Index); }
    protected override bool PulledAway(PlaceHit part)
    {
        if ((PetUseSpot)part.Part != PetUseSpot.Slot || !View.Enabled(part.Index)) return false;
        ItemDrag(part.Index);
        return true;
    }

    void Show(int row)
    {
        Open = row;
        Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }

    protected override bool CloseOver()
    {
        if (Open < 0) return false;
        Show(-1);
        return true;
    }

    public override (int Part, int Index) PadFirst => Open >= 0 ? ((int)PetUseSpot.WhenRow, View.Picked(Open)) : ((int)PetUseSpot.Accept, 0);
}
