using Ms2.Ui.Pad;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>What the ranking beside a battle shows (0x4e9a): the first three, the player's own row, and the button of the whole list.</summary>
public sealed class PvpRankingView : WindowView
{
    public const string ResultsKey = "$s_pvp_ranking_detail";
    public const int Ranks = 3;

    public Action Moved = static () => { };
    public Action Results = static () => { };

    readonly PvpRowView[] ranks = new PvpRowView[Ranks];
    public PvpRowView Rank(int index) => ranks[index];
    /// <summary>The player's own row; null while the player is in no list.</summary>
    public PvpRowView Mine { get; private set; }

    /// <summary>All of it at once: one change of the window, whatever of it is new.</summary>
    public void Show(IReadOnlyList<PvpRowView> first, PvpRowView mine)
    {
        bool same = mine == Mine;
        for (int i = 0; i < Ranks; i++)
        {
            var row = i < first.Count ? first[i] : null;
            same &= row == ranks[i];
            ranks[i] = row;
        }
        Mine = mine;
        if (!same) Moved();
    }
}

public enum PvpRankingSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Results }

/// <summary>The ranking beside a battle as a window with a mouse draws it (the movie uipvprankingdialog); all of its ground is its handle.</summary>
public sealed class PvpRankingWindow : PlacedWindow
{
    public const double Wide = 306, High = 169, ButtonX = 111, ButtonY = 134, ButtonWide = 84, ButtonHigh = 29;
    static readonly PressSounds sounds = PressSounds.Of((PvpRankingSpot.None, "nothing"), (PvpRankingSpot.Body, "the panel"), (PvpRankingSpot.Bar, "the panel is the handle"));

    public PvpRankingView View { get; }
    public PvpRankingWindow(PvpRankingView view)
    {
        View = view;
        view.CentredSize = (Wide, High);
        view.Moved = () => Relay(PlacedMarks.Content);
    }

    public override double Width => Wide;
    public override double Height => High;
    /// <summary>Its bar is as high as its ground, but only its upper half is kept on the screen, as for any other window.</summary>
    public override double BarHeight => 40;
    protected override bool HeldAt(double x, double y) => y < High;
    public override PressSounds Sounds => sounds;

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        into.Add((int)PvpRankingSpot.Results, 0, ButtonX, ButtonY, ButtonWide, ButtonHigh);
    }

    protected override void Click(PlaceHit hit, bool shift) { if ((PvpRankingSpot)hit.Part == PvpRankingSpot.Results) View.Results(); }
    public override (int Part, int Index) PadFirst => ((int)PvpRankingSpot.Results, 0);
}

public sealed class PvpRankingWindowHost : PlacedWindowHost
{
    public readonly PvpRankingWindow Window;
    protected override bool Fits => true;
    public PvpRankingWindowHost(PvPRankingDialogController c, PvpRankingView view, Action released) : this(c, new PvpRankingWindow(view), released) { }
    PvpRankingWindowHost(PvPRankingDialogController c, PvpRankingWindow window, Action released) : base(c.Movie, window)
    {
        Window = window;
        Join(window.View, released);
    }
}

/// <summary>The ranking on a phone: a card that leaves the battle in view. Where there is room it has the first three and the player's own
/// row, else only the player's own.</summary>
public sealed class PhonePvpRankingCard : PhoneCardWindow
{
    public const int LayoutWidth = 2300;
    /// <summary>The pictures a phone draws it with.</summary>
    public static readonly string[] Pictures = PvpJobs.Pictures;
    const int RowHigh = 58, Letters = 38;
    public const uint OwnTone = 0xffcf1b;

    string label = "";
    public PvpRankingView View { get; }
    public override WindowView Shown => View;

    public PhonePvpRankingCard(PhoneKit kit, PvpRankingView view) : base(kit)
    {
        View = view;
        Take(view);
        view.Moved = Renew;
    }

    public override void Start()
    {
        label = PhoneMarkup.Text(T(PvpRankingView.ResultsKey));
        Renew();
    }

