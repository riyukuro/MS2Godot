using Ms2.Net.Extended;
using Ms2.Ui.Hud;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Extended;

public enum DamageCountSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Page, Member, Topic, Figure, Left, Right, Theme, BossOnly, Reset }

/// <summary>
/// The window beside the damage meters of an extended server for a mouse, on two pages: a member's breakdown, the members left and the
/// lines right; and the columns the meter shows, all figures left and the chosen ones in their order right. What it shows and what a press
/// does is <see cref="DamageCountView"/>'s.
/// </summary>
public sealed class DamageCountWindow : PlacedWindow
{
    public const double W = 640, H = 480, Edge = 21, FieldX = 7, FieldY = 39.1, FieldWidth = W - 2 * FieldX, FieldHeight = H - 96;
    public const double CloseX = W - 35, CloseY = 6, TabY = 48, TabWidth = 149, TabHeight = 32, Top = 90;
    /// <summary>The members, as many as a party has.</summary>
    public const double MemberWidth = 170, MemberHeight = 26, MemberStep = 32;
    public const int MostMembers = 10;
    /// <summary>What is counted, two by two, the sum under it, and the lines.</summary>
    public const double RightX = 203, RightWidth = W - Edge - RightX, TopicStep = 26, SumY = Top + 2 * TopicStep + 4, SumHeight = 20, BarWidth = 24, BarArrow = 25,
        ListY = SumY + SumHeight + 4, RowHeight = 30, ListHeight = 8 * RowHeight, ListWidth = RightWidth - BarWidth - 4;
    public const double FigureWidth = 190, FigureStep = 31, ThemeY = Top + 7 * FigureStep + 30, ChosenX = 420, ChosenWidth = W - Edge - ChosenX, ChosenY = Top + 48, ChosenStep = 34, ArrowSize = 24;
    public const double FootY = H - 51, ButtonWidth = 106, ButtonHeight = 42;

    static readonly PressSounds sounds = PressSounds.Of((DamageCountSpot.None, "nothing"), (DamageCountSpot.Body, "the panel"), (DamageCountSpot.Bar, "the title bar"));

    public DamageCountView View { get; }
    public RowList List => Lists[0];

    public DamageCountWindow(DamageCountView view) : base(1)
    {
        View = view;
        view.CentredSize = (W, H);
        view.Moved = Moved;
        view.Back = Back;
        List.Place(RightX, ListY, ListWidth, ListHeight);
        List.Bar.Place(W - Edge - BarWidth, ListY, BarWidth, BarArrow, ListHeight - 2 * BarArrow);
        List.Bar.MinThumb = 20;
    }

    public override double Width => W;
    public override double Height => H;
    public override double BarHeight => FieldY;
    public override PressSounds Sounds => sounds;

    int opened = -1;
    void Moved(DamageCountMarks what)
    {
        if (View.OnColumns) List.Hide();
        else
        {
            List.SetRows(View.Lines.Count, RowHeight);
            List.MarkAll();
        }
        if (opened != View.Opened) List.Bar.MoveTo(0);
        opened = View.Opened;
        Relay(PlacedMarks.All);
    }

    protected override void Lay(PlaceList into)
    {
        void Put(DamageCountSpot part, int index, double x, double y, double w, double h, long thing = 0, bool off = false) => into.Add((int)part, index, x, y, w, h, thing, off, FingerHit.Target);
        into.Begin();
        for (int i = 0; i < 2; i++) Put(DamageCountSpot.Page, i, Edge + i * TabWidth, TabY, TabWidth, TabHeight);
        if (View.OnColumns) LayColumns(); else LayBreakdown();
        Put(DamageCountSpot.BossOnly, 0, Edge, FootY + 6, 300, FigureStep);
        Put(DamageCountSpot.Reset, 0, W - Edge - ButtonWidth, FootY, ButtonWidth, ButtonHeight);
        Put(DamageCountSpot.Close, 0, CloseX, CloseY, 26, 27);

        void LayBreakdown()
        {
            for (int i = 0; i < Math.Min(MostMembers, View.Members.Count); i++) Put(DamageCountSpot.Member, i, Edge, Top + i * MemberStep, MemberWidth, MemberHeight, View.Members[i].Id);
            for (int i = 0; i < DamageCountView.Topics.Count; i++)
                Put(DamageCountSpot.Topic, i, RightX + i % 2 * (RightWidth / 2), Top + i / 2 * TopicStep, RightWidth / 2, TopicStep);
        }

        void LayColumns()
        {
            var figures = View.Figures;
            for (int i = 0; i < figures.Count; i++)
                Put(DamageCountSpot.Figure, (int)figures[i], Edge + i % 2 * FigureWidth, Top + i / 2 * FigureStep, FigureWidth, FigureStep, off: !View.CanSwitch(figures[i]));
            for (int i = 0; i < 2; i++) Put(DamageCountSpot.Theme, i, Edge + i * FigureWidth, ThemeY, FigureWidth, TopicStep);
            var columns = View.Side.Columns;
            for (int i = 0; i < columns.Count; i++)
            {
                double y = ChosenY + i * ChosenStep + (ChosenStep - ArrowSize) / 2 - 4;     // the sign stands low in its picture
                Put(DamageCountSpot.Left, i, W - Edge - 2 * ArrowSize - 4, y, ArrowSize, ArrowSize, (long)columns[i], i == 0);
                Put(DamageCountSpot.Right, i, W - Edge - ArrowSize, y, ArrowSize, ArrowSize, (long)columns[i], i == columns.Count - 1);
            }
        }
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((DamageCountSpot)hit.Part)
        {
            case DamageCountSpot.Page: View.PickPage(hit.Index == 1); break;
            case DamageCountSpot.Member: View.PickMember(View.Members[hit.Index].Id); break;
            case DamageCountSpot.Topic: View.PickTopic(DamageCountView.Topics[hit.Index]); break;
            case DamageCountSpot.Figure: View.Switch((SnapshotFigure)hit.Index); break;
            case DamageCountSpot.Left: View.Shift(View.Side.Columns[hit.Index], -1); break;
            case DamageCountSpot.Right: View.Shift(View.Side.Columns[hit.Index], 1); break;
            case DamageCountSpot.Theme: View.PickTheme((SnapshotTheme)hit.Index); break;
            case DamageCountSpot.BossOnly: View.SwitchBossOnly(); break;
            case DamageCountSpot.Reset: View.ResetAsked(); break;
        }
    }

    // ---- the pad

    public override (int Part, int Index) PadFirst => View.OnColumns ? ((int)DamageCountSpot.Figure, (int)SnapshotFigure.Damage) : ((int)DamageCountSpot.Topic, (int)View.Topic);
    static readonly object breakdown = new(), columns = new();
    public override object PadPage => View.OnColumns ? columns : breakdown;
    public override bool HasTabs => true;
    public override bool StepTab(int by) { View.PickPage(!View.OnColumns); return true; }
}
