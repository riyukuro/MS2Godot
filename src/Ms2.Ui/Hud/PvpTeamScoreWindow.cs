using Ms2.Ui.Pad;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>What the two teams' scores show while a team battle runs (0x4ed3), and its button's press. The window with a mouse and the
/// phone's card draw the same one.</summary>
public sealed class PvpTeamScoreView : WindowView
{
    /// <summary>The button's label.</summary>
    public const string ListKey = "$s_pvp_team_score_detail";

    public Action Moved = static () => { };
    /// <summary>The button: the two teams' list opens, or closes again.</summary>
    public Action Toggle = static () => { };

    /// <summary>The score that fills a team's gauge (measured on the original window).</summary>
    public const int FullScore = 10_000;
    /// <summary>How much of a team's gauge a score fills, 0 to 1.</summary>
    public static double ShareOf(int score) => Math.Clamp(score / (double)FullScore, 0, 1);

    public int Red { get; private set; }
    public int Blue { get; private set; }

    public void ShowScores(int red, int blue)
    {
        if (red == Red && blue == Blue) return;
        (Red, Blue) = (red, blue);
        Moved();
    }
}

public enum PvpTeamScoreSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Result }

/// <summary>The two teams' scores as a window with a mouse draws them (the movie uipvpteamscoredialog, 392 wide).</summary>
public sealed class PvpTeamScoreWindow : PlacedWindow
{
    /// <summary>Both gauges fill from the button outward: the red one lies left of it, the blue one right of it.</summary>
    public const double RedX = 8, BlueX = 241.75, BarY = 6, BarWide = 142, BarHigh = 24;
    public const double Wide = 392, High = 41, ButtonX = 154, ButtonY = 4, ButtonWide = 84, ButtonHigh = 29;
    static readonly PressSounds sounds = PressSounds.Of((PvpTeamScoreSpot.None, "nothing"), (PvpTeamScoreSpot.Body, "the panel"));

    public PvpTeamScoreView View { get; }
    public PvpTeamScoreWindow(PvpTeamScoreView view)
    {
        View = view;
        view.CentredSize = (Wide, High);
        view.Moved = () => Relay(PlacedMarks.Content);
    }

    public override double Width => Wide;
    public override double Height => High;
    public override double BarHeight => 0;
    public override PressSounds Sounds => sounds;

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        into.Add((int)PvpTeamScoreSpot.Result, 0, ButtonX, ButtonY, ButtonWide, ButtonHigh);
    }

    protected override void Click(PlaceHit hit, bool shift) { if ((PvpTeamScoreSpot)hit.Part == PvpTeamScoreSpot.Result) View.Toggle(); }
    public override (int Part, int Index) PadFirst => ((int)PvpTeamScoreSpot.Result, 0);
}

public sealed class PvpTeamScoreWindowHost : PlacedWindowHost
{
    public readonly PvpTeamScoreWindow Window;
    protected override bool Fits => true;
    public PvpTeamScoreWindowHost(PvPTeamScoreDialogController c, PvpTeamScoreView view, Action released) : this(c, new PvpTeamScoreWindow(view), released) { }
    PvpTeamScoreWindowHost(PvPTeamScoreDialogController c, PvpTeamScoreWindow window, Action released) : base(c.Movie, window)
    {
        Window = window;
        Join(window.View, released);
    }
}

/// <summary>The two teams' scores on a phone: a card at the top that leaves the battle in view, with the list's button between them. A tap
/// by accident only opens the list, and the next closes it.</summary>
public sealed class PhonePvpTeamScoreCard : PhoneCardWindow
{
    public const int LayoutWidth = 2300;
    public const uint RedTone = 0xff7a6a, BlueTone = 0x7ab8ff, Groove = 0x3a4048;
    string label = "";
    public PvpTeamScoreView View { get; }
    public override WindowView Shown => View;

    public PhonePvpTeamScoreCard(PhoneKit kit, PvpTeamScoreView view) : base(kit)
    {
        View = view;
        Take(view);
        view.Moved = Renew;
    }

    public override void Start()
    {
        label = PhoneMarkup.Text(T(PvpTeamScoreView.ListKey));
        Renew();
    }

    protected override int Shapes => 1;
    protected override bool Yields => true;
    int ScoreWide => Math.Max(M.S(150), (int)Math.Ceiling(Kit.Width(Number(Math.Max(View.Red, View.Blue)), M.Text(60))) + 2 * M.Gap);
    int ButtonWide => Math.Clamp((int)Math.Ceiling(Kit.Width(label, M.Text(40))) + M.S(60), M.S(240), M.S(420));
    protected override (int W, int H) SizeOf(int shape) => (2 * ScoreWide + ButtonWide + 4 * M.Gap, M.Button + 2 * M.Gap);

    protected override void BuildCard(PhoneRect box)
    {
        int g = M.Gap, middle = box.Y + box.H / 2, wide = ScoreWide, size = M.Text(60);
        var at = new PhoneRect(box.X + wide + g, box.Y, ButtonWide, M.Button);
        int full = wide - g, low = box.Bottom - M.S(10);
        int red = Long(View.Red), blue = Long(View.Blue);
        Area.Parts.Add(Bar("red share", new PhoneRect(at.X - g - full, low, full, M.S(10)), at.X - g - red, red, RedTone));
        Area.Parts.Add(Bar("blue share", new PhoneRect(at.Right + g, low, full, M.S(10)), at.Right + g, blue, BlueTone));
        Area.Parts.Add(Kit.Text("red", Number(View.Red), size, RedTone, box.X + wide / 2, middle, PhoneAlign.Middle, wide));
        Area.Parts.Add(Kit.Text("blue", Number(View.Blue), size, BlueTone, box.Right - wide / 2, middle, PhoneAlign.Middle, wide));
        Area.Parts.Add(Kit.Button("result", at, label, () => View.Toggle(), PhoneLook.Grey, size: M.S(40)));

        // a team that has points shows at least a dot: the first ones are less than a pixel of the bar
        int Long(int score) => score <= 0 ? 0 : Math.Max(M.S(10), (int)Math.Round(full * PvpTeamScoreView.ShareOf(score)));
        // (in the bar's groove: alone the dot would look like a fault of the picture)
        static PhonePart Bar(string name, PhoneRect at, int from, int wide, uint tone)
        {
            var p = new PhonePart { Name = name, Kind = PhoneKind.Picture, Box = at };
            p.Icons.Add(new PhoneIcon(PhoneIcon.Fill, at, Groove));
            if (wide > 0) p.Icons.Add(new PhoneIcon(PhoneIcon.Fill, at with { X = from, W = wide }, tone));
            return p;
        }
    }
}
