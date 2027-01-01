using System.Globalization;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>What the result of a battle shows (0x4e9b): everybody who fought, and what the player's own place earned.</summary>
public sealed class PvpResultView : WindowView
{
    public const string TitleKey = "$s_pvp_result_msg_rank", CloseKey = "$s_common_close";
    /// <summary>The heads of the columns, from the left.</summary>
    public static readonly string[] Heads =
    [
        "$s_pvp_result_msg_rank", "$s_pvp_result_msg_name", "$s_pvp_result_msg_score", "$s_pvp_result_msg_kill",
        "$s_pvp_result_msg_dead", "$s_pvp_result_msg_damage", "$s_pvp_result_msg_reward",
    ];

    public Action Moved = static () => { };
    public Action Leave = static () => { };
    public readonly PvpRows Rows = new();
    /// <summary>The line under the list and its picture; no line while the battle still runs.</summary>
    public string Reward { get; private set; } = "";
    public string RewardIcon { get; private set; } = "";
    /// <summary>The battle is over: the first three have their medals.</summary>
    public bool Ended { get; private set; }
    public const int Medals = 3;
    public bool HasMedal(PvpRowView r) => Ended && r.Place is >= 1 and <= Medals;

    public void ShowLast(bool ended, string text, string icon)
    {
        if ((ended, text, icon) == (Ended, Reward, RewardIcon)) return;
        (Ended, Reward, RewardIcon) = (ended, text, icon);
        Moved();
    }

    public static string Said(double number) => number.ToString("N0", CultureInfo.InvariantCulture);
    /// <summary>How many of a reward: "x 30".</summary>
    public static string Times(int count) => "x " + count.ToString(CultureInfo.InvariantCulture);
}

public enum PvpResultSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Leave }

/// <summary>The result of a battle as a window with a mouse draws it (the movie uipvpresultdialog).</summary>
public sealed class PvpResultWindow : PlacedWindow
{
    public const double Wide = 974, High = 655, ListX = 15, ListY = 140, ListWide = 942, ListHigh = 320, RowHigh = 32,
        BarX = 940, BarWide = 20, Arrow = 20, LeaveX = 394, LeaveY = 569, LeaveWide = 186, LeaveHigh = 42;
    static readonly PressSounds sounds = PressSounds.Of((PvpResultSpot.None, "nothing"), (PvpResultSpot.Body, "the panel"), (PvpResultSpot.Track, "the bar's groove"));

    public PvpResultView View { get; }
    public RowList List => Lists[0];

    public PvpResultWindow(PvpResultView view) : base(1)
    {
        View = view;
        view.CentredSize = (Wide, High);
        view.Moved = () => { List.MarkAll(); Relay(PlacedMarks.Content); };
        List.Place(ListX, ListY, ListWide, ListHigh);
        List.Bar.Place(BarX, ListY, BarWide, Arrow, ListHigh - 2 * Arrow);
        List.Bar.HalfThumb();
        Follow(List, view.Rows, RowHigh, Relay);
    }

    /// <summary>The list has the rows of <paramref name="rows"/>, and stays where it is when one comes or changes. A hit changes rows only:
    /// what stands around the list is not drawn again for it.</summary>
    internal static void Follow(RowList list, PvpRows rows, double step, Action<PlacedMarks> mark)
    {
        void Fill()
        {
            int at = list.Bar.First;
            list.SetRows(rows.Count, step);
            list.Bar.MoveTo(at);
            list.MarkAll();
        }
        rows.Changed = i =>
        {
            bool same = list.Count == rows.Count;
            if (same) list.Mark(i); else Fill();
            mark(same ? PlacedMarks.Scrolled : PlacedMarks.Content);
        };
        Fill();
    }

    public override double Width => Wide;
    public override double Height => High;
    public override double BarHeight => 0;
    public override PressSounds Sounds => sounds;

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        into.Add((int)PvpResultSpot.Leave, 0, LeaveX, LeaveY, LeaveWide, LeaveHigh);
    }

    protected override void Click(PlaceHit hit, bool shift) { if ((PvpResultSpot)hit.Part == PvpResultSpot.Leave) View.Leave(); }
    public override (int Part, int Index) PadFirst => ((int)PvpResultSpot.Leave, 0);
}

public sealed class PvpResultWindowHost : PlacedWindowHost
{
    public readonly PvpResultWindow Window;
    protected override bool Fits => true;
    public PvpResultWindowHost(PvPResultDialogController c, PvpResultView view, Action released) : this(c, new PvpResultWindow(view), released) { }
    PvpResultWindowHost(PvPResultDialogController c, PvpResultWindow window, Action released) : base(c.Movie, window)
    {
        Window = window;
        Join(window.View, released);
    }
}

