using Ms2.Net.Extended;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Extended;

public enum WantedSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Act, Item, Back, On }

/// <summary>
/// The wanted board for a mouse: four notices side by side, each a poster whose parts stand at the same heights, and under them how many are
/// held, which of them show and when new ones come. The wheel, the two arrows and a finger go along the notices. What it shows and what a
/// press does is <see cref="WantedBoardView"/>'s.
/// </summary>
public sealed class WantedBoardWindow : PlacedWindow
{
    public const double W = 816, H = 720;
    /// <summary>The board the notices hang on.</summary>
    public const double BoardX = 10, BoardY = 60, BoardWidth = 796, BoardHeight = 586;
    /// <summary>How many notices show at once, and from one to the next.</summary>
    public const int Page = 4;
    public const double Step = 190, ListX = (W - Page * Step) / 2, ListY = 74, ListHeight = 558;
    /// <summary>A poster in its step, and its parts from the step's corner.</summary>
    public const double PosterX = 6, PosterWidth = Step - 2 * PosterX, SlotSize = 60, SlotY = 384, SlotGap = 10, ActWidth = 150, ActHeight = 38, ActY = 508;
    public const double FootY = 654, ArrowSize = 24, OnX = 782, BackX = 658;
    public const double CloseX = 779, CloseY = 16;

    static readonly PressSounds sounds = PressSounds.Of(
        (WantedSpot.None, "nothing"), (WantedSpot.Body, "the panel"), (WantedSpot.Bar, "the title bar"), (WantedSpot.Up, "the list has no bar"), (WantedSpot.Down, "the list has no bar"),
        (WantedSpot.Thumb, "the list has no bar"), (WantedSpot.Track, "the list has no bar"), (WantedSpot.Item, "an item's tooltip"));

    /// <summary>The times that run are to be written again.</summary>
    public const PlacedMarks Clock = PlacedMarks.Own;

    public WantedBoardView View { get; }

    public WantedBoardWindow(WantedBoardView view) : base(1)
    {
        View = view;
        view.CentredSize = (W, H);
        view.Moved = Moved;
        List.Sideways = true;
        List.Place(ListX, ListY, Page * Step, ListHeight);
    }

    public RowList List => Lists[0];
    public override double Width => W;
    public override double Height => H;
    public override PressSounds Sounds => sounds;

    int opened = -1;
    void Moved(WantedMarks what)
    {
        if ((what & WantedMarks.Cards) != 0)
        {
            List.SetRows(View.Cards.Count, Step);
            if (opened != View.Opened) { List.Bar.MoveTo(0); page = new(); }
            opened = View.Opened;
        }
        if ((what & (WantedMarks.Cards | WantedMarks.Waiting)) != 0) { List.MarkAll(); Relay(PlacedMarks.All); return; }
        // a second went by: the notices with a field boss that comes, and the foot
        for (int i = List.First; i < List.End; i++) if (View.Cards[i].Notice.BossSpawnSeconds > 0) { List.Mark(i); Mark(PlacedMarks.Scrolled); }
        Mark(Clock);
    }

    /// <summary>The first notice that shows, as far as the list is moved by whole ones.</summary>
    public int FirstShown => Math.Clamp((int)Math.Round(List.Bar.First / Step), 0, Math.Max(0, View.Cards.Count - 1));
    public int LastShown => Math.Min(View.Cards.Count, FirstShown + Page) - 1;
    public string RangeText => View.Cards.Count == 0 ? "" : View.Say("$s_wanted_board_range", FirstShown + 1, LastShown + 1, View.Cards.Count);

    /// <summary>Where a poster's item slots begin, in its step: they stand in its middle.</summary>
    public static double SlotX(int i, int count) => (Step - count * SlotSize - (count - 1) * SlotGap) / 2 + i * (SlotSize + SlotGap);

    void Put(PlaceList into, WantedSpot part, int index, double x, double y, double w, double h, long thing = 0, bool off = false) => into.Add((int)part, index, x, y, w, h, thing, off);
    /// <summary>The number of an item's place: its notice and which of the notice's it is.</summary>
    public static (int Card, int Item) ItemAt(int index) => (index / WantedBoardDialogController.ItemsOnCard, index % WantedBoardDialogController.ItemsOnCard);

    protected override void Lay(PlaceList into)
    {
        into.Begin(0);
        for (int row = List.First; row < List.End; row++)
        {
            into.In(row);
            var c = View.Cards[row];
            double x = List.XOf(row);
            for (int i = 0; i < c.Items.Count; i++)
                Put(into, WantedSpot.Item, row * WantedBoardDialogController.ItemsOnCard + i, x + SlotX(i, c.Items.Count), ListY + SlotY, SlotSize, SlotSize, c.Quest);
            // the place's thing is the notice and its state: a press that began on Start is none on Claim
            if (View.ActKey(c) != null) Put(into, WantedSpot.Act, row, x + (Step - ActWidth) / 2, ListY + ActY, ActWidth, ActHeight, (long)c.Quest << 2 | (long)c.State, !View.CanAct(c));
        }
        into.Begin();
        if (View.Cards.Count > Page)
        {
            Put(into, WantedSpot.Back, 0, BackX, FootY, ArrowSize, ArrowSize, off: List.Bar.First <= 0);
            Put(into, WantedSpot.On, 0, OnX, FootY, ArrowSize, ArrowSize, off: List.Bar.First >= List.Bar.Last);
        }
        Put(into, WantedSpot.Close, 0, CloseX, CloseY, 26, 27);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((WantedSpot)hit.Part)
        {
            case WantedSpot.Act: View.Act(View.Cards[hit.Index].Quest); break;
            case WantedSpot.Back: Go(-1); break;
            case WantedSpot.On: Go(1); break;
        }
    }

    /// <summary>Goes on by so many notices; false at the end.</summary>
    bool Go(int by)
    {
        int before = List.Bar.First;
        List.Bar.MoveTo((int)((FirstShown + by) * Step));
        return List.Bar.First != before;
    }

    // ---- the pad

    public override string PadWord(PlaceHit hit) => (WantedSpot)hit.Part switch
    {
        WantedSpot.Act => hit.Index < View.Cards.Count ? View.ActKey(View.Cards[hit.Index]) : null,
        WantedSpot.Item => null,
        _ => "ok",
    };
    public override (int Part, int Index) PadFirst => ((int)WantedSpot.Act, List.First);
    object page = new();
    public override object PadPage => page;
    public override bool HasTabs => View.Cards.Count > Page;
    public override bool StepTab(int by) => Go(by * Page);
}
