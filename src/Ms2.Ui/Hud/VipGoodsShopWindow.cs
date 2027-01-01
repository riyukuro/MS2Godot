namespace Ms2.Ui.Hud;

public enum ClubShopSpot
{
    None, Body, Bar, Close, Up, Down, Thumb, Track,
    Effect, Item, Buy, First, Prev, Next,
}

/// <summary>
/// The premium club's shop for a mouse, in the places of the original's: what the club gives, and four memberships a page. What it shows
/// and reports is <see cref="VipGoodsView"/>'s.
/// </summary>
public sealed class VipGoodsShopWindow : PlacedWindow
{
    public const double W = 861, H = 848, BarWide = 24, Arrow = 25;
    public const double AboutX = 134, AboutY = 104, AboutWidth = 676, AboutHeight = 117, AboutBarX = 825, AboutBarY = 92, AboutBarHigh = 1.773 * VipWindow.BarHigh;
    public const double CardsX = 14, CardsY = 234, CardWidth = 417, CardHeight = 260, CardX = 420, CardY = 264;
    public const double BuyX = 125, BuyY = 175, BuyWide = 168, BuyHigh = 54, BuyBy = .973;
    public const double ItemSize = 48, ItemY = 121;
    public const double PageY = 760, PageSize = 36, FirstX = 341, PrevX = 377, NextX = 445;
    public const int InRow = 2;

    static readonly PressSounds sounds = PressSounds.Of(
        (ClubShopSpot.None, "nothing"), (ClubShopSpot.Body, "the panel"), (ClubShopSpot.Bar, "the title bar"), (ClubShopSpot.Track, "the bar's groove"),
        (ClubShopSpot.Effect, "an effect's tooltip"), (ClubShopSpot.Item, "an item's tooltip"));

    public VipGoodsView View { get; }

    public VipGoodsShopWindow(VipGoodsView view) : base(2)
    {
        View = view;
        view.CentredSize = (864, 853.95);
        view.Moved = Moved;
        About.Place(AboutX, AboutY, AboutWidth, AboutHeight);
        About.Bar.Place(AboutBarX, AboutBarY, BarWide, Arrow, AboutBarHigh - 2 * Arrow);
        About.Bar.HalfThumb();
        About.SetRows(1, AboutHeight);
        Cards.Place(CardsX, CardsY, CardX + CardWidth, CardY + CardHeight);
    }

    /// <summary>What the club gives: one row as high as its text is.</summary>
    public RowList About => Lists[0];
    /// <summary>The page's memberships, two in a row. They are turned by the page, not by the wheel.</summary>
    public RowList Cards => Lists[1];
    public override double Width => W;
    public override double Height => H;
    public override double BarHeight => 44;
    public override PressSounds Sounds => sounds;
    /// <summary>The price of a sale that has not begun is grey, and still clicks.</summary>
    public override string PressSound(double x, double y) =>
        HitTest(x, y) is { Part: (int)ClubShopSpot.Buy } h && h.Index < View.Rows.Count && View.Rows[h.Index].Later ? UiSound.ButtonClick : base.PressSound(x, y);

