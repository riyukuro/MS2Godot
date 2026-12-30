using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

public enum MasterySpot
{
    None, Body, Bar, Close, Up, Down, Thumb, Track,
    Tab, Sub, Before, After, PathItem, Take, Goal, Row, Slot, Grade, Need, Result, Thing, Link, Craft,
}

/// <summary>
/// The window of the masteries for a mouse, in the places of the original's: the tabs, the masteries of a tab, the rewards of its levels
/// or what runes are shown, the list and the chosen row's page. What it shows and reports is <see cref="MasteryView"/>'s.
/// </summary>
public sealed class MasteryWindow : PlacedWindow
{
    public const double W = 957, H = 827;
    public const double TabX = 15, TabY = 68, TabWidth = 188, TabHeight = 60, SubX = 14, SubY = 134, SubWidth = 174, SubHeight = 31;
    public const double PathX = 193, PathY = 151, PathWidth = 759, BeforeX = 198, AfterX = 911, PageArrowY = 280, PageArrow = 36;
    public const double ListX = 197, RowWidth = 300, RowHeight = 76, KindHeight = 57, BarX = 500, BarWide = 24, Arrow = 25;
    public const double PageX = 535, Slot = 60, SlotX = 18, SlotStep = 68, CraftX = 124, CraftWidth = 156, CraftHeight = 42;
    public const double ThingStep = 76, ThingStepY = 74, ThingWidth = 72, ThingHeight = 70, ThingsWidth = 380, ThingsHeight = 445, ThingBarX = 384;
    public const int InRow = 5, MostSlots = 5;
    public const double FilterX = 315, FilterStep = 100, FilterWidth = 100, FilterHeight = 36;
    public static readonly PathLook Way = new(114, 56, 5);

    static readonly PressSounds sounds = PressSounds.Of(
        (MasterySpot.None, "nothing"), (MasterySpot.Body, "the panel"), (MasterySpot.Bar, "the title bar"), (MasterySpot.Track, "the bar's groove"), (MasterySpot.Goal, "a word that only lights up"),
        (MasterySpot.PathItem, "an item's tooltip"), (MasterySpot.Need, "an item's tooltip"), (MasterySpot.Result, "an item's tooltip"), (MasterySpot.Thing, "an item's tooltip"));

    public MasteryView View { get; }

    public MasteryWindow(MasteryView view) : base(3)
    {
        View = view;
        view.CentredSize = (W, H);     // what shows: the movie counts what it hides too
        view.Moved = Moved;
        view.First = () => List.First;
        view.ScrollTo = row => { if (List.Bar.MoveTo((int)(row * RowHigh))) Relay(PlacedMarks.Scrolled | PlacedMarks.States); };
        Path.Place(PathX, PathY, PathWidth, PathLook.High);
    }

    public RowList Path => Lists[0];
    public RowList List => Lists[1];
    public RowList Things => Lists[2];
    public override double Width => W;
    public override double Height => H;
    public override PressSounds Sounds => sounds;

    public bool OnRunes => !View.HasPath;
    /// <summary>Where the list starts under the level path; the movie's scroll bar keeps this place on the rune tab as well.</summary>
    public const double PathListY = 379;
    public double ListY => OnRunes ? 293 : PathListY;
    public double ListHeight => OnRunes ? 532 : 456;
    public double PageY => OnRunes ? 296 : 382;
    double RowHigh => View.Rows is [{ Level: > 0 }, ..] ? KindHeight : RowHeight;

    int way = -1;
    void Moved(MasteryChange what)
    {
        if ((what & (MasteryChange.Tabs | MasteryChange.Path)) != 0)
        {
            if (!View.HasPath) Path.Hide();
            else
            {
                Way.SetRows(Path, View.Path);
                if (way != View.Ways && View.Path.Count > 0) { way = View.Ways; Way.ShowFrom(Path, View.Path.Here); }
            }
        }
        if ((what & (MasteryChange.Tabs | MasteryChange.Rows)) != 0)
        {
            double bar = ListHeight - 3;
            List.Place(ListX, ListY, RowWidth, ListHeight);
            List.Bar.Place(BarX, ListY, BarWide, Arrow, bar - 2 * Arrow);
            List.Bar.HalfThumb();
            List.SetRows(View.Rows.Count, RowHigh);
        }
        else if ((what & MasteryChange.Picked) != 0) List.MarkAll();
        if ((what & (MasteryChange.Tabs | MasteryChange.Page)) != 0)
        {
            if (View.Page is not { Kind: MasteryPageKind.Furniture } p) Things.Hide();
            else
            {
                Things.Place(PageX, PageY, ThingsWidth, ThingsHeight);
                Things.Bar.Place(PageX + ThingBarX, PageY - 1, BarWide, Arrow, ThingsHeight + 2 - 2 * Arrow);
                Things.Bar.HalfThumb();
                Things.SetRows((p.Things.Count + InRow - 1) / InRow, ThingStepY);
                if (shown != p.Id) Things.Bar.MoveTo(0);
            }
            shown = View.Page?.Id ?? 0;
        }
        Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }
    int shown;

