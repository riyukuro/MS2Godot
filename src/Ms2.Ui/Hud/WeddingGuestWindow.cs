using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

public enum WeddingGuestSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Tab, All, Pick, Name, Find, Add }

/// <summary>
/// The guest list of the wedding invitation for a mouse, in the places of the original's: a page for the friends, one for the guild and one
/// where a name is written, each with a box to tick per guest. What it shows and reports is <see cref="WeddingGuestView"/>'s.
/// </summary>
public sealed class WeddingGuestWindow : PlacedWindow
{
    public const double W = 368, H = 597;
    public const double TabX = 13.5, TabY = 47, TabWidth = 72, TabHigh = 31;
    public const double PageX = 14, PageY = 83, ListX = PageX + 3, ListWidth = 313, PersonStep = 48, NameStep = 41;
    public const double PeopleY = PageY + 39, StrangersY = PageY + 135;
    public const int PeopleShown = 8, StrangersShown = 7;
    public const double BarX = PageX + 318, BarWide = 24, Arrow = 25, PeopleTrack = 336, StrangersTrack = 240;
    public const double BoxX = 26, BoxY = 15, BoxSize = 22, AllX = PageX + 8, AllY = PageY + 9;
    public const double NameX = PageX + 70, NameY = PageY + 54, NameWide = 204, NameHigh = 30;
    public const double FindX = PageX + 122, FindY = PageY + 95, FindWide = 100, FindHigh = 31;
    public const double AddX = 108, AddY = 550, AddWide = 156, AddHigh = 42;

    static readonly PressSounds sounds = PressSounds.Of(
        (WeddingGuestSpot.None, "nothing"), (WeddingGuestSpot.Body, "the panel"), (WeddingGuestSpot.Bar, "the title bar"), (WeddingGuestSpot.Track, "the bar's groove"),
        (WeddingGuestSpot.Name, "a text field"));

    public WeddingGuestView View { get; }
    /// <summary>The friends or the guild.</summary>
    public RowList People => Lists[0];
    /// <summary>Who was found by name.</summary>
    public RowList Strangers => Lists[1];
    RowList Shown => View.Tab == WeddingGuestView.Stranger ? Strangers : People;
    double Step => View.Tab == WeddingGuestView.Stranger ? NameStep : PersonStep;

    int turn = -1;
    object page = new();

    public WeddingGuestWindow(WeddingGuestView view) : base(2)
    {
        View = view;
        view.CentredSize = (372, 601.95);     // the movie counts the shade of its frame
        view.Moved = Moved;
        view.Back = Back;
        People.Place(ListX, PeopleY, ListWidth, PeopleShown * PersonStep);
        People.Bar.Place(BarX, PageY + 40, BarWide, Arrow, PeopleTrack);
        Strangers.Place(ListX, StrangersY, ListWidth, StrangersShown * NameStep);
        Strangers.Bar.Place(BarX, PageY + 136, BarWide, Arrow, StrangersTrack);
        foreach (var l in Lists) l.Bar.HalfThumb();
        Strangers.Hide();
    }

    public override double Width => W;
    public override double Height => H;
    public override PressSounds Sounds => sounds;
    public static PressSounds PartSounds => sounds;

    void Moved()
    {
        var list = Shown;
        bool fresh = turn != View.Turn;
        (list == People ? Strangers : People).Hide();
        list.SetRows(View.Rows.Count, Step);
        if (fresh)
        {
            (turn, page) = (View.Turn, new());
            list.Bar.MoveTo(0);
        }
        if (View.TakeRow() is var row and >= 0) list.Show(row, Step);
        Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        for (int i = 0; i < WeddingGuestView.Tabs; i++) into.Add((int)WeddingGuestSpot.Tab, i, TabX + i * TabWidth, TabY, TabWidth, TabHigh, i);
        if (View.Tab == WeddingGuestView.Stranger)
        {
            into.Add((int)WeddingGuestSpot.Name, 0, NameX, NameY, NameWide, NameHigh);
            into.Add((int)WeddingGuestSpot.Find, 0, FindX, FindY, FindWide, FindHigh, 0, View.Waits());
        }
        else into.Add((int)WeddingGuestSpot.All, 0, AllX, AllY, BoxSize, BoxSize);
        var list = Shown;
        into.Begin(list == People ? 0 : 1);
        for (int i = list.First; i < list.End; i++)
        {
            into.In(i);
            into.Add((int)WeddingGuestSpot.Pick, i, ListX + BoxX, list.YOf(i) + BoxY, BoxSize, BoxSize, View.Rows[i].Guest.CharacterId);
        }
        into.Begin();
        into.Add((int)WeddingGuestSpot.Add, 0, AddX, AddY, AddWide, AddHigh);
        into.Add((int)WeddingGuestSpot.Close, 0, 335, 10, 24, 24);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((WeddingGuestSpot)hit.Part)
        {
            case WeddingGuestSpot.Tab: View.PickTab(hit.Index); break;
            case WeddingGuestSpot.All: View.AllPicked(); break;
            case WeddingGuestSpot.Pick: View.PickRow(hit.Index); break;
            case WeddingGuestSpot.Find: View.Find(); break;
            case WeddingGuestSpot.Add: View.AddAsked(); break;
        }
    }

    protected override int FieldPart => (int)WeddingGuestSpot.Name;

    /// <summary>Escape leaves the name before it shuts the window.</summary>
    public override bool Back()
    {
        if (Typing == null) return base.Back();
        EndTyping();
        return true;
    }

    public override string PadWord(PlaceHit hit) => (WeddingGuestSpot)hit.Part == WeddingGuestSpot.Name ? null : "ok";
    public override (int Part, int Index) PadFirst => ((int)WeddingGuestSpot.Tab, View.Tab);
    public override object PadPage => page;
    public override bool HasTabs => true;
    public override bool StepTab(int by)
    {
        View.PickTab(((View.Tab + by) % WeddingGuestView.Tabs + WeddingGuestView.Tabs) % WeddingGuestView.Tabs);
        return true;
    }
}

/// <summary>The guest list drawn by the engine, on the stage of its movie.</summary>
public sealed class WeddingGuestWindowHost : PlacedWindowHost
{
    public readonly WeddingGuestWindow Window;

    public WeddingGuestWindowHost(WeddingGuestDialogController controller) : this(controller, new WeddingGuestWindow(new WeddingGuestView())) { }

    WeddingGuestWindowHost(WeddingGuestDialogController controller, WeddingGuestWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
    }

    protected override bool Fits => true;

    protected override void Built(AsMovieClip e)
    {
        base.Built(e);
        AddField(e, "m_input", WeddingGuestView.NameChars, WeddingGuestWindow.NameX + 5, WeddingGuestWindow.NameY + 4, WeddingGuestWindow.NameWide - 10, 22);
        Window.View.TakeLine(Window.Field);
    }
}
