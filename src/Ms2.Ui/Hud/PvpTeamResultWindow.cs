using Ms2.Ui.Items;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>What the result of a team battle shows (0x4ed2): both teams, their scores, and once it is over the winner and the reward.
/// A team is 1 for the red one, 2 for the blue one, 0 for none.</summary>
public sealed class PvpTeamResultView : WindowView
{
    public const string TitleKey = "$s_pvp_team_result_msg_detail", CloseKey = "$s_common_close", ExitKey = "$s_common_exit";
    public static readonly string[] Heads = ["$s_pvp_result_msg_name", "$s_pvp_result_msg_kill", "$s_pvp_result_msg_dead", "$s_pvp_team_result_msg_pillage"];
    public const int Red = 1, Blue = 2;

    public Action Moved = static () => { };
    public Action Leave = static () => { };
    readonly PvpRows[] teams = [new(), new()];
    public PvpRows Rows(int team) => teams[team - 1];
    public int RedScore { get; private set; }
    public int BlueScore { get; private set; }
    public int MyTeam { get; private set; }
    /// <summary>The battle is over: <see cref="Winner"/> won it.</summary>
    public bool Over { get; private set; }
    public int Winner { get; private set; }
    /// <summary>The button closes the window while the battle runs and leaves the field once it is over (measured on the original).</summary>
    public string LeaveKey => Over ? ExitKey : CloseKey;
    public string Reward { get; private set; } = "";
    /// <summary>What the reward line stands beside. Without one (a reward of nothing) neither shows.</summary>
    public ItemInfoSlot Item { get; private set; }

    public void ShowMine(int team) { if (team == MyTeam) return; MyTeam = team; Moved(); }
    public void ShowScores(int red, int blue)
    {
        if (red == RedScore && blue == BlueScore) return;
        (RedScore, BlueScore) = (red, blue);
        Moved();
    }
    public void ShowResult(bool over, int winner, string reward, ItemInfoSlot item)
    {
        if (over == Over && winner == Winner && reward == Reward && item == Item) return;
        (Over, Winner, Reward, Item) = (over, winner, reward, item);
        Moved();
    }
}

public enum PvpTeamResultSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Leave, Item }

/// <summary>The result of a team battle as a window with a mouse draws it (the movie uipvpteamresultdialog).</summary>
public sealed class PvpTeamResultWindow : PlacedWindow
{
    public const double Wide = 1126, High = 762, RedX = 15, BlueX = 564, ListY = 249, ListWide = 546, ListHigh = 320, RowHigh = 32,
        BarIn = 526, BarWide = 20, Arrow = 20, LeaveX = 470, LeaveY = 678, LeaveWide = 186, LeaveHigh = 42, ItemY = 590, ItemSize = 60, TextIn = 152, RewardOff = 4;
    static readonly PressSounds sounds = PressSounds.Of((PvpTeamResultSpot.None, "nothing"), (PvpTeamResultSpot.Body, "the panel"),
        (PvpTeamResultSpot.Track, "the bar's groove"), (PvpTeamResultSpot.Item, "an item's tooltip"));

    public PvpTeamResultView View { get; }
    double rewardWide;
    /// <summary>How wide the reward's text is: the item and it stand in the window's middle together, <see cref="RewardOff"/> right of it (measured on the original).</summary>
    public double RewardWide { get => rewardWide; set { if (value == rewardWide) return; rewardWide = value; Relay(PlacedMarks.Content); } }
    public double RewardX => Math.Round((Wide - TextIn - RewardWide) / 2) + RewardOff;

    public PvpTeamResultWindow(PvpTeamResultView view) : base(2)
    {
        View = view;
        (view.CentredSize, view.LeftOfMiddle) = ((Wide, High), 104);
        view.Moved = () => Relay(PlacedMarks.All & ~PlacedMarks.Own);
        for (int i = 0; i < 2; i++)
        {
            var list = Lists[i];
            double x = i == 0 ? RedX : BlueX;
            list.Place(x, ListY, ListWide, ListHigh);
            list.Bar.Place(x + BarIn, ListY, BarWide, Arrow, ListHigh - 2 * Arrow);
            list.Bar.HalfThumb();
            PvpResultWindow.Follow(list, view.Rows(i + 1), RowHigh, () => Relay(PlacedMarks.Content));
        }
    }