    void Moved()
    {
        int rows = (View.End - View.First + InRow - 1) / InRow;
        Cards.SetRows(rows, CardY, end: rows > 0 ? CardHeight - CardY : 0);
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

    /// <summary>Where the page's membership <paramref name="row"/> stands in the list.</summary>
    public static (double X, double Y) CardAt(int row) => (row % InRow * CardX, row % VipGoodsView.OnPage / InRow * CardY);

    /// <summary>Where item <paramref name="i"/> of so many stands on its card: one in the middle, two on both sides of it, or all three places.</summary>
    public static double ItemAt(int i, int count) => count switch { 1 => 192, 2 => i == 0 ? 156.5 : 213, _ => i switch { 0 => 128, 1 => 185, _ => 241 } };
    /// <summary>A card has room for so many items.</summary>
    public const int Items = 3;
    /// <summary>The items count on from card to card.</summary>
    public (ClubGoodsRow Row, ClubGoodsItem Item) ItemOf(int index) =>
        index / Items < View.Rows.Count && View.Rows[index / Items] is var r && index % Items < r.Items.Count ? (r, r.Items[index % Items]) : default;

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        into.Add((int)ClubShopSpot.Effect, 0, 41, 128, 60, 60);
        into.Begin(1);
        for (int i = View.First; i < View.End; i++)
        {
            into.In((i - View.First) / InRow);
            var (x, y) = CardAt(i);
            (x, y) = (x + CardsX, y + CardsY);
            var row = View.Rows[i];
            int items = Math.Min(Items, row.Items.Count);
            for (int k = 0; k < items; k++) into.Add((int)ClubShopSpot.Item, i * Items + k, x + ItemAt(k, items), y + ItemY, ItemSize, ItemSize, row.Id);
            into.Add((int)ClubShopSpot.Buy, i, x + BuyX, y + BuyY, BuyWide * BuyBy, BuyHigh, row.Id, !View.CanBuy(i));
        }
        into.Begin();
        if (View.Page > 0) into.Add((int)ClubShopSpot.First, 0, FirstX, PageY, PageSize, PageSize);
        into.Add((int)ClubShopSpot.Prev, 0, PrevX, PageY, PageSize, PageSize, off: View.Page == 0);
        into.Add((int)ClubShopSpot.Next, 0, NextX, PageY, PageSize, PageSize, off: View.Page + 1 >= View.Pages);
        into.Begin();
        into.Add((int)ClubShopSpot.Close, 0, 829, 10, 26, 27);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((ClubShopSpot)hit.Part)
        {
            case ClubShopSpot.Buy: View.Buy(hit.Index); break;
            case ClubShopSpot.First: View.Turn(0); break;
            case ClubShopSpot.Prev: View.Turn(View.Page - 1); break;
            case ClubShopSpot.Next: View.Turn(View.Page + 1); break;
        }
    }

    /// <summary>What a button of the pages says of itself while it can be pressed.</summary>
    public static string PageTip(ClubShopSpot spot) => spot switch
    {
        ClubShopSpot.First => "$s_tooltip_first_page",
        ClubShopSpot.Prev => "$s_tooltip_prev_page",
        ClubShopSpot.Next => "$s_tooltip_next_page",
        _ => null,
    };

    // ---- the pad

    public override string PadWord(PlaceHit hit) => (ClubShopSpot)hit.Part switch
    {
        ClubShopSpot.Buy => "$s_vip_dialog_buy_button",
        ClubShopSpot.Item or ClubShopSpot.Effect => null,
        _ => "ok",
    };
    public override (int Part, int Index) PadFirst
    {
        get
        {
            for (int i = View.First; i < View.End; i++) if (View.CanBuy(i)) return ((int)ClubShopSpot.Buy, i);
            return ((int)ClubShopSpot.Close, 0);
        }
    }
}

/// <summary>The premium club's shop drawn by the engine, on the stage of the dialogs. What the window reports reaches
/// <see cref="VipGoodsShopDialogController"/> as the movie's callbacks do.</summary>
public sealed class VipGoodsShopWindowHost : PlacedWindowHost
{
    public readonly VipGoodsShopWindow Window;

    public VipGoodsShopWindowHost(VipGoodsShopDialogController controller) : this(controller, new VipGoodsShopWindow(new VipGoodsView())) { }

    VipGoodsShopWindowHost(VipGoodsShopDialogController controller, VipGoodsShopWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
    }

    protected override bool Fits => true;

    /// <summary>A page button's text: the movie asks for it below the button (tooltipAlign 5), not moved aside.</summary>
    static AsTooltip PageText(string text)
    {
        var tip = AsTooltip.Text(text);
        if (tip == null) return null;
        tip.SetTooltipAlign(5);
        (tip["offsetX"], tip["offsetY"]) = (0, 0);
        return tip;
    }

    protected override void ShowTooltip(in Place part)
    {
        var tip = (ClubShopSpot)part.Part switch
        {
            ClubShopSpot.Item when Window.ItemOf(part.Index) is { Item: { } item } at => Window.View.ItemTip(at.Row.Id, item.Place),
            ClubShopSpot.Effect => Window.View.EffectTip(),
            _ => VipGoodsShopWindow.PageTip((ClubShopSpot)part.Part) is { } text && !part.Off ? PageText(Localize(text)) : null,
        };
        if (tip is { Count: > 0 }) Tooltip(Host.ToAs(tip), part.X, part.Y, part.Width, part.Height);
    }
}