    // ---- the links of the page, which stand where its text puts them

    IReadOnlyList<LinkBox> links = [];
    /// <summary>Said by whoever lays the page's text out.</summary>
    public void SetLinks(IReadOnlyList<LinkBox> now)
    {
        if (links.SequenceEqual(now)) return;
        links = now;
        Relay(PlacedMarks.States);
    }

    // ---- the places

    void Put(PlaceList into, MasterySpot part, int index, double x, double y, double w, double h, long thing = 0, bool off = false, bool pad = true, bool finger = true) =>
        into.Add((int)part, index, x, y, w, h, thing, off, finger ? FingerHit.Target : FingerHit.None, pad);

    public static double NeedY(MasteryPageKind kind) => kind == MasteryPageKind.Rune ? 128 : 122;
    public static double ResultY(MasteryPage p) => p.Kind switch { MasteryPageKind.Rune => p.OtherJob ? 395 : 426, MasteryPageKind.Craft => 340, _ => 334 };
    /// <summary>How far down the page a name of one line goes to stand next to the line under it, and how far that line goes up.</summary>
    public const double NameDown = 17, GainUp = 14.5;
    /// <summary>What <see cref="NameDown"/> is at a larger text size: the name grows up from its lower edge, not into the line under it.</summary>
    public static double NameDownAt(double height, double grown) => NameDown - (height - height / Math.Max(1, grown));
    public static double CraftY(MasteryPageKind kind) => kind == MasteryPageKind.Rune ? 492 : 406;
    /// <summary>Where the button of a kind of gear stands: weapons over armor, or all in one row.</summary>
    public (double X, double Y) SlotAt(int i) => !View.AllSlots ? (FilterX + i * FilterStep, 149)
        : i < MasteryView.Weapons ? (FilterX + i * FilterStep, 135) : (FilterX + (i - MasteryView.Weapons) * FilterStep, 167);
    public static (double X, double Y) GradeAt(int i) => (FilterX + i * FilterStep, 224);

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        for (int i = 0; i < MasteryView.Tabs; i++) if (View.HasTab(i)) Put(into, MasterySpot.Tab, i, TabX + i * TabWidth, TabY, TabWidth, TabHeight);
        Put(into, MasterySpot.Close, 0, 926, 16, 26, 27);
        into.Begin();
        for (int i = 0; i < View.Subs.Count; i++) Put(into, MasterySpot.Sub, i, SubX, SubY + i * SubHeight, SubWidth, SubHeight, View.Tab);
        if (View.HasPath)
        {
            Way.Lay(into, 0, Path, View.Path, (int)MasterySpot.PathItem, (int)MasterySpot.Take, (int)MasterySpot.Goal, View.CanClaim);
            into.Begin();
            Put(into, MasterySpot.Before, 0, BeforeX, PageArrowY, PageArrow, PageArrow, off: Path.Bar.First <= 0);
            Put(into, MasterySpot.After, 0, AfterX, PageArrowY, PageArrow, PageArrow, off: Path.Bar.First >= Path.Bar.Last);
        }
        else
        {
            into.Begin();
            for (int i = 0; i < View.SlotCount; i++) { var (x, y) = SlotAt(i); Put(into, MasterySpot.Slot, i, x, y, FilterWidth, FilterHeight); }
            for (int i = 0; i < MasteryView.Grades; i++) if (View.HasGrade(i)) { var (x, y) = GradeAt(i); Put(into, MasterySpot.Grade, i, x, y, FilterWidth, FilterHeight); }
        }
        into.Begin(1);
        for (int row = List.First; row < List.End; row++)
        {
            into.In(row);
            Put(into, MasterySpot.Row, row, ListX, List.YOf(row), RowWidth, RowHigh, View.Rows[row].Id);
        }
        LayPage(into);
    }

    void LayPage(PlaceList into)
    {
        if (View.Page is not { } p) return;
        if (p.Kind == MasteryPageKind.Furniture)
        {
            into.Begin(2);
            for (int i = Things.First * InRow; i < Math.Min(Things.End * InRow, p.Things.Count); i++)
            {
                into.In(i / InRow);
                Put(into, MasterySpot.Thing, i, PageX + i % InRow * ThingStep, Things.YOf(i / InRow), ThingWidth, ThingHeight, p.Things[i].Id);
            }
            return;
        }
        into.Begin();
        for (int i = 0; i < links.Count; i++) Put(into, MasterySpot.Link, i, links[i].X, links[i].Y, links[i].Width, links[i].Height, p.Id);
        for (int i = 0; i < Math.Min(p.Needs.Count, MostSlots); i++) Put(into, MasterySpot.Need, i, PageX + SlotX + i * SlotStep, PageY + NeedY(p.Kind), Slot, Slot, p.Id);
        for (int i = 0; i < Math.Min(p.Results.Count, MostSlots); i++) Put(into, MasterySpot.Result, i, PageX + SlotX + i * SlotStep, PageY + ResultY(p), Slot, Slot, p.Id);
        if (View.Crafts) Put(into, MasterySpot.Craft, 0, PageX + CraftX, PageY + CraftY(p.Kind), CraftWidth, CraftHeight, p.Id, !p.CanCraft);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((MasterySpot)hit.Part)
        {
            case MasterySpot.Tab: View.PickTab(hit.Index); break;
            case MasterySpot.Sub: View.PickSub(hit.Index); break;
            case MasterySpot.Before: Step(-1); break;
            case MasterySpot.After: Step(1); break;
            case MasterySpot.Take: View.PickReward(hit.Index); break;
            case MasterySpot.Row: View.PickRow(hit.Index); break;
            case MasterySpot.Slot: View.PickSlot(hit.Index); break;
            case MasterySpot.Grade: View.PickGrade(hit.Index); break;
            case MasterySpot.Link when hit.Index < links.Count: View.Follow(links[hit.Index].Address); break;
            case MasterySpot.Craft: View.PickCraft(); break;
        }
    }

    /// <summary>The way goes on by one reward.</summary>
    void Step(int by)
    {
        if (Path.Bar.MoveTo(Path.Bar.First + by * Path.Bar.Unit)) Relay(PlacedMarks.Scrolled | PlacedMarks.States);
    }

    // ---- the pad

    public override string PadWord(PlaceHit hit) => (MasterySpot)hit.Part switch
    {
        MasterySpot.Take => "$s_achieve_reward_accept",
        MasterySpot.Craft => OnRunes ? "$s_mastery_dialog_craft_magic_scroll" : "$s_mastery_dialog_craft",
        MasterySpot.PathItem or MasterySpot.Goal or MasterySpot.Need or MasterySpot.Result or MasterySpot.Thing => null,
        _ => "ok",
    };
    public override (int Part, int Index) PadFirst => View.Rows.Count > 0 ? ((int)MasterySpot.Row, Math.Max(View.Row, 0)) : ((int)MasterySpot.Tab, View.Tab);
    public override object PadPage => pages[View.Tab * 8 + View.Sub];
    static readonly object[] pages = [.. Enumerable.Range(0, MasteryView.Tabs * 8).Select(static i => new object())];
    public override bool HasTabs => true;
    public override bool StepTab(int by)
    {
        for (int i = 1, at = View.Tab; i < MasteryView.Tabs; i++)
        {
            at = (at + by + MasteryView.Tabs) % MasteryView.Tabs;
            if (!View.HasTab(at)) continue;
            View.PickTab(at);
            return true;
        }
        return false;
    }
    public override bool HasCategories => View.Subs.Count > 1;
    public override bool StepCategory(int by)
    {
        if (!HasCategories) return false;
        View.PickSub((View.Sub + by + View.Subs.Count) % View.Subs.Count);
        return true;
    }
}