/// <summary>The result of a battle on a phone: the list over the whole page, the player's reward beside the button at the foot.</summary>
public sealed class PhonePvpResultWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2400;
    /// <summary>The pictures a phone draws it with.</summary>
    public static readonly string[] Pictures = [.. PvpJobs.Pictures, .. Enumerable.Range(1, PvpResultView.Medals).Select(Medal)];
    const int RowHigh = 104, Letters = 38;
    /// <summary>Where the columns end, in hundredths of the row: the names begin after the place and the job's sign.</summary>
    const int RankEnd = 8, NameEnd = 40, ScoreEnd = 52, KillEnd = 62, DeathEnd = 72, DamageEnd = 87, RewardEnd = 99;
    static readonly int[] ends = [RankEnd, NameEnd, ScoreEnd, KillEnd, DeathEnd, DamageEnd, RewardEnd];

    readonly PhoneArea page;
    public PvpResultView View { get; }
    public override WindowView Shown => View;

    public PhonePvpResultWindow(PhoneKit kit, PvpResultView view) : base(kit)
    {
        View = view;
        page = AddArea("result", Inside.X, Inside.W, true);
        Take(view);
        view.Moved = MarkAll;
        view.Rows.Changed = _ => MarkAll();
    }

    public override void Start() { ComesUnasked(fight: true); SetTitle(PhoneMarkup.Text(T(PvpResultView.TitleKey)), null); MarkAll(); }

    static int At(int width, int hundredths) => width * hundredths / 100;
    static string Medal(int place) => "uipvpresultdialog#pvp_result_member/m_rankMedal@" + place;

    protected override void Build(PhoneArea area)
    {
        var c = ContentOf(page);
        var foot = FootOf(page);
        int g = M.Gap, size = M.Text(Letters), line = PhoneKit.LinePitch(size), leave = Math.Min(foot.W, M.S(560));
        page.List.Clear();
        for (int i = 0; i < ends.Length; i++)
        {
            int from = i == 0 ? 0 : At(c.W, ends[i - 1]), to = At(c.W, ends[i]);
            var align = i == 1 ? PhoneAlign.Left : i == 0 ? PhoneAlign.Middle : PhoneAlign.Right;
            int x = align == PhoneAlign.Left ? c.X + from + g : align == PhoneAlign.Middle ? c.X + (from + to) / 2 : c.X + to;
            page.Parts.Add(Kit.Text("head " + Id(i), PhoneMarkup.Text(T(PvpResultView.Heads[i])), size, Soft, x, c.Y + line / 2, align, to - from - g));
        }
        var l = page.List;
        int high = Rows(l, new PhoneRect(c.X, c.Y + line + g, c.W, c.H - line - g), Math.Max(M.S(RowHigh), line + g), View.Rows.Count);
        for (int i = 0; i < View.Rows.Count; i++) l.Parts.Add(Row(View.Rows[i], i, new PhoneRect(0, i * l.Row, l.View.W, high)));
        Barred(page);
        page.Parts.Add(Kit.Button("leave", foot with { X = foot.Right - leave, W = leave }, PhoneMarkup.Text(T(PvpResultView.CloseKey)), () => View.Leave(), PhoneLook.Yellow, size: M.Big));
        if (View.Reward.Length == 0) return;
        int icon = View.RewardIcon.Length == 0 ? 0 : foot.H, text = foot.X + icon + (icon == 0 ? 0 : g);
        if (icon > 0)
        {
            var sign = new PhonePart { Name = "reward icon", Kind = PhoneKind.Picture, Box = new PhoneRect(foot.X, foot.Y, icon, icon) };
            sign.Icons.Add(new PhoneIcon(View.RewardIcon, sign.Box));
            page.Parts.Add(sign);
        }
        page.Parts.Add(Kit.Text("reward", PhoneMarkup.Text(View.Reward), M.Text(42), PhoneKit.Gold, text, foot.Y + foot.H / 2, width: foot.Right - leave - g - text));
    }

    PhonePart Row(PvpRowView r, int index, PhoneRect box)
    {
        var p = Card("row " + Id(index), box, null, r.Me ? PhoneLook.CardOn : PhoneLook.Card);
        int g = M.Gap, w = box.W, middle = box.Y + box.H / 2, size = M.Text(Letters), sign = Math.Min(box.H - g, M.S(56)), x = At(w, RankEnd) + g;
        uint tone = r.Offline ? 0x8a929cu : r.Me ? PhoneKit.Gold : PhoneKit.White;
        if (View.HasMedal(r)) p.Icons.Add(new PhoneIcon(Medal(r.Place), new PhoneRect(At(w, RankEnd) / 2 - sign / 2, middle - sign / 2, sign, sign)));
        Kit.Put(p, r.Rank, size, tone, At(w, RankEnd) / 2, middle, At(w, RankEnd), align: PhoneAlign.Middle);
        if (r.Job is { } job && job > 0) p.Icons.Add(new PhoneIcon(PvpJobs.Phone(job), new PhoneRect(x, middle - sign / 2, sign, sign)));
        Kit.Put(p, r.Name, size, tone, x + sign + g, middle, At(w, NameEnd) - x - sign - g);
        void Cell(string text, int from, int to, int less = 0) => Kit.Put(p, text, size, tone, At(w, to) - less, middle, At(w, to) - At(w, from) - g - less, align: PhoneAlign.Right);
        Cell(Number(r.Score), NameEnd, ScoreEnd);
        Cell(Number(r.Kill), ScoreEnd, KillEnd);
        Cell(Number(r.Death), KillEnd, DeathEnd);
        Cell(PvpResultView.Said(r.Damage), DeathEnd, DamageEnd);
        if (r.Icon.Length > 0) p.Icons.Add(new PhoneIcon(r.Icon, new PhoneRect(At(w, RewardEnd) - sign, middle - sign / 2, sign, sign)));
        if (r.Icon.Length > 0 && r.Reward > 0) Cell(PvpResultView.Times(r.Reward), DamageEnd, RewardEnd, sign + g / 2);
        return p;
    }
}