    protected override int Shapes => 2;
    protected override bool Yields => true;
    int High => Math.Max(M.S(RowHigh), PhoneKit.LinePitch(M.Text(Letters)));
    int ButtonWide => Math.Clamp((int)Math.Ceiling(Kit.Width(label, M.Text(40))) + M.S(60), M.S(240), M.S(420));
    protected override (int W, int H) SizeOf(int shape) => shape == 0
        ? (M.S(720) + 2 * M.Gap, 4 * High + M.Button + 3 * M.Gap)
        : (M.S(480) + ButtonWide + 5 * M.Gap, M.Button + 2 * M.Gap);

    protected override void BuildCard(PhoneRect box)
    {
        if (Shape == 0)
        {
            for (int i = 0; i < PvpRankingView.Ranks; i++) Row("rank " + Id(i), View.Rank(i), new PhoneRect(box.X, box.Y + i * High, box.W, High), PhoneKit.White);
            Row("own", View.Mine, new PhoneRect(box.X, box.Y + PvpRankingView.Ranks * High, box.W, High), OwnTone);
            Button(new PhoneRect(box.X + (box.W - ButtonWide) / 2, box.Bottom - M.Button, ButtonWide, M.Button));
            return;
        }
        Row("own", View.Mine, new PhoneRect(box.X, box.Y, M.S(480) + 2 * M.Gap, M.Button), OwnTone);
        Button(new PhoneRect(box.Right - ButtonWide, box.Y, ButtonWide, M.Button));
    }

    void Button(PhoneRect at) => Area.Parts.Add(Kit.Button("results", at, label, () => View.Results(), PhoneLook.Grey, size: M.S(40)));

    void Row(string name, PvpRowView row, PhoneRect at, uint tone)
    {
        if (row == null) return;
        at = new PhoneRect(at.X + M.Gap, at.Y, at.W - 2 * M.Gap, at.H);     // as far from the card's edge as every text
        int size = M.Text(Letters), middle = at.Y + at.H / 2, rank = Math.Max(M.S(60), (int)Math.Ceiling(Kit.Width(row.Rank, size))), score = (int)Math.Ceiling(Kit.Width(Number(row.Score), size)), x = at.X + rank + M.Gap;
        Area.Parts.Add(Kit.Text(name + " rank", row.Rank, size, tone, at.X + rank / 2, middle, PhoneAlign.Middle, rank));
        if (row.Job is { } job)
        {
            int sign = Math.Min(at.H - M.Gap, M.S(48));      // the signs of two rows never touch
            var p = new PhonePart { Name = name + " job", Kind = PhoneKind.Picture, Box = new PhoneRect(x, middle - sign / 2, sign, sign) };
            p.Icons.Add(new PhoneIcon(PvpJobs.Phone(job), p.Box));
            Area.Parts.Add(p);
            x += sign + M.Gap;
        }
        Area.Parts.Add(Kit.Text(name, row.Name, size, tone, x, middle, width: at.Right - score - M.Gap - x));
        Area.Parts.Add(Kit.Text(name + " score", Number(row.Score), size, tone, at.Right, middle, PhoneAlign.Right, score));
    }
}

/// <summary>The jobs' signs in the lists of the battles.</summary>
public static class PvpJobs
{
    public const string Symbol = "export_job_icon_pvp";
    const string Prefix = "commonjobicon#" + Symbol + "@_";
    /// <summary>The jobs that have a sign.</summary>
    public static readonly int[] All = [.. Enumerable.Range(0, 12).SelectMany(static n => new[] { n == 0 ? 10 : n * 100, n == 0 ? 11 : n * 100 + 1 })];
    /// <summary>Every sign under its key for a phone.</summary>
    public static readonly string[] Pictures = [.. All.Select(Phone)];
    /// <summary>The label of a job's sign.</summary>
    public static string Label(int job) => "_" + job.ToString(System.Globalization.CultureInfo.InvariantCulture);
    /// <summary>Its key for a phone: the sign lies on a ground of its own.</summary>
    public static string Phone(int job) => Prefix + job.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":all";
}
