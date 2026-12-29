using System.Globalization;

namespace Ms2.Ui.Hud;

/// <summary>What the bill of a piece or a blueprint shows (<see cref="CubeBillDialogController"/>), for its window and for the phone's page.</summary>
public sealed class CubeBillView : WindowView
{
    /// <summary>An amount to pay and what it is paid with; the parts of the merets stand under their sum.</summary>
    public readonly record struct Line(string Name, string Money, bool Part);

    public const string BuyLabel = "$s_ugc_cube_btn_buy", ConfirmLabel = "$s_common_confirm", BillTitle = "$s_smart_recommend_billing_title", EstimateTitle = "$s_ugc_cube_bill_title_calculate",
        MesoLabel = "$s_ugc_meso", MeratLabel = "$s_ugc_merat", RedMeratLabel = "$s_ugc_redmerat";

    /// <summary>The bill is another one, or its button is on from now.</summary>
    public Action<bool> Moved = static _ => { };
    /// <summary>It only says what something would cost.</summary>
    public bool Preview { get; private set; }
    public string Title => Preview ? EstimateTitle : BillTitle;
    public string Button => Preview ? ConfirmLabel : BuyLabel;
    public string Words { get; private set; } = "";
    public IReadOnlyList<Line> Lines { get; private set; } = [];
    /// <summary>Which bill it is: a press that began on another one does nothing.</summary>
    public int Number { get; private set; }

    readonly Ms2.Ui.Shop.RestedPress press = new();
    /// <summary>The button does not pay yet.</summary>
    public bool Waits => !Preview && press.Waits;

    public void Show(bool preview, string words, IReadOnlyList<Line> lines)
    {
        (Preview, Words, Lines) = (preview, words, lines);
        Number++;
        press.Shown();
        Moved(true);
    }

    public void Run(double dt) { if (press.Run(dt) && !Preview) Moved(false); }
    public void Buy() { if (Preview || press.Meant()) Tell("OnBuy"); }
    public string Key => (Waits ? "late " : "") + Number.ToString(CultureInfo.InvariantCulture);
}

public enum CubeBillSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Buy }

/// <summary>The bill for a mouse, in the places of the original's: each further amount makes it higher.</summary>
public sealed class CubeBillWindow : PlacedWindow
{
    /// <summary>The original stands as if it had one amount whatever it shows.</summary>
    public const double W = 486, OneHigh = 280, CentredHeight = 280;
    public const double LineX = 24, LineY = 183, LineHigh = 30, PartX = 210, PartHigh = 32, Spare = 2;
    const double CloseX = 441, CloseY = 21, CloseWidth = 26, CloseHeight = 27, BuyX = 165, BuyY = 229, BuyWidth = 156, BuyHeight = 42;

    static readonly PressSounds sounds = PressSounds.Of(
        (CubeBillSpot.None, "nothing"), (CubeBillSpot.Body, "the panel"), (CubeBillSpot.Bar, "the panel"),
        (CubeBillSpot.Up, "it has no bar"), (CubeBillSpot.Down, "it has no bar"), (CubeBillSpot.Thumb, "it has no bar"), (CubeBillSpot.Track, "it has no bar"));

    public CubeBillView View { get; }
    /// <summary>The window has another height.</summary>
    public Action Resized = static () => { };

    public CubeBillWindow(CubeBillView view)
    {
        View = view;
        view.CentredSize = (W, CentredHeight);
        view.Moved = Moved;
    }

    double high = OneHigh;
    void Moved(bool all)
    {
        if (!all) { Relay(PlacedMarks.States); return; }
        Relay();
        if (high == Height) return;
        high = Height;
        Resized();
    }

    /// <summary>How much lower the button stands than under one amount; the window has a little room to spare below that one.</summary>
    public double Lower
    {
        get
        {
            double lines = -LineHigh - Spare;
            foreach (var line in View.Lines) lines += HighOf(line);
            return Math.Max(0, lines);
        }
    }
    public static double HighOf(in CubeBillView.Line line) => line.Part ? PartHigh : LineHigh;
    public override double Width => W;
    public override double Height => OneHigh + Lower;
    /// <summary>It is dragged by all of it.</summary>
    public override double BarHeight => Height;
    public override PressSounds Sounds => sounds;

    protected override bool Runs => View.Waits;
    protected override void Run(double dt) => View.Run(dt);
    bool Late(int part) => View.Waits && part == (int)CubeBillSpot.Buy;
    public override string PressSound(double x, double y) => Late(HitTest(x, y).Part) ? null : base.PressSound(x, y);

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        into.Add((int)CubeBillSpot.Buy, 0, BuyX, BuyY + Lower, BuyWidth, BuyHeight, 2L * View.Number + (View.Waits ? 1 : 0));
        into.Add((int)CubeBillSpot.Close, 0, CloseX, CloseY, CloseWidth, CloseHeight);
    }

    protected override void Click(PlaceHit hit, bool shift) { if ((CubeBillSpot)hit.Part == CubeBillSpot.Buy) View.Buy(); }
    public override (int Part, int Index) PadFirst => ((int)CubeBillSpot.Buy, 0);
    public override string PadWord(PlaceHit hit) => (CubeBillSpot)hit.Part == CubeBillSpot.Buy ? View.Button : "ok";
}

/// <summary>The bill drawn by the engine, on the stage of the dialogs. What it reports reaches <see cref="CubeBillDialogController"/> as the
/// movie's callbacks do.</summary>
public sealed class CubeBillWindowHost : PlacedWindowHost
{
    public readonly CubeBillWindow Window;

    public CubeBillWindowHost(CubeBillDialogController c) : this(c, new CubeBillWindow(new CubeBillView())) { }

    CubeBillWindowHost(CubeBillDialogController c, CubeBillWindow window) : base(c.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (c.Native == window.View) c.Native = null; });
        c.Native = window.View;
        window.Resized = Resize;
    }
}
