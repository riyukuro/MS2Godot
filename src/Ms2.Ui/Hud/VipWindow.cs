namespace Ms2.Ui.Hud;

public enum VipSpot
{
    None, Body, Bar, Close, Up, Down, Thumb, Track,
    Buy, Effect, Card, Take,
}

/// <summary>
/// The premium club's window for a mouse, in the places of the original's: the time of the membership, what the club gives, and the day's
/// items. What it shows and reports is <see cref="VipView"/>'s.
/// </summary>
public sealed class VipWindow : PlacedWindow
{
    public const double W = 806, H = 614, BarWide = 24, Arrow = 25;
    public const double AboutX = 102, AboutY = 181, AboutWidth = 660, AboutHeight = 151, AboutBarX = 774, AboutBarY = 169;
    public const double CardsX = 10, CardsY = 381, CardsWidth = 762, CardsHeight = 190.5, CardWidth = 150, CardHeight = 184.2, CardStep = 150, RowStep = 190, CardsBarY = 382.5;
    public const double TakeX = 3, TakeY = 143, TakeWidth = 144, TakeHeight = 38;
    /// <summary>The bars are the common one stretched: their own height is that of the picture they come from.</summary>
    public const double BarHigh = 75;
    public const int InRow = 5;

    static readonly PressSounds sounds = PressSounds.Of(
        (VipSpot.None, "nothing"), (VipSpot.Body, "the panel"), (VipSpot.Bar, "the title bar"), (VipSpot.Track, "the bar's groove"),
        (VipSpot.Effect, "an effect's tooltip"));

    public VipView View { get; }

    public VipWindow(VipView view) : base(2)
    {
        View = view;
        view.CentredSize = (812, 619);
        view.Moved = Moved;
        About.Place(AboutX, AboutY, AboutWidth, AboutHeight);
        About.Bar.Place(AboutBarX, AboutBarY, BarWide, Arrow, 2.17 * BarHigh - 2 * Arrow);
        About.Bar.HalfThumb();
        Cards.Place(CardsX, CardsY, CardsWidth, CardsHeight);
        Cards.Bar.Place(AboutBarX, CardsBarY, BarWide, Arrow, 2.44 * BarHigh - 2 * Arrow);
        Cards.Bar.HalfThumb();
        About.SetRows(1, AboutHeight);
    }

    /// <summary>What the club gives: one row as high as its text is.</summary>
    public RowList About => Lists[0];
    public RowList Cards => Lists[1];
    public override double Width => W;
    public override double Height => H;
    public override double BarHeight => 44;
    public override PressSounds Sounds => sounds;

    void Moved()
    {
        int rows = (View.Rows.Count + InRow - 1) / InRow, at = Cards.Bar.First;
        Cards.SetRows(rows, RowStep, end: rows > 0 ? CardHeight - RowStep : 0);
        Cards.Bar.MoveTo(at);
        Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }

    /// <summary>How high the text of the benefits is, and one line of it, known once it is laid out. A text that does not fit is cut
    /// between two lines, and less than half a line too much is not worth a bar.</summary>
    public void SetAbout(double height, double line)
    {
        bool fits = height < AboutHeight + line / 2;
        double view = fits ? AboutHeight : Math.Floor((AboutHeight - 2) / line) * line + 2;
        if (fits) height = view;
        if (About.Top(1) == height && About.Height == view) return;
        int at = About.Bar.First;
        About.Place(AboutX, AboutY, AboutWidth, view);
        About.SetRows(1, height);
        About.Bar.Unit = Math.Max(1, (int)Math.Round(line));
        About.Bar.MoveTo(at);
        Relay(PlacedMarks.States | PlacedMarks.Scrolled);
    }

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        into.Add((int)VipSpot.Buy, 0, 646, 56, 150, 60);
        into.Begin();
        into.Add((int)VipSpot.Effect, 0, 24, 179, 60, 60);
        into.Begin(1);
        for (int i = Cards.First * InRow; i < Math.Min(View.Rows.Count, Cards.End * InRow); i++)
        {
            into.In(i / InRow);
            double x = CardsX + i % InRow * CardStep, y = Cards.YOf(i / InRow);
            into.Add((int)VipSpot.Card, i, x, y, CardWidth, CardHeight, View.Rows[i].Id);
            into.Add((int)VipSpot.Take, i, x + TakeX, y + TakeY, TakeWidth, TakeHeight, View.Rows[i].Id, !View.CanTake(i));
        }
        into.Begin();
        into.Add((int)VipSpot.Close, 0, 776, 10, 26, 27);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((VipSpot)hit.Part)
        {
            case VipSpot.Buy: View.Buy(); break;
            case VipSpot.Take: View.Take(hit.Index); break;
        }
    }

    // ---- the pad

    public override string PadWord(PlaceHit hit) => (VipSpot)hit.Part switch
    {
        VipSpot.Take => "$s_vip_dialog_benefit_item_get_button",
        VipSpot.Buy => "$s_vip_dialog_buy_button",
        VipSpot.Card or VipSpot.Effect => null,
        _ => "ok",
    };
    public override (int Part, int Index) PadFirst
    {
        get
        {
            for (int i = 0; i < View.Rows.Count; i++) if (View.CanTake(i)) return ((int)VipSpot.Take, i);
            return ((int)VipSpot.Buy, 0);
        }
    }
}

/// <summary>The premium club drawn by the engine, on the stage of the dialogs. What the window reports reaches
/// <see cref="VipDialogController"/> as the movie's callbacks do.</summary>
public sealed class VipWindowHost : PlacedWindowHost
{
    public readonly VipWindow Window;

    public VipWindowHost(VipDialogController controller) : this(controller, new VipWindow(new VipView())) { }

    VipWindowHost(VipDialogController controller, VipWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
    }

    protected override bool Fits => true;

    static bool OfItem(PlaceHit h) => (VipSpot)h.Part is VipSpot.Card or VipSpot.Take;
    protected override bool SameTooltip(PlaceHit from, PlaceHit to) => from.Index == to.Index && OfItem(from) && OfItem(to);

    protected override void ShowTooltip(in Place part)
    {
        var at = (VipSpot)part.Part == VipSpot.Take && Window.PlaceOf(new((int)VipSpot.Card, part.Index)) is { } card ? card : part;
        var tip = (VipSpot)at.Part switch
        {
            VipSpot.Card or VipSpot.Take when at.Index < Window.View.Rows.Count => Window.View.ItemTip(Window.View.Rows[at.Index].Id),
            VipSpot.Effect => Window.View.EffectTip(),
            _ => null,
        };
        if (tip is { Count: > 0 }) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }
}
