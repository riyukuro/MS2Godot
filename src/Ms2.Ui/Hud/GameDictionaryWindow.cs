namespace Ms2.Ui.Hud;

public enum DictionarySpot
{
    None, Body, Bar, Close, Up, Down, Thumb, Track,
    Tab, Search, Magnifier, Row, Link,
}

/// <summary>
/// The dictionary's window for a mouse, in the places of the original's: the tabs, the search and the entries left, what is known of the
/// chosen one right. What it shows and reports is <see cref="GameDictionaryView"/>'s.
/// </summary>
public sealed class GameDictionaryWindow : PlacedWindow
{
    public const double W = 732, H = 677.95;
    public const double TabX = 10, TabY = 50.5, TabStep = 91, TabWidth = 90, TabHeight = 32;
    public const double SearchX = 14, SearchY = 84, SearchWidth = 280, SearchHeight = 30, TextX = 5, TextY = 3.4, GoX = 267, GoY = 87, GoWidth = 24, GoHeight = 25;
    public const double ListX = 14, ListY = 117, ListWidth = 280, ListHeight = 546, RowWidth = 256, RowHigh = 30, RowStep = 30, Rows = 18, BarX = 270, BarWide = 24, Arrow = 25;
    /// <summary>The details: their place, and how much of it their text uses.</summary>
    public const double PageX = 301, PageY = 84, PageWidth = 380, PageHeight = 579, PageBarX = PageX + 392;

    static readonly PressSounds sounds = PressSounds.Of(
        (DictionarySpot.None, "nothing"), (DictionarySpot.Body, "the panel"), (DictionarySpot.Bar, "the title bar"), (DictionarySpot.Track, "the bar's groove"),
        (DictionarySpot.Search, "a text field"));

    public GameDictionaryView View { get; }

    public GameDictionaryWindow(GameDictionaryView view) : base(2)
    {
        View = view;
        view.CentredSize = (W, H);
        view.Moved = Moved;
        List.Place(ListX, ListY, RowWidth, Rows * RowStep);
        List.Bar.Place(BarX, ListY, BarWide, Arrow, ListHeight - 2 * Arrow);
        Page.Place(PageX, PageY, PageWidth, PageHeight);
        Page.Bar.Place(PageBarX, PageY, BarWide, Arrow, PageHeight - 2 * Arrow);
        List.Bar.HalfThumb();
        Page.Bar.HalfThumb();
    }

    public RowList List => Lists[0];
    /// <summary>The details are one row as high as they are.</summary>
    public RowList Page => Lists[1];
    public override double Width => W;
    public override double Height => H;
    public override double BarHeight => 44;
    public override PressSounds Sounds => sounds;

    int filled = -1;
    void Moved(DictionaryChange what)
    {
        if ((what & DictionaryChange.List) != 0)
        {
            if (filled != View.Filled) { (filled, lists) = (View.Filled, new()); List.SetRows(View.Rows.Count, RowStep); List.Bar.MoveTo(0); }
            else if (View.Row >= 0) List.Show(View.Row, RowStep);
        }
        if ((what & DictionaryChange.Detail) != 0) { links = []; Page.SetRows(View.Detail == null ? 0 : 1, PageHeight); Page.Bar.MoveTo(0); }
        Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }

    // ---- how high the details are and where their links stand is known once they are laid out

    IReadOnlyList<LinkBox> links = [];
    public IReadOnlyList<LinkBox> Links => links;
    public void SetPage(double height, IReadOnlyList<LinkBox> now)
    {
        if (Page.Count > 0 && Page.Top(1) != height)
        {
            int at = Page.Bar.First;
            Page.SetRows(1, height);
            Page.Bar.MoveTo(at);
        }
        else if (links.SequenceEqual(now)) return;
        links = now;
        Relay(PlacedMarks.States);
    }

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        for (int i = 0; i < GameDictionaryView.Tabs; i++) into.Add((int)DictionarySpot.Tab, i, TabX + i * TabStep, TabY, TabWidth, TabHeight);
        into.Begin();
        into.Add((int)DictionarySpot.Search, 0, SearchX, SearchY, SearchWidth, SearchHeight);
        into.Add((int)DictionarySpot.Magnifier, 0, GoX, GoY, GoWidth, GoHeight);
        into.Begin(0);
        for (int i = List.First; i < List.End; i++)
        {
            into.In(i);
            into.Add((int)DictionarySpot.Row, i, ListX, List.YOf(i), RowWidth, RowHigh, ((long)View.Rows[i].Type << 32) + View.Rows[i].Id);
        }
        into.Begin(1);
        into.In(0);
        for (int i = 0; i < links.Count; i++) into.Add((int)DictionarySpot.Link, i, PageX + links[i].X, Page.YOf(0) + links[i].Y, links[i].Width, links[i].Height, View.Detail?.Entry.Id ?? 0);
        into.Begin();
        into.Add((int)DictionarySpot.Close, 0, 695, 10, 26, 27);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((DictionarySpot)hit.Part)
        {
            case DictionarySpot.Tab: View.PickTab(hit.Index); break;
            case DictionarySpot.Magnifier: View.PickSearch(); break;
            case DictionarySpot.Row: View.PickRow(hit.Index); break;
            case DictionarySpot.Link when hit.Index < links.Count: View.Follow(links[hit.Index].Address); break;
        }
    }

    protected override int FieldPart => (int)DictionarySpot.Search;
    protected override double FieldX => SearchX + TextX;

    public override (int Part, int Index) PadFirst => ((int)DictionarySpot.Row, Math.Max(View.Row, List.First));
    object lists = new();
    /// <summary>Every new list begins at its own entry.</summary>
    public override object PadPage => lists;
    public override bool HasTabs => true;
    public override bool StepTab(int by) { View.PickTab((View.Tab + by + GameDictionaryView.Tabs) % GameDictionaryView.Tabs); return true; }
}
