namespace Ms2.Ui.Hud;

public enum SceneTitleSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Exit, Option, Prev }

/// <summary>A phone's screen for the title: how much larger the buttons and marks are than on a PC, the edges nothing may stand on, and
/// where the form begins that the logo stays above, all in pixels.</summary>
public readonly record struct SceneTitleRoom(double Scale, double Left, double Top, double Right, double Bottom, double Form);

/// <summary>
/// The login screen's own parts, over the whole of it: where the logo, the marks and the buttons stand (SceneLogin of uiscenelogin.gfx,
/// measured at every size), and what the buttons do. The rules are <see cref="SceneTitleView"/>'s. The lower right corner stays free.
/// </summary>
public sealed class SceneTitleWindow : PlacedWindow
{
    public const double ButtonWide = 82, ButtonHigh = 84;
    /// <summary>The lower edge of the logo's picture under its place, and how wide it is, in its own units.</summary>
    public const double LogoHigh = 825, LogoWide = 1261;
    const double Edge = 18, Under = 12, MarkEdge = 22, LogoAt = 0.148125, LogoScale = 0.7;

    static readonly PressSounds sounds = PressSounds.Of(
        (SceneTitleSpot.None, "nothing"), (SceneTitleSpot.Body, "the screen itself"), (SceneTitleSpot.Bar, "the screen has no bar"));

    public readonly SceneTitleView View;
    /// <summary>Null on a PC.</summary>
    public readonly SceneTitleRoom? Room;

    public SceneTitleWindow(SceneTitleView view, SceneTitleRoom? room = null)
    {
        (View, Room) = (view, room);
        view.Changed = () => { Relay(PlacedMarks.States | PlacedMarks.Content); Moved(); };
        view.Posed = () => { Mark(PlacedMarks.Own); Posed(); };
    }

    /// <summary>The host shows the whole as faint as <see cref="SceneTitleView.Alpha"/> says.</summary>
    public Action Posed = static () => { };
    /// <summary>The buttons are elsewhere.</summary>
    public Action Moved = static () => { };

    // ---- where things stand

    double stageW = 1920, stageH = 1080;
    public double Scale => Room?.Scale ?? 1;
    public override double Width => stageW / Scale;
    public override double Height => stageH / Scale;
    public override double BarHeight => 0;
    /// <summary>The edges shrink with a stage lower than the original's, the parts do not.</summary>
    double Shrunk => Math.Min(1, stageH / 1080);
    /// <summary>The buttons grow with a stage higher than this.</summary>
    const double GrowsAbove = 1200;
    /// <summary>How much larger than the movie's the buttons are.</summary>
    public double ButtonScale => Room != null ? 1 : Math.Max(1, stageH / GrowsAbove);

    public void Fit(double w, double h)
    {
        if (w == stageW && h == stageH) return;
        (stageW, stageH) = (w, h);
        Relay();
        Moved();
    }

    /// <summary>The middle of the logo's upper edge and its size. On a phone it is as large as the room over the form lets it be.</summary>
    public (double X, double Y, double Scale) Logo
    {
        get
        {
            if (Room is not { } r) return (stageW / 2, stageH * LogoAt, LogoScale);
            double gap = Edge * r.Scale, high = Math.Max(1, r.Form - r.Top - 2 * gap);
            double by = Math.Min(LogoScale * stageH / 1080, high / LogoHigh);
            double y = Math.Max(r.Top + gap, Math.Min(stageH * LogoAt, r.Form - gap - LogoHigh * by));
            return (stageW / 2 / Scale, y / Scale, by / Scale);
        }
    }

    double? formAt;
    /// <summary>Where a phone's form begins now, in pixels: over a keyboard it stands where the logo is, and the logo makes room.</summary>
    public double? FormAt
    {
        get => formAt;
        set
        {
            if (formAt == value) return;
            bool seen = LogoShows;
            formAt = value;
            if (seen != LogoShows) Mark(PlacedMarks.Own);
        }
    }
    public bool LogoShows => Room is null || formAt is not { } top || top >= (Logo.Y + LogoHigh * Logo.Scale) * Scale;

    /// <summary>The upper right corner of the marks of the age.</summary>
    public (double X, double Y) Marks => Room is { } r ? ((stageW - r.Right) / Scale - Edge, r.Top / Scale + Edge) : (stageW - Math.Round(MarkEdge * Shrunk), Math.Round(MarkEdge * Shrunk));

    /// <summary>The left upper corner of the line about the rights.</summary>
    public (double X, double Y) CopyRight => (Width / 2 - 246, Height - 84 - (Room?.Bottom ?? 0) / Scale);

    (double X, double Y) Buttons => Room is { } r ? (r.Left / Scale + Edge, Height - r.Bottom / Scale - Under - ButtonHigh) : (Math.Round(Edge * Shrunk), Height - ButtonHigh * ButtonScale - Math.Round(Under * Shrunk));

    /// <summary>What of the screen takes the mouse: the buttons that show.</summary>
    public (double X, double Y, double Width, double Height) Taken
    {
        get
        {
            if (!View.Usable) return default;
            var (x, y) = Buttons;
            int rows = Room != null && View.Prev ? 2 : 1, row = (View.Exit ? 1 : 0) + (View.Option ? 1 : 0) + (View.Prev && rows == 1 ? 1 : 0);
            return (x, y - (rows - 1) * ButtonHigh, Math.Max(row, rows - 1) * ButtonWide * ButtonScale, rows * ButtonHigh * ButtonScale);
        }
    }

    protected override void Lay(PlaceList into)
    {
        var (x, y) = Buttons;
        Add(SceneTitleSpot.Exit, View.Exit);
        Add(SceneTitleSpot.Option, View.Option);
        // a phone's form leaves room for two beside it
        if (Room != null) (x, y) = (Buttons.X, y - ButtonHigh);
        Add(SceneTitleSpot.Prev, View.Prev);

        // one that is not there takes no room
        void Add(SceneTitleSpot part, bool shows)
        {
            if (!shows || !View.Shown) return;
            into.Add((int)part, 0, x, y, ButtonWide * ButtonScale, ButtonHigh * ButtonScale);
            x += ButtonWide * ButtonScale;
        }
    }

    public override PressSounds Sounds => sounds;
    public static PressSounds PartSounds => sounds;
    protected override void Click(PlaceHit hit, bool shift) => View.Press((SceneTitleSpot)hit.Part);

    protected override bool Runs => View.Moves;
    protected override void Run(double dt) => View.Advance(dt);
}
