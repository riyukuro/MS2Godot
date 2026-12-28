namespace Ms2.Ui.Hud;

public enum FishingSpot
{
    None, Body, Bar, Close, Up, Down, Thumb, Track,
    Tab, Before, After, Fish, Gauge, Link,
}

/// <summary>
/// The fishing book for a mouse, in the places of the original's: the fisher, the habitats and a page of fish left, the chosen fish
/// right. What it shows and reports is <see cref="FishingBookView"/>'s.
/// </summary>
public sealed class FishingBookWindow : PlacedWindow
{
    public const double W = 872, H = 657;
    public const double TabX = 43, TabY = 173, TabStepX = 197, TabStepY = 37, TabWidth = 177, TabHeight = 29;
    public const double FishX = 44, FishY = 256, FishSize = 72, FishStep = 76, BeforeX = 180, AfterX = 248, TurnY = 572, TurnSize = 36;
    public const int InRow = 5, Rows = FishingBookController.PageSize / InRow;
    public const double GaugeX = 42.75, GaugeY = 128, GaugeWidth = 380, GaugeHeight = 26;
    /// <summary>The text about a fish, and its bar.</summary>
    public const double AboutX = 463.5, AboutY = 254, AboutWidth = 337, AboutHeight = 122, BarX = 802, BarY = 252, BarWide = 24, Arrow = 25, BarHigh = 125;

    static readonly PressSounds sounds = PressSounds.Of(
        (FishingSpot.None, "nothing"), (FishingSpot.Body, "the panel"), (FishingSpot.Bar, "the title bar"), (FishingSpot.Track, "the bar's groove"), (FishingSpot.Gauge, "a gauge with a tooltip"));

    public FishingBookView View { get; }

    public FishingBookWindow(FishingBookView view) : base(2)
    {
        View = view;
        view.CentredSize = (W, H);
        view.Moved = Moved;
        Tiles.Place(FishX, FishY, InRow * FishStep, Rows * FishStep);
        About.Place(AboutX, AboutY, AboutWidth, AboutHeight);
        About.Bar.Place(BarX, BarY, BarWide, Arrow, BarHigh - 2 * Arrow);
        About.Bar.MinThumb = 20;
    }

    /// <summary>The fish of the page, five in a row.</summary>
    public RowList Tiles => Lists[0];
    /// <summary>The text about the fish is one row as high as it is.</summary>
    public RowList About => Lists[1];
    public override double Width => W;
    public override double Height => H;
    public override double BarHeight => 44;
    public override PressSounds Sounds => sounds;

    object page = new(), tiles;
    void Moved(FishingChange what)
    {
        if ((what & FishingChange.List) != 0)
        {
            if (Tiles.Count == 0) Tiles.SetRows(Rows, FishStep);
            else if (tiles != View.Fish) Tiles.MarkAll();
            tiles = View.Fish;
            page = pages[Math.Clamp(View.Tab * 64 + View.Page, 0, pages.Length - 1)];
        }
        if ((what & FishingChange.Detail) != 0) TellFish();
        Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }

    FishDetail told;
    /// <summary>Another fish or another text about it begins at the top; new counts of the same leave the text where it is.</summary>
    void TellFish()
    {
        bool same = told != null && View.Detail is { } d && d.Id == told.Id && d.About == told.About;
        told = View.Detail;
        if (same) return;
        links = [];
        About.SetRows(told == null ? 0 : 1, AboutHeight);
        About.Bar.MoveTo(0);
    }

    // ---- how high the text is and where its links stand is known once it is laid out

    IReadOnlyList<LinkBox> links = [];
    public IReadOnlyList<LinkBox> Links => links;
    public void SetAbout(double height, IReadOnlyList<LinkBox> now)
    {
        height = Math.Max(height, AboutHeight);
        if (About.Count > 0 && About.Top(1) != height)
        {
            int at = About.Bar.First;
            About.SetRows(1, height);
            About.Bar.MoveTo(at);
        }
        else if (links.SequenceEqual(now)) return;
        links = now;
        Relay(PlacedMarks.States);
    }

    void Put(PlaceList into, FishingSpot part, int index, double x, double y, double w, double h, long thing = 0, bool off = false) => into.Add((int)part, index, x, y, w, h, thing, off);

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        for (int i = 0; i < FishingBookView.Tabs; i++) Put(into, FishingSpot.Tab, i, TabX + i % 2 * TabStepX, TabY + i / 2 * TabStepY, TabWidth, TabHeight);
        into.Begin(0);
        for (int i = 0; i < FishingBookController.PageSize; i++)
        {
            if (View.At(i) is not { } fish) break;
            into.In(i / InRow);
            Put(into, FishingSpot.Fish, i, FishX + i % InRow * FishStep, Tiles.YOf(i / InRow), FishSize, FishSize, fish.Id);
        }
        into.Begin();
        Put(into, FishingSpot.Before, 0, BeforeX, TurnY, TurnSize, TurnSize);
        Put(into, FishingSpot.After, 0, AfterX, TurnY, TurnSize, TurnSize);
        Put(into, FishingSpot.Gauge, 0, GaugeX, GaugeY, GaugeWidth, GaugeHeight);
        into.Begin(1);
        into.In(0);
        for (int i = 0; i < links.Count; i++) Put(into, FishingSpot.Link, i, AboutX + links[i].X, About.YOf(0) + links[i].Y, links[i].Width, links[i].Height, View.Detail?.Id ?? 0);
        into.Begin();
        Put(into, FishingSpot.Close, 0, 832, 16, 26, 27);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((FishingSpot)hit.Part)
        {
            case FishingSpot.Tab: View.PickTab(hit.Index); break;
            case FishingSpot.Before: View.Turn(-1); break;
            case FishingSpot.After: View.Turn(1); break;
            case FishingSpot.Fish: View.PickPlace(hit.Index); break;
            case FishingSpot.Link when hit.Index < links.Count: View.Follow(links[hit.Index].Address); break;
        }
    }

    // ---- the pad

    public override (int Part, int Index) PadFirst => ((int)FishingSpot.Fish, View.At(View.Place) != null ? View.Place : 0);
    public override object PadPage => page;
    static readonly object[] pages = [.. Enumerable.Range(0, FishingBookView.Tabs * 64).Select(static _ => new object())];
    public override bool HasTabs => true;
    public override bool StepTab(int by) { View.PickTab((View.Tab + by + FishingBookView.Tabs) % FishingBookView.Tabs); return true; }
    public override string PadWord(PlaceHit hit) => (FishingSpot)hit.Part == FishingSpot.Gauge ? null : "ok";
}

/// <summary>The fishing book drawn by the engine, on the stage of the dialogs. What the window reports reaches
/// <see cref="FishingBookController"/> as the movie's callbacks do.</summary>
public sealed class FishingBookWindowHost : PlacedWindowHost
{
    public readonly FishingBookWindow Window;

    public FishingBookWindowHost(FishingBookController controller) : this(controller, new FishingBookWindow(new FishingBookView())) { }

    FishingBookWindowHost(FishingBookController controller, FishingBookWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
    }

    protected override void ShowTooltip(in Place at)
    {
        if ((FishingSpot)at.Part == FishingSpot.Gauge && Window.View.GaugeTip() is { } tip) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }

    protected override bool LinkAt(double x, double y) => Window.HitTest(x, y).Part == (int)FishingSpot.Link;
}
