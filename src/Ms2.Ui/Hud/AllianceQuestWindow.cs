namespace Ms2.Ui.Hud;

public enum AllianceSpot
{
    None, Body, Bar, Close, Up, Down, Thumb, Track,
    Accept, Ticket, Item, TakeAll, EndAll, Shop, Officer,
}

/// <summary>The quests of an alliance for a mouse, in the places of the original's: the officer left, the quests right. What it shows and
/// reports is <see cref="AllianceQuestView"/>'s.</summary>
public sealed class AllianceQuestWindow : PlacedWindow
{
    /// <summary>The movie fills the screen with two dark bands; the window is what lies between them, with the movie's own middle in its middle.</summary>
    public const double OffX = 85.5, OffY = 119.825;
    public const double W = 1829, H = 984.35, Lines = 1080;
    public const double ListX = 942 - OffX, ListY = 359 - OffY, ListWidth = 733, ListHeight = 647, RowHigh = 162;
    public const double BarX = 1681 - OffX, BarY = 357 - OffY, BarWide = 22, Arrow = 22, BarTrack = 606;
    /// <summary>On a row: what it gives, from the right, and its two buttons.</summary>
    public const double ItemX = 668, ItemStep = 49, ItemY = 54, ItemSize = 45, TextX = 114, AcceptX = 215.5, TicketX = 369.5, AloneX = 292.5, ButtonY = 110, ButtonWide = 148, ButtonHigh = 38;
    /// <summary>Where a row has its item <paramref name="k"/>: the last one stands right, the experience (-1) left of the first.</summary>
    public static double ItemAt(AllianceRow r, int k) => ItemX - (r.Items.Count - 1 - k) * ItemStep;
    /// <summary>The words of a row end before what it gives.</summary>
    public static double TextWide(AllianceRow r) => ItemAt(r, r.HasExp ? -1 : 0) - 4 - TextX;
    public const double AboveButton = 3;
    /// <summary>The field of a row's words reaches behind the row's buttons: it is made lower at both ends, so that the words keep their
    /// middle and end <see cref="AboveButton"/> above the buttons. A field leaves 2 free at its edge.</summary>
    public static (double Y, double High) TextRoom(double y, double high)
    {
        double low = Math.Max(0, y + high - 2 - (ButtonY - AboveButton));
        return (y + low, high - 2 * low);
    }
    /// <summary>The first button of a row: one alone stands in the middle.</summary>
    public static double AcceptAt(AllianceRow r) => r.Ticket.Length > 0 ? AcceptX : AloneX;
    public const double OfficerX = 162 - OffX, OfficerY = 500 - OffY, OfficerWide = 656, OfficerHigh = 668;
    public const double AllY = 1029.5 - OffY, TakeAllX = 1104 - OffX, EndAllX = 1357 - OffX, AllWide = 186, AllHigh = 43;
    /// <summary>The balloon comes in so long.</summary>
    const double Comes = 14 / 60.0;

    static readonly PressSounds sounds = PressSounds.Of(
        (AllianceSpot.None, "nothing"), (AllianceSpot.Body, "the panel"), (AllianceSpot.Bar, "the title bar"), (AllianceSpot.Track, "the bar's groove"),
        (AllianceSpot.Item, "an item's tooltip"), (AllianceSpot.Officer, "the officer speaks"));

    public AllianceQuestView View { get; }

    public AllianceQuestWindow(AllianceQuestView view) : base(1)
    {
        View = view;
        view.CentredSize = (W, H);
        view.Moved = Moved;
        List.Place(ListX, ListY, ListWidth, ListHeight);
        List.Bar.Place(BarX, BarY, BarWide, Arrow, BarTrack);
        List.Bar.MinThumb = 25;
    }

    public RowList List => Lists[0];
    public override double Width => W;
    public override double Height => H;
    public override double Around => 8000;
    public override double BarHeight => 0;
    public override PressSounds Sounds => sounds;

    /// <summary>How long the officer has been speaking, in seconds; it stands once the balloon is there.</summary>
    public double Said { get; private set; }
    public int SaidFrame => (int)Math.Round(Said * 60);
    protected override bool Runs => View.Says.Length + View.Name.Length > 0 && Said < Comes;
    protected override void Run(double dt)
    {
        Said = Math.Min(Comes, Said + dt);
        Mark(PlacedMarks.Own);
    }