    public override double Width => Wide;
    public override double Height => High;
    public override double BarHeight => 0;
    public override PressSounds Sounds => sounds;

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        into.Add((int)PvpTeamResultSpot.Leave, 0, LeaveX, LeaveY, LeaveWide, LeaveHigh);
        if (View.Item is { } item) into.Add((int)PvpTeamResultSpot.Item, 0, RewardX, ItemY, ItemSize, ItemSize, item.Item.ItemId);
    }

    protected override void Click(PlaceHit hit, bool shift) { if ((PvpTeamResultSpot)hit.Part == PvpTeamResultSpot.Leave) View.Leave(); }
    public override string PadWord(PlaceHit hit) => (PvpTeamResultSpot)hit.Part == PvpTeamResultSpot.Item ? null : "ok";
    public override (int Part, int Index) PadFirst => ((int)PvpTeamResultSpot.Leave, 0);
}

public sealed class PvpTeamResultWindowHost : PlacedWindowHost
{
    public readonly PvpTeamResultWindow Window;
    protected override bool Fits => true;
    public PvpTeamResultWindowHost(PvPTeamResultDialogController c, PvpTeamResultView view, Action released) : this(c, new PvpTeamResultWindow(view), released) { }
    PvpTeamResultWindowHost(PvPTeamResultDialogController c, PvpTeamResultWindow window, Action released) : base(c.Movie, window)
    {
        Window = window;
        Join(window.View, released);
    }

    protected override void ShowTooltip(in Place at)
    {
        if ((PvpTeamResultSpot)at.Part == PvpTeamResultSpot.Item && Window.View.TipOf(Window.View.Item) is { } tip) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }
}

