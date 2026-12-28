using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

public enum SkillSetSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Tab, Add, Key, All, Reset, Skill, Rename, Remove }

/// <summary>The sets of skills for a mouse, in the places of the original's. The right button on a set's tab renames or removes it.</summary>
public sealed class SkillSetWindow : PlacedWindow
{
    public const int Columns = 5;
    public const double Wide = 422, High = 443, ListX = 15, ListY = 124, ListWide = 365, ListHigh = 226, Cell = 72, Step = 72, StepY = 75, BarX = 379, BarY = 127, BarHigh = 221,
        TabX = 10, TabY = 50, TabStep = 121, TabWide = 120, TabHigh = 32, AddWide = 72, KeyX = 131, KeyWide = 92, KeyHigh = 30, AllX = 227, ResetX = 319, ButtonY = 85, ButtonWide = 88, ButtonHigh = 31,
        MenuY = 82, MenuWide = 140, RowIn = 4, RowStep = 28, RowWide = MenuWide - 2 * RowIn, RowHigh = 26;

    static readonly PressSounds sounds = PressSounds.Of(
        (SkillSetSpot.None, "nothing"), (SkillSetSpot.Body, "the panel"), (SkillSetSpot.Bar, "the title bar"), (SkillSetSpot.Track, "the bar itself"), (SkillSetSpot.Key, "a text field"));

    public SkillSetView View { get; }
    public RowList List => Lists[0];
    /// <summary>The tab whose choices are open, -1 for none.</summary>
    public int Menu { get; private set; } = -1;
    public static int MenuRows(int tab) => SkillSetView.CanRemove(tab) ? 2 : 1;

    public SkillSetWindow(SkillSetView view) : base(1)
    {
        View = view;
        List.Place(ListX, ListY, ListWide, ListHigh);
        List.Bar.Place(BarX, BarY, EmoteWindow.BarWide, EmoteWindow.Arrow, BarHigh - 2 * EmoteWindow.Arrow);
        view.CentredSize = (Wide, 442.9);       // as high as the movie says it is
        view.Moved = skills =>
        {
            if (Menu >= view.Tabs.Count) Menu = -1;
            if (skills)
            {
                if (view.Current != shown) List.Bar.MoveTo(0);
                shown = view.Current;
                Fill();
            }
            List.MarkAll();
            Relay(PlacedMarks.All & ~PlacedMarks.Own);
        };
        view.Back = Back;
        Fill();
    }
    string shown;
    /// <summary>The original's list that is full to its last place stands with its last row at the edge: measured on the running movie,
    /// where only the global version's knight has as many.</summary>
    const int Full = 15, FullLower = 4;
    void Fill()
    {
        List.Place(ListX, ListY + (View.Skills.Count == Full ? FullLower : 0), ListWide, ListHigh);
        List.SetRows((View.Skills.Count + Columns - 1) / Columns, StepY);
    }

    public override double Width => Wide;
    public override double Height => High;
    public override double BarHeight => 47;
    public override PressSounds Sounds => sounds;
    public static double XOfTab(int tab) => TabX + tab * TabStep;

    protected override bool KeepsItsTooltip(int part) => (SkillSetSpot)part == SkillSetSpot.Skill;

    protected override void Lay(PlaceList into)
    {
        void Put(SkillSetSpot part, int index, double x, double y, double w, double h) => into.Add((int)part, index, x, y, w, h, 0, false, FingerHit.Target, true);
        into.Begin();
        for (int i = 0; i < View.Tabs.Count; i++) Put(SkillSetSpot.Tab, i, XOfTab(i), TabY, TabWide, TabHigh);
        if (View.CanAdd) Put(SkillSetSpot.Add, 0, XOfTab(View.Tabs.Count), TabY, AddWide, TabHigh);
        Put(SkillSetSpot.Key, 0, KeyX, ButtonY, KeyWide, KeyHigh);
        Put(SkillSetSpot.All, 0, AllX, ButtonY, ButtonWide, ButtonHigh);
        Put(SkillSetSpot.Reset, 0, ResetX, ButtonY, ButtonWide, ButtonHigh);
        into.Begin(0);
        for (int row = List.First; row < List.End; row++)
        {
            into.In(row);
            for (int c = 0, i = row * Columns; c < Columns && i < View.Skills.Count; c++, i++)
                into.Add((int)SkillSetSpot.Skill, i, ListX + c * Step, List.YOf(row), Cell, Cell, View.Skills[i].Id, false, FingerHit.Target, true);
        }
        into.Begin();
        Put(SkillSetSpot.Close, 0, 385, 10, 26, 27);
        if (Menu < 0) return;
        into.Above(false);
        for (int i = 0; i < MenuRows(Menu); i++) Put(SkillSetSpot.Rename + i, 0, XOfTab(Menu) + RowIn, MenuY + RowIn + i * RowStep, RowWide, RowHigh);
    }

    // the key field takes the next key from its press until the next press on anything else
    protected override void PressBegins(PlaceHit on)
    {
        if ((SkillSetSpot)on.Part == SkillSetSpot.Key) View.AskKey(); else View.LeaveKey();
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        int tab = Menu;
        switch ((SkillSetSpot)hit.Part)
        {
            case SkillSetSpot.Tab: View.PickTab(hit.Index); break;
            case SkillSetSpot.Add: View.Add(); break;
            case SkillSetSpot.All: View.All(); break;
            case SkillSetSpot.Reset: View.Reset(); break;
            case SkillSetSpot.Skill: View.Tick(hit.Index); break;
            case SkillSetSpot.Rename: Open(-1); View.Rename(tab); break;
            case SkillSetSpot.Remove: Open(-1); View.Remove(tab); break;
        }
    }

    public override bool HasRightClick(PlaceHit hit) => (SkillSetSpot)hit.Part == SkillSetSpot.Tab;
    /// <summary>The right button chooses the tab as the left one does, and what can be done with it opens under it.</summary>
    protected override void RightClick(PlaceHit hit, double x, double y)
    {
        View.PickTab(hit.Index);
        Open(hit.Index);
    }

    void Open(int tab)
    {
        Menu = tab;
        Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }

    protected override bool CloseOver()
    {
        if (Menu < 0) return false;
        Open(-1);
        return true;
    }

    // ---- the pad

    public override (int Part, int Index) PadFirst => Menu >= 0 ? ((int)SkillSetSpot.Rename, 0) : View.Skills.Count > 0 ? ((int)SkillSetSpot.Skill, List.First * Columns) : ((int)SkillSetSpot.Tab, 0);
    public override bool HasTabs => View.Tabs.Count > 1;
    public override bool StepTab(int by)
    {
        int next = Math.Clamp(View.CurrentIndex + by, 0, View.Tabs.Count - 1);
        if (next == View.CurrentIndex) return false;
        View.PickTab(next);
        return true;
    }
}
