using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

public enum LootOptionSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Kind, Grade, GradeRow, Accept, Cancel }

/// <summary>What is picked up by itself for a mouse, in the places of the original's: a line for each kind, and the grade from which
/// equipment is taken. A kind the game does not have leaves no gap.</summary>
public sealed class LootOptionWindow : PlacedWindow
{
    public const double Wide = 358, Whole = 396, Step = 32, KindX = 21, KindY = 49.1, KindWide = 167, KindHigh = 31, KindUp = 4, GradeX = 188.8, GradeY = 47, GradeWide = 147.95, GradeHigh = 30,
        RowIn = 4, RowStep = 28, RowWide = 140, RowHigh = 26, RowsY = 78, RowsHigh = 174, ButtonWide = 106, ButtonHigh = 42, OkX = 73, CancelX = 179, ButtonUp = 51, GoodsY = 39.1;

    static readonly PressSounds sounds = PressSounds.Of((LootOptionSpot.None, "nothing"), (LootOptionSpot.Body, "the panel"), (LootOptionSpot.Bar, "the title bar"));

    public LootOptionView View { get; }
    public bool GradesOpen { get; private set; }
    /// <summary>It is as high as its lines need now.</summary>
    public Action Sized = static () => { };

    public LootOptionWindow(LootOptionView view)
    {
        View = view;
        // the original finds the middle before the lines are counted
        view.CentredSize = (Wide, Whole);
        view.Moved = () => { GradesOpen &= view.GradeCounts; Relay(PlacedMarks.All & ~PlacedMarks.Own); Sized(); };
        view.Back = Back;
    }

    public override double Width => Wide;
    public override double Height => Whole - (LootOptionView.Count - View.Shown.Count) * Step;
    /// <summary>The movie's title bar is most of the window, down to its buttons.</summary>
    public override double BarHeight => Height - 90;
    public override PressSounds Sounds => sounds;

    protected override void Lay(PlaceList into)
    {
        void Put(LootOptionSpot part, int index, double x, double y, double w, double h, bool off = false) => into.Add((int)part, index, x, y, w, h, 0, off, FingerHit.Target, true);
        into.Begin();
        for (int i = 0; i < View.Shown.Count; i++)
        {
            Put(LootOptionSpot.Kind, (int)View.Shown[i], KindX, KindY - KindUp + i * Step, View.Shown[i] == LootKind.Equip ? KindWide : Wide - 2 * KindX, KindHigh);
            if (View.Shown[i] == LootKind.Equip) Put(LootOptionSpot.Grade, 0, GradeX, GradeY, GradeWide, GradeHigh, !View.GradeCounts);
        }
        Put(LootOptionSpot.Accept, 0, OkX, Height - ButtonUp, ButtonWide, ButtonHigh);
        Put(LootOptionSpot.Cancel, 0, CancelX, Height - ButtonUp, ButtonWide, ButtonHigh);
        if (!GradesOpen) return;
        into.Above(false);
        for (int i = 0; i < LootOptionView.Grades; i++) Put(LootOptionSpot.GradeRow, i, GradeX + RowIn, RowsY + RowIn + i * RowStep, RowWide, RowHigh);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((LootOptionSpot)hit.Part)
        {
            case LootOptionSpot.Kind: View.Press((LootKind)hit.Index); break;
            case LootOptionSpot.Grade: Open(!GradesOpen); break;
            case LootOptionSpot.GradeRow: Open(false); View.PickGrade(hit.Index); break;
            case LootOptionSpot.Accept: View.Ok(); break;
            case LootOptionSpot.Cancel: CloseAsked?.Invoke(); break;
        }
    }

    void Open(bool open)
    {
        GradesOpen = open;
        Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }

    protected override bool CloseOver()
    {
        if (!GradesOpen) return false;
        Open(false);
        return true;
    }

    public override (int Part, int Index) PadFirst => GradesOpen ? ((int)LootOptionSpot.GradeRow, View.Grade) : ((int)LootOptionSpot.Accept, 0);
}