    void Moved(AllianceChange what)
    {
        if ((what & AllianceChange.Rows) != 0)
        {
            int at = List.Bar.First;
            List.SetRows(View.Lacks.Length > 0 ? 1 : View.Rows.Count, RowHigh);
            List.Bar.MoveTo(at);
        }
        Relay();
    }

    protected override void Lay(PlaceList into)
    {
        into.Begin(0);
        if (View.Lacks.Length == 0)
            for (int i = List.First; i < List.End; i++)
            {
                var r = View.Rows[i];
                if (r.Covered) continue;
                double y = List.YOf(i);
                into.In(i);
                into.Add((int)AllianceSpot.Accept, i, ListX + AcceptAt(r), y + ButtonY, ButtonWide, ButtonHigh, r.Id, !r.CanPress);
                if (r.Ticket.Length > 0) into.Add((int)AllianceSpot.Ticket, i, ListX + TicketX, y + ButtonY, ButtonWide, ButtonHigh, r.Id, !r.CanPay);
                for (int k = 0; k < r.Items.Count; k++) into.Add((int)AllianceSpot.Item, 2 * i + k, ListX + ItemAt(r, k), y + ItemY, ItemSize, ItemSize, r.Items[k].Item?.Data.Id ?? 0);
            }
        into.Begin();
        into.Add((int)AllianceSpot.TakeAll, 0, TakeAllX, AllY, AllWide, AllHigh, off: !View.CanTakeAll);
        into.Add((int)AllianceSpot.EndAll, 0, EndAllX, AllY, AllWide, AllHigh, off: !View.CanEndAll);
        into.Add((int)AllianceSpot.Shop, 0, 1583 - OffX, 301 - OffY, 114, 31);
        into.Add((int)AllianceSpot.Close, 0, 1854 - OffX, 275 - OffY, 40, 40);
        into.Add((int)AllianceSpot.Officer, 0, OfficerX, OfficerY, OfficerWide, H - OfficerY);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((AllianceSpot)hit.Part)
        {
            case AllianceSpot.Accept: View.Press(hit.Index); break;
            case AllianceSpot.Ticket: View.Pay(hit.Index); break;
            case AllianceSpot.TakeAll: View.TakeAll(); break;
            case AllianceSpot.EndAll: View.EndAll(); break;
            case AllianceSpot.Shop: View.Shop(); break;
            case AllianceSpot.Officer: View.Talk(); break;
        }
    }

    public override string PadWord(PlaceHit hit) => (AllianceSpot)hit.Part == AllianceSpot.Item ? null : "ok";
    public override (int Part, int Index) PadFirst
    {
        get
        {
            for (int i = 0; i < View.Rows.Count; i++) if (View.Rows[i].CanPress) return ((int)AllianceSpot.Accept, i);
            return ((int)AllianceSpot.Shop, 0);
        }
    }
}

/// <summary>The officer's quests drawn by the engine, on the stage of the dialogs. What the window reports reaches
/// <see cref="AllianceQuestDialogController"/> as the movie's callbacks do.</summary>
public sealed class AllianceQuestWindowHost : PlacedWindowHost
{
    public readonly AllianceQuestWindow Window;

    public AllianceQuestWindowHost(AllianceQuestDialogController c) : this(c, new AllianceQuestWindow(new AllianceQuestView())) { }

    AllianceQuestWindowHost(AllianceQuestDialogController c, AllianceQuestWindow window) : base(c.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (c.Native == window.View) c.Native = null; });
        c.Native = window.View;
    }

    protected override bool Fits => true;
    protected override uint CursorAt(double x, double y) => (AllianceSpot)Window.HitTest(x, y).Part == AllianceSpot.Officer ? CursorDelegate.Talk : base.CursorAt(x, y);

    protected override void ShowTooltip(in Place at)
    {
        if ((AllianceSpot)at.Part != AllianceSpot.Item) return;
        var row = Window.View.Rows[at.Index / 2];
        if (at.Index % 2 < row.Items.Count && Window.View.TipOf(row.Items[at.Index % 2]) is { } tip) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }
}
