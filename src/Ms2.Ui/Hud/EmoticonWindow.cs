using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

public enum EmoticonSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Emoticon, Tab }

/// <summary>The window of the chat's emoticons for a mouse, in the places of the original's: the tabs at its left edge and the emoticons of
/// the open one beside them.</summary>
public sealed class EmoticonWindow : PlacedWindow
{
    public const int Columns = 4;
    public const double Wide = 440, High = 390, GridX = 101.85, GridY = 72.3, Step = 75, StepY = 73, Tile = 67, GridHeight = 292, TabX = 13.35, TabY = 68.3, TabStep = 50, TabWide = 67, TabsHigh = 300,
        TabBarX = 83, TabBarY = 68, TabBarWide = 8, BarX = 412, BarY = 68, BarHigh = 305.01, EmptyX = 111, EmptyY = 110;
    const int GridList = 0, TabList = 1;

    static readonly PressSounds sounds = PressSounds.Of(
        (EmoticonSpot.None, "nothing"), (EmoticonSpot.Body, "the panel"), (EmoticonSpot.Bar, "the title bar"), (EmoticonSpot.Track, "the bar itself"));

    public EmoticonView View { get; }
    public RowList Grid => Lists[GridList];
    public RowList Tabs => Lists[TabList];

    public EmoticonWindow(EmoticonView view) : base(2)
    {
        View = view;
        Grid.Place(GridX, GridY, Step * Columns, GridHeight);
        Grid.Bar.Place(BarX, BarY, EmoteWindow.BarWide, EmoteWindow.Arrow, BarHigh - 2 * EmoteWindow.Arrow);
        Tabs.Place(TabX, TabY, TabWide, TabsHigh);
        Tabs.Bar.Place(TabBarX, TabBarY, TabBarWide, 0, TabsHigh);
        view.CentredSize = (Wide, High + EmoteWindow.OverTitle);
        view.AtLeft = true;
        view.Moved = tabs => { Fill(tabs); Relay(PlacedMarks.All & ~PlacedMarks.Own); };
        Fill(true);
    }

    public override double Width => Wide;
    public override double Height => High;
    public override PressSounds Sounds => sounds;

    /// <summary>A press on an emoticon whose pack has run out does nothing, and is not heard either.</summary>
    public override string PressSound(double x, double y) => On(HitTest(x, y)) is { Enabled: false } ? null : base.PressSound(x, y);

    void Fill(bool tabs)
    {
        if (tabs)
        {
            Tabs.SetRows(View.Tabs.Count, TabStep);
            return;
        }
        if (View.Tab != shown) Grid.Bar.MoveTo(0);
        shown = View.Tab;
        Grid.SetRows((View.Emoticons.Count + Columns - 1) / Columns, StepY);
        Tabs.MarkAll();
    }
    int shown;

    protected override void Lay(PlaceList into)
    {
        into.Begin(TabList);
        for (int i = Tabs.First; i < Tabs.End; i++) { into.In(i); into.Add((int)EmoticonSpot.Tab, i, TabX, Tabs.YOf(i), TabWide, TabStep, View.Tabs[i].Id, false, FingerHit.Target, true); }
        into.Begin(GridList);
        for (int row = Grid.First; row < Grid.End; row++)
        {
            into.In(row);
            for (int c = 0, i = row * Columns; c < Columns && i < View.Emoticons.Count; c++, i++)
                into.Add((int)EmoticonSpot.Emoticon, i, GridX + c * Step, Grid.YOf(row), Tile, Tile, View.Emoticons[i].Id, false, FingerHit.Target, true);
        }
        into.Begin();
        into.Add((int)EmoticonSpot.Close, 0, 413, 16, 26, 27, 0, false, FingerHit.Target, true);
    }

    /// <summary>The open tab has no emoticon.</summary>
    public bool Empty => View.Emoticons.Count == 0;
    public Emoticon? On(PlaceHit hit) => (EmoticonSpot)hit.Part == EmoticonSpot.Emoticon && hit.Index < View.Emoticons.Count ? View.Emoticons[hit.Index] : null;

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((EmoticonSpot)hit.Part)
        {
            case EmoticonSpot.Emoticon: if (On(hit) is { } e) View.Pick(e); break;
            case EmoticonSpot.Tab: if (hit.Index < View.Tabs.Count) View.PickTab(View.Tabs[hit.Index].Id); break;
        }
    }

    // ---- the pad

    public override string PadWord(PlaceHit hit) => (EmoticonSpot)hit.Part == EmoticonSpot.Emoticon ? "$s_ms2godot_bag_use" : "ok";
    public override (int Part, int Index) PadFirst => View.Emoticons.Count > 0 ? ((int)EmoticonSpot.Emoticon, Grid.First * Columns) : ((int)EmoticonSpot.Tab, 0);
    public override bool HasTabs => View.Tabs.Count > 1;
    public override bool StepTab(int by)
    {
        int next = Math.Clamp(View.TabIndex + by, 0, View.Tabs.Count - 1);
        if (next == View.TabIndex) return false;
        View.PickTab(View.Tabs[next].Id);
        Tabs.Show(next, TabStep);
        Relay(PlacedMarks.All & ~PlacedMarks.Own);
        return true;
    }
}
