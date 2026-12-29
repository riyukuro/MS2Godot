using Ms2.Ui.Hud;

namespace Ms2.Ui.Shop;

public enum ServiceBillSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Coupon, Ok, Cancel }

/// <summary>
/// The bill of a salon, of the dye workshop or of the wedding hall for a mouse, in the places of the original's: a paper with what is done
/// and the sum, under it the coupon when one can pay, and the two buttons. It is as high as its rows are.
/// </summary>
public sealed class ServiceBillWindow : PlacedWindow
{
    public const double W = 358, PaperX = 7, PaperY = 6.85, PaperWidth = 344;
    /// <summary>The original centres itself before it is as high as its rows need, and stays there.</summary>
    public const double CentredHeight = 222;
    public const double RowsX = 26, RowsY = 61, DetailDown = 22, RowGap = 12, LineDown = 4, SumDown = 11, PaperFoot = 14, LineX = 9;
    /// <summary>A row under one name for all is so high at the usual text size.</summary>
    public const double PlainRow = 26;
    public const double ButtonDown = 5.15, ButtonWidth = 106, ButtonHeight = 42, OkX = 73, CancelX = 179, Foot = 8;
    /// <summary>The dark part with the coupon.</summary>
    public const double CouponHigh = 59, WarningDown = 3, TickDown = 28, TickX = 12, TickWidth = 323, TickHeight = 24, WarningLine = 19;

    static readonly PressSounds sounds = PressSounds.Of((ServiceBillSpot.None, "nothing"), (ServiceBillSpot.Body, "the paper"), (ServiceBillSpot.Bar, "the title bar"));

    public ServiceBillView View { get; }

    public ServiceBillWindow(ServiceBillView view) : base(0)
    {
        View = view;
        view.CentredSize = (W, CentredHeight);
        view.Moved = Moved;
    }

    public override double Width => W;
    public override double Height => ButtonY + ButtonHeight + Foot;
    /// <summary>The original is dragged by any place of it that is no button.</summary>
    public override double BarHeight => Height;
    public override PressSounds Sounds => sounds;

    // ---- how high the parts are, by the texts as they are drawn

    Func<int, double> detail = static _ => WarningLine;
    Func<double> sum = static () => 26, warning = static () => WarningLine;
    double plainRow = PlainRow;
    /// <summary>How high a row's text, the sum and the warning are, and a line of the rows that stand under one name.</summary>
    public void MeasureBy(Func<int, double> detail, Func<double> sum, Func<double> warning, double line)
    {
        (this.detail, this.sum, this.warning) = (detail, sum, warning);
        plainRow = Math.Max(PlainRow, line);
        Measure();
    }

    readonly List<double> rows = [];
    /// <summary>Where a row begins: its name, or its text when all stand under one name.</summary>
    public double RowY(int i) => rows[i];
    public double RowHigh => plainRow;
    public double LineY { get; private set; } = RowsY + DetailDown + PlainRow + LineDown;
    public double SumY => LineY + SumDown;
    public double PaperEnd { get; private set; } = PaperY + 157;
    /// <summary>How much more room the warning takes than its one line.</summary>
    public double WarningMore { get; private set; }
    public double DarkEnd => View.CouponText.Length > 0 ? PaperEnd + CouponHigh + WarningMore : PaperEnd;
    public double TickY => PaperEnd + TickDown + WarningMore;
    public double ButtonY => DarkEnd + ButtonDown;

    /// <summary>The window has another height.</summary>
    public Action Resized = static () => { };

    void Measure()
    {
        double was = Height, y = RowsY;
        rows.Clear();
        if (!View.EachNamed) y += DetailDown;
        for (int i = 0; i < View.Rows.Count; i++)
        {
            if (View.EachNamed && i > 0) y += RowGap;
            rows.Add(y);
            y += View.EachNamed ? DetailDown + detail(i) : plainRow;
        }
        LineY = y + LineDown;
        PaperEnd = SumY + sum() + PaperFoot;
        WarningMore = View.Warning.Length > 0 ? Math.Max(0, warning() - WarningLine) : 0;
        if (Height != was) Resized();
    }

    void Moved(BillChange what)
    {
        if ((what & (BillChange.Rows | BillChange.Sums)) != 0) Measure();
        Relay((what & ~BillChange.Buttons) == 0 ? PlacedMarks.States : PlacedMarks.States | PlacedMarks.Content);
    }

    // ---- the presses

    protected override bool Runs => View.Waits;
    protected override void Run(double dt) => View.Run(dt);
    public override string PressSound(double x, double y) => View.Waits && HitTest(x, y).Part == (int)ServiceBillSpot.Ok ? null : base.PressSound(x, y);

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        // a press belongs to the price it was made for
        if (View.CouponText.Length > 0) into.Add((int)ServiceBillSpot.Coupon, 0, TickX, TickY, TickWidth, TickHeight, off: !View.HasCoupon);
        into.Add((int)ServiceBillSpot.Ok, 0, OkX, ButtonY, ButtonWidth, ButtonHeight, HashCode.Combine(View.Sum, View.UsesCoupon, View.Waits));
        into.Add((int)ServiceBillSpot.Cancel, 0, CancelX, ButtonY, ButtonWidth, ButtonHeight);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((ServiceBillSpot)hit.Part)
        {
            case ServiceBillSpot.Coupon: View.PickCoupon(); break;
            case ServiceBillSpot.Ok: View.PickOk(); break;
            case ServiceBillSpot.Cancel: View.PickCancel(); break;
        }
    }

    public override string PadWord(PlaceHit hit) => (ServiceBillSpot)hit.Part switch { ServiceBillSpot.Ok => ServiceBillView.OkLabel, ServiceBillSpot.Cancel => ServiceBillView.CancelLabel, _ => "ok" };
    public override (int Part, int Index) PadFirst => ((int)ServiceBillSpot.Ok, 0);
}

/// <summary>The bill drawn by the engine, on the stage of the dialogs. What it reports reaches <see cref="BillDialogController"/> as the
/// movie's callbacks do.</summary>
public sealed class ServiceBillWindowHost : PlacedWindowHost
{
    public readonly ServiceBillWindow Window;

    public ServiceBillWindowHost(BillDialogController controller) : this(controller, new ServiceBillWindow(new ServiceBillView())) { }

    ServiceBillWindowHost(BillDialogController controller, ServiceBillWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
        window.Resized = () => { if (Entity != null) Fit(window.Height); };
    }
}
