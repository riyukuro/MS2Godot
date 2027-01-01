using Ms2.Ui.Pad;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>One guild in the result: "win", "lose" or "draw", its score, its name as it may be shown, and its rating with the change,
/// the change coloured by markup ("" in a mini game).</summary>
public readonly record struct PvpGuildResultSide(string Result, int Score, string Name, string Rating)
{
    /// <summary>The winner's name and score are gold.</summary>
    public bool Won => Result == "win";
}

/// <summary>What the result of a guild battle, or of a mini game between two guilds, shows (0x4ec7).</summary>
public sealed class PvpGuildResultView : WindowView
{
    public const string CloseKey = "$s_common_close";
    /// <summary>What stands before the rating: the arena's word for it. The movie's own field still says "text", which no code replaces.</summary>
    public const string RatingKey = "$s_rank_pvp_result_rating";

    public Action Moved = static () => { };
    public Action Leave = static () => { };
    public string Title { get; private set; } = "";
    public PvpGuildResultSide Left { get; private set; } = new("", 0, "", "");
    public PvpGuildResultSide Right { get; private set; } = new("", 0, "", "");
    /// <summary>The line at the foot: the reward beside its item, or how the mini game ended.</summary>
    public string Reward { get; private set; } = "";
    public bool HasItem { get; private set; }
    public string RewardIcon { get; private set; } = "";
    public string LeftMark { get; private set; } = "";
    public string RightMark { get; private set; } = "";

    public void Show(string title, PvpGuildResultSide left, PvpGuildResultSide right, string reward, bool item, string icon)
    {
        if (title == Title && left == Left && right == Right && reward == Reward && item == HasItem && icon == RewardIcon) return;
        (Title, Left, Right, Reward, HasItem, RewardIcon) = (title, left, right, reward, item, icon);
        Moved();
    }

    public void ShowMark(bool left, string path)
    {
        if ((left ? LeftMark : RightMark) == path) return;
        if (left) LeftMark = path; else RightMark = path;
        Moved();
    }
}

public enum PvpGuildResultSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Leave }

/// <summary>The result of a guild battle as a window with a mouse draws it (the movie uipvpguildteamresultdialog). It stays where it opens.</summary>
public sealed class PvpGuildResultWindow : PlacedWindow
{
    public const double Wide = 974, High = 708, LeaveX = 394, LeaveY = 623, LeaveWide = 186, LeaveHigh = 42;
    static readonly PressSounds sounds = PressSounds.Of((PvpGuildResultSpot.None, "nothing"), (PvpGuildResultSpot.Body, "the panel"));

    public PvpGuildResultView View { get; }

    public PvpGuildResultWindow(PvpGuildResultView view) : base(0)
    {
        View = view;
        view.CentredSize = (Wide, High);
        view.Moved = () => Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }

    public override double Width => Wide;
    public override double Height => High;
    public override double BarHeight => 0;
    public override PressSounds Sounds => sounds;

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        into.Add((int)PvpGuildResultSpot.Leave, 0, LeaveX, LeaveY, LeaveWide, LeaveHigh);
    }

    protected override void Click(PlaceHit hit, bool shift) { if ((PvpGuildResultSpot)hit.Part == PvpGuildResultSpot.Leave) View.Leave(); }
    public override string PadWord(PlaceHit hit) => "ok";
    public override (int Part, int Index) PadFirst => ((int)PvpGuildResultSpot.Leave, 0);
}

public sealed class PvpGuildResultWindowHost : PlacedWindowHost
{
    public readonly PvpGuildResultWindow Window;
    protected override bool Fits => true;
    public PvpGuildResultWindowHost(PvPGuildTeamResultDialogController c, PvpGuildResultView view, Action released) : this(c, new PvpGuildResultWindow(view), released) { }
    PvpGuildResultWindowHost(PvPGuildTeamResultDialogController c, PvpGuildResultWindow window, Action released) : base(c.Movie, window)
    {
        Window = window;
        Join(window.View, released);
    }

    protected override void ShowTooltip(in Place at) { }
}

