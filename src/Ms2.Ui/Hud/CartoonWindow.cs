using Ms2.Formats.World;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

public enum CartoonSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Prev, Next }

/// <summary>Where things stand on one kind of paper, in the places of the movie's body.</summary>
/// <param name="X">The corner of all that is drawn, with <paramref name="Y"/>, and its size.</param>
/// <param name="Ground">The paper.</param>
/// <param name="LeftX">The corner of the page, or of the left one, with <paramref name="PageY"/>.</param>
/// <param name="RightX">The corner of the right page, 0 without one.</param>
/// <param name="ButtonX">The three buttons at the paper's right edge.</param>
public readonly record struct CartoonPaper(double X, double Y, double Width, double Height, (double X, double Y, double W, double H) Ground,
    double LeftX, double RightX, double PageY, double ButtonX);

/// <summary>The story book viewer (UICartoonDialog) on a computer: one page or two on the paper of the book's kind, the ways back, on and out at
/// its right edge.
/// <para>The movie centres itself by the bounds of its first paper with the empty strip left of it, so it stands too far to the right and a screen
/// of 1280 cuts its buttons off. This one stands in the middle by what is drawn.</para></summary>
public sealed class CartoonWindow : PlacedWindow
{
    const double ButtonWide = 82, ButtonHigh = 48, Beyond = 30, CloseY = 95, PrevY = 533, NextY = 631;
    public const double PageWide = 460, SheetWide = 980, PageHigh = 690;

    static readonly CartoonPaper book = new(191, 13, 1203, 793, (191, 13, 1086, 793), 241, 769, 30, 1293),
        sketchbook = new(149, 0, 1273, 788, (149, 0, 1151, 788), 245, 0, 30, 1321),
        magazine = new(198, 15, 1196, 779, (198, 15, 1074, 779), 241, 769, 30, 1293),
        adPaper = new(458, 29, 656, 750, (458, 29, 535, 750), 479, 0, 52, 1013);

    static readonly PressSounds sounds = PressSounds.Of((CartoonSpot.None, "nothing"), (CartoonSpot.Body, "beside the paper"), (CartoonSpot.Bar, "the paper, to drag"));

    public static CartoonPaper PaperOf(int type) => type switch
    {
        StoryBookTable.Sketchbook => sketchbook, StoryBookTable.Magazine => magazine, StoryBookTable.AdPaper => adPaper, _ => book,
    };

    public CartoonView View { get; }
    public CartoonPaper Paper => PaperOf(View.Type);

    public CartoonWindow(CartoonView view) : base(0)
    {
        View = view;
        view.Moved = Changed;
        view.KeyTurned = (key, stays) => { if (!ByPad && Hover.Part == (int)key) resting = stays ? Hover : default; };
        Changed();
    }

    // a turn lets the key under the mouse go back to rest, until the mouse comes to it again or presses it; one that was off lights up
    PlaceHit resting;
    public bool Rests(CartoonSpot key) => resting.Any && resting.Part == (int)key && Pressed != resting;
    protected override PlacedMarks HoverMarks(PlaceHit from, PlaceHit to) { resting = default; return PlacedMarks.None; }

    void Changed()
    {
        // an odd size would put the middle between two pixels, and the words of the keys a pixel too low
        View.CentredSize = (Even(Width), Even(Height));
        Relay(PlacedMarks.All);
    }

    static double Even(double size) => 2 * Math.Ceiling(size / 2);

    public override double Width => Paper.Width;
    public override double Height => Paper.Height;
    public override double BarHeight => Paper.Ground.H;
    /// <summary>By the paper, and as in the movie by a strip right of it, between the buttons and under their left ends.</summary>
    protected override bool HeldAt(double x, double y)
    {
        var p = Paper;
        return x >= p.Ground.X - p.X && x < p.ButtonX + Beyond - p.X && y >= p.Ground.Y - p.Y && y < p.Ground.Y - p.Y + p.Ground.H;
    }
    public override PressSounds Sounds => sounds;

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        var p = Paper;
        double x = p.ButtonX - p.X;
        into.Add((int)CartoonSpot.Close, 0, x, CloseY - p.Y, ButtonWide, ButtonHigh);
        into.Add((int)CartoonSpot.Prev, 0, x, PrevY - p.Y, ButtonWide, ButtonHigh, off: !View.PrevOn);
        into.Add((int)CartoonSpot.Next, 0, x, NextY - p.Y, ButtonWide, ButtonHigh, off: !View.NextOn);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((CartoonSpot)hit.Part)
        {
            case CartoonSpot.Prev: View.Turn(true); break;
            case CartoonSpot.Next: View.Turn(false); break;
        }
    }

    public override (int Part, int Index) PadFirst => ((int)(View.NextOn ? CartoonSpot.Next : View.PrevOn ? CartoonSpot.Prev : CartoonSpot.Close), 0);
    public override bool HasTabs => View.PrevOn || View.NextOn;
    public override bool StepTab(int by) => View.Turn(by < 0);
}

/// <summary><see cref="CartoonWindow"/> in its controller's place.</summary>
public sealed class CartoonWindowHost : PlacedWindowHost
{
    public readonly CartoonWindow Window;

    public CartoonWindowHost(CartoonDialogController controller) : this(controller, new CartoonWindow(new CartoonView())) { }

    CartoonWindowHost(CartoonDialogController controller, CartoonWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
    }

    protected override bool Fits => true;
}