/// <summary>The result of a team battle on a phone: the red team left, the blue one right, each under its score and a list of its own,
/// the reward beside the button at the foot.</summary>
public sealed class PhonePvpTeamResultWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2400;
    const int RowHigh = 100, Letters = 38, NameEnd = 58, KillEnd = 71, DeathEnd = 84, StealEnd = 98;
    const int SignWide = 228, SignHigh = 70;
    const string WonSign = "commonimage#battle_result@win", LostSign = "commonimage#battle_result@lose", EvenSign = "commonimage#battle_result@draw";
    static readonly int[] ends = [NameEnd, KillEnd, DeathEnd, StealEnd];
    /// <summary>The signs of the three ends, as the guilds' result shows them too.</summary>
    public static readonly string[] Signs = [WonSign, LostSign, EvenSign];
    public static string SignOf(string result) => result switch { "win" => WonSign, "lose" => LostSign, "draw" => EvenSign, _ => null };
    public static readonly string[] Pictures = [.. Signs, .. PvpJobs.Pictures];

    readonly PhoneArea red, blue;
    public PvpTeamResultView View { get; }
    public override WindowView Shown => View;

    public PhonePvpTeamResultWindow(PhoneKit kit, PvpTeamResultView view) : base(kit)
    {
        View = view;
        int half = (Inside.W - M.Gap) / 2;
        red = AddArea("red", Inside.X, half, true);
        blue = AddArea("blue", Inside.Right - half, half, true);
        Take(view);
        bool over = view.Over;
        view.Moved = () =>
        {
            if (over != view.Over) ComesUnasked();       // the button that closed it leaves the field now
            over = view.Over;
            MarkAll();
        };
        view.Rows(PvpTeamResultView.Red).Changed = _ => Mark(red);
        view.Rows(PvpTeamResultView.Blue).Changed = _ => Mark(blue);
    }

    public override void Start() { ComesUnasked(); SetTitle(PhoneMarkup.Text(T(PvpTeamResultView.TitleKey)), null); MarkAll(); }

    static int At(int width, int hundredths) => width * hundredths / 100;

    protected override void Build(PhoneArea area)
    {
        bool isRed = area == red;
        int team = isRed ? PvpTeamResultView.Red : PvpTeamResultView.Blue;
        var rows = View.Rows(team);
        var c = ContentOf(area);
        var foot = FootOf(area);
        int g = M.Gap, size = M.Text(Letters), line = PhoneKit.LinePitch(size), score = M.Text(72), head = PhoneKit.LinePitch(score), y = c.Y;
        area.List.Clear();
        uint tone = team == View.MyTeam ? PhoneKit.Gold : isRed ? PhonePvpTeamScoreCard.RedTone : PhonePvpTeamScoreCard.BlueTone;
        area.Parts.Add(Kit.Text("score", Number(isRed ? View.RedScore : View.BlueScore), score, tone, c.X + c.W / 2, y + head / 2, PhoneAlign.Middle, c.W / 2));
        if (View.Over)
        {
            int high = Math.Min(head, M.S(90)), wide = high * SignWide / SignHigh;
            var p = new PhonePart { Name = "sign", Kind = PhoneKind.Picture, Box = new PhoneRect(isRed ? c.Right - g - wide : c.X + g, y + (head - high) / 2, wide, high) };
            p.Icons.Add(new PhoneIcon(View.Winner == 0 ? EvenSign : View.Winner == team ? WonSign : LostSign, p.Box));
            area.Parts.Add(p);
        }
        y += head + g / 2;      // the sign ends clear of the heads below it
        for (int i = 0; i < ends.Length; i++)
        {
            int from = i == 0 ? 0 : At(c.W, ends[i - 1]), to = At(c.W, ends[i]);
            area.Parts.Add(Kit.Text("head " + Id(i), PhoneMarkup.Text(T(PvpTeamResultView.Heads[i])), size, Soft, i == 0 ? c.X + g : c.X + to, y + line / 2, i == 0 ? PhoneAlign.Left : PhoneAlign.Right, to - from - g));
        }
        y += line + g;
        var l = area.List;
        int each = Rows(l, new PhoneRect(c.X, y, c.W, c.Bottom - y), Math.Max(M.S(RowHigh), line + g), rows.Count);
        for (int i = 0; i < rows.Count; i++) l.Parts.Add(Row(rows[i], i, new PhoneRect(0, i * l.Row, l.View.W, each)));
        Barred(area);
        if (isRed) BuildReward(foot);
        else
        {
            int leave = Math.Min(foot.W, M.S(560));
            var button = Kit.Button("leave", foot with { X = foot.Right - leave, W = leave }, PhoneMarkup.Text(T(View.LeaveKey)), () => View.Leave(), PhoneLook.Yellow, size: M.Big);
            button.Key = View.LeaveKey;
            area.Parts.Add(button);
        }
    }

    void BuildReward(PhoneRect foot)
    {
        if (View.Item is not { } item) return;
        red.Parts.Add(ItemAt("item", new PhoneRect(foot.X, foot.Y, foot.H, foot.H), item, red));
        int x = foot.X + foot.H + M.Gap;
        red.Parts.Add(Kit.Text("reward", PhoneMarkup.Text(View.Reward), M.Text(40), PhoneKit.White, x, foot.Y + foot.H / 2, width: foot.Right - M.Gap - x));
    }

    PhonePart Row(PvpRowView r, int index, PhoneRect box)
    {
        var p = Card("row " + Id(index), box, null, r.Me ? PhoneLook.CardOn : PhoneLook.Card);
        int g = M.Gap, w = box.W, middle = box.Y + box.H / 2, size = M.Text(Letters), sign = Math.Min(box.H - g, M.S(56));
        uint tone = r.Offline ? 0x8a929cu : r.Me ? PhoneKit.Gold : PhoneKit.White;
        if (!r.Offline && r.Job is { } job && job > 0) p.Icons.Add(new PhoneIcon(PvpJobs.Phone(job), new PhoneRect(g, middle - sign / 2, sign, sign)));
        Kit.Put(p, r.Name, size, tone, 2 * g + sign, middle, At(w, NameEnd) - 2 * g - sign);
        void Cell(int number, int from, int to) => Kit.Put(p, Number(number), size, tone, At(w, to), middle, At(w, to) - At(w, from) - g, align: PhoneAlign.Right);
        Cell(r.Kill, NameEnd, KillEnd); Cell(r.Death, KillEnd, DeathEnd); Cell(r.Steal, DeathEnd, StealEnd);
        return p;
    }
}