/// <summary>The result of a guild battle on a phone: each guild on its half with its mark, name, sign, score and rating, the reward beside the
/// button at the foot.</summary>
public sealed class PhonePvpGuildResultWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2400;
    const int SignWide = 228, SignHigh = 70, Mark = 340, Letters = 44, NameLetters = 52, ScoreLetters = 120;
    public static readonly string[] Pictures = PhonePvpTeamResultWindow.Signs;

    readonly PhoneArea left, right;
    public PvpGuildResultView View { get; }
    public override WindowView Shown => View;

    public PhonePvpGuildResultWindow(PhoneKit kit, PvpGuildResultView view) : base(kit)
    {
        View = view;
        int half = (Inside.W - M.Gap) / 2;
        left = AddArea("left", Inside.X, half, false);
        right = AddArea("right", Inside.Right - half, half, false);
        Take(view);
        view.Moved = () => { SetTitle(PhoneMarkup.Text(View.Title), null); MarkAll(); };
    }

    public override void Start() { ComesUnasked(fight: true); SetTitle(PhoneMarkup.Text(View.Title), null); MarkAll(); }

    protected override void Build(PhoneArea area)
    {
        bool isLeft = area == left;
        var side = isLeft ? View.Left : View.Right;
        string path = isLeft ? View.LeftMark : View.RightMark;
        var c = ContentOf(area);
        var foot = FootOf(area);
        int g = M.Gap, middle = c.X + c.W / 2, room = c.W - 2 * g, name = M.Text(NameLetters), score = M.Text(ScoreLetters), rating = M.Text(Letters);
        int nameLine = PhoneKit.LinePitch(name), scoreLine = PhoneKit.LinePitch(score), ratingLine = PhoneKit.LinePitch(rating), sign = M.S(100);
        // the mark takes what the lines leave
        int lines = nameLine + sign + scoreLine + ratingLine + 4 * g, face = Math.Max(M.S(120), Math.Min(M.S(Mark), c.H - lines));
        int y = c.Y + Math.Max(0, (c.H - lines - face) / 2);
        uint tone = side.Won ? PhoneKit.Gold : PhoneKit.White;
        var mark = new PhonePart { Name = "mark", Kind = PhoneKind.Picture, Box = new PhoneRect(middle - face / 2, y, face, face) };
        if (path.Length > 0) mark.Icons.Add(new PhoneIcon(path, mark.Box));
        area.Parts.Add(mark);
        y += face + g;
        area.Parts.Add(Kit.Text("name", side.Name, name, tone, middle, y + nameLine / 2, PhoneAlign.Middle, room));
        y += nameLine + g;
        int wide = sign * SignWide / SignHigh;
        if (PhonePvpTeamResultWindow.SignOf(side.Result) is { } key)
        {
            var p = new PhonePart { Name = "sign", Kind = PhoneKind.Picture, Box = new PhoneRect(middle - wide / 2, y, wide, sign) };
            p.Icons.Add(new PhoneIcon(key, p.Box));
            area.Parts.Add(p);
        }
        y += sign + g;
        area.Parts.Add(Kit.Text("score", Number(side.Score), score, tone, middle, y + scoreLine / 2, PhoneAlign.Middle, room));
        y += scoreLine + g;
        BuildRating(area, side.Rating, rating, middle, y + ratingLine / 2, room);
        if (isLeft) BuildReward(foot);
        else
        {
            int leave = Math.Min(foot.W, M.S(560));
            area.Parts.Add(Kit.Button("leave", foot with { X = foot.Right - leave, W = leave }, PhoneMarkup.Text(T(PvpGuildResultView.CloseKey)), () => View.Leave(), PhoneLook.Yellow, size: M.Big));
        }
    }

    /// <summary>The word, the rating and its change side by side, each in its colour, the three together in the middle.</summary>
    void BuildRating(PhoneArea area, string html, int size, int middle, int y, int room)
    {
        if (PhoneMarkup.Paragraphs(html, PhoneKit.White) is not [{ Count: > 0 } runs, ..]) return;
        var words = new List<(string Name, string Text, uint Tone)> { ("rating label", PhoneMarkup.Text(T(PvpGuildResultView.RatingKey)), Soft) };
        foreach (var run in runs) if (run.Text.Trim() is { Length: > 0 } word) words.Add((words.Count == 1 ? "rating" : "rating change", word, run.Color));
        double all = (words.Count - 1) * M.Gap;
        foreach (var (_, word, _) in words) all += Math.Ceiling(Kit.Width(word, size));
        if (all > room) size = (int)(size * room / all);
        int x = middle - (int)Math.Min(all, room) / 2;
        foreach (var (name, word, tone) in words)
        {
            int wide = (int)Math.Ceiling(Kit.Width(word, size));
            area.Parts.Add(Kit.Text(name, word, size, tone, x, y, width: wide + 1));
            x += wide + M.Gap;
        }
    }

    void BuildReward(PhoneRect foot)
    {
        if (View.Reward.Length == 0) return;
        int x = foot.X + M.Gap, right = foot.Right - M.Gap;
        if (View.HasItem && View.RewardIcon.Length > 0)
        {
            var icon = new PhonePart { Name = "reward icon", Kind = PhoneKind.Picture, Box = new PhoneRect(x, foot.Y, foot.H, foot.H) };
            icon.Icons.Add(new PhoneIcon(View.RewardIcon, icon.Box));
            left.Parts.Add(icon);
            x += foot.H + M.Gap;
        }
        left.Parts.Add(Kit.Text("reward", PhoneMarkup.Text(View.Reward), M.Text(40), PhoneKit.White, x, foot.Y + foot.H / 2, width: right - x));
    }
}
