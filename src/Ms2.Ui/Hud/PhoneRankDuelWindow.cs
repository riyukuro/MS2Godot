using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The ranked fights between two players, for fingers: the player's grade and the large button left, the week's reward and the season
/// or the fights against each job right. What it shows and what a tap does is <see cref="RankDuelView"/>'s, as for the window with a mouse.</summary>
public sealed class PhoneRankDuelWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double SideWide = 800, MarkShape = 278 / 318.0, RowHigh = 110;
    const string Movie = "uirankpvpdialog#PvpRankDialog/m_registerPage/", Mark = Movie + "m_rankMark@_", Jobs = "commonjobicon#export_job_icon_partysearch@_", Key = "$s_rank_pvp_";
    public static readonly string[] Pictures = [.. Enumerable.Range(1, RankDuelView.Grades).Select(static n => Mark + Id(n) + ":all"),
        .. RankPvPDialogController.HistoryKeys.Select(static group => Jobs + Id(group * 10))];

    readonly PhoneArea side, page;
    public RankDuelView View { get; }
    public override WindowView Shown => View;

    public PhoneRankDuelWindow(PhoneKit kit, RankDuelView view) : base(kit)
    {
        View = view;
        int left = M.S(SideWide);
        side = AddArea("grade", Inside.X, left);
        page = AddArea("record", Inside.X + left + M.Gap, Inside.W - left - M.Gap, true);
        Take(view);
        view.Moved = () => { if (tab != View.Tab) { tab = View.Tab; page.List.Scroll.Jump(0); } Mark(side); Mark(page); };
    }
    int tab;

    public override void Start() { SetTitle(PhoneMarkup.Text(T(RankDuelView.TitleKey)), null); MarkAll(); }

    protected override void Build(PhoneArea area) { if (area == side) BuildSide(); else if (area == page) BuildPage(); }

    string Word(string key) => PhoneMarkup.Text(T(key));

    void BuildSide()
    {
        var c = ContentOf(side);
        int g = M.Gap, bottom = FootOf(side).Y;
        bool registered = View.Registered;      // a button drawn before the answer came does nothing else
        side.Parts.Add(Kit.Button("act", FootOf(side), Word(registered ? RankDuelView.CancelKey : RankDuelView.RegisterKey), () => { if (View.Registered == registered) View.Press(); }, registered ? PhoneLook.Grey : PhoneLook.Yellow, size: M.Big));
        int y = bottom - g - M.Button;
        side.Parts.Add(Tick("observe", new PhoneRect(c.X, y, c.W, M.Button), RankDuelView.ObserveKey, View.Observes, View.PickObserve));
        y -= g + M.Button;
        int half = (c.W - g) / 2;
        side.Parts.Add(Kit.Button("grades", new PhoneRect(c.X, y, half, M.Button), Word(RankDuelView.GradesKey), ShowGrades, size: M.S(40)));
        side.Parts.Add(Kit.Button("shop", new PhoneRect(c.X + half + g, y, c.W - half - g, M.Button), Word(RankDuelView.ShopKey), () => View.Shop(), size: M.S(40)));
        int points = M.Text(52), line = PhoneKit.LinePitch(points);
        side.Parts.Add(Kit.Text("points", PhoneMarkup.Text(View.Rating), points, PhoneKit.Gold, c.X + c.W / 2, y - g - line / 2, PhoneAlign.Middle, c.W - 2 * g));
        int room = y - g - line - g - c.Y, wide = Math.Min(c.W, (int)(room / MarkShape)), high = (int)(wide * MarkShape);
        if (high < M.S(80)) return;
        string picture = Mark + Id(View.Grade) + ":all";
        var mark = new PhonePart { Name = "mark", Kind = PhoneKind.Picture, Key = picture, Box = new PhoneRect(c.X + (c.W - wide) / 2, c.Y + (room - high) / 2, wide, high) };
        mark.Icons.Add(new PhoneIcon(picture, mark.Box));
        side.Parts.Add(mark);
    }

    void BuildPage()
    {
        var c = ContentOf(page) with { H = Inside.Bottom - M.Gap - ContentTop };
        int g = M.Gap;
        page.List.Clear();
        Kit.TabRow(page.Parts, "tabs", new PhoneRect(c.X, c.Y, c.W, M.Button), [new("tab 0", Word(RankDuelView.TabKey(0)), () => View.PickTab(0)), new("tab 1", Word(RankDuelView.TabKey(1)), () => View.PickTab(1))], View.Tab, M.Text(40));
        var room = new PhoneRect(c.X, c.Y + M.Button + g, c.W, c.H - M.Button - g);
        if (View.Tab == 0) BuildSeason(room); else BuildHistory(room);
    }

    void BuildSeason(PhoneRect room)
    {
        int g = M.Gap, bar = M.S(60), head = M.Text(42), line = PhoneKit.LinePitch(head), y = room.Y;
        page.Parts.Add(Kit.Text("week", Word(Key + "register_weekly_reward"), head, PhoneKit.Gold, room.X + g, y + line / 2, width: room.W / 2 - g));
        page.Parts.Add(Kit.Text("reward", PhoneMarkup.Text(View.Reward), head, View.Over ? 0xff6a5au : PhoneKit.White, room.Right - g, y + line / 2, PhoneAlign.Right, room.W / 2 - 2 * g));
        y += line;
        Gauge(page.Parts, "week", new PhoneRect(room.X + g, y, room.W - 2 * g, bar), View.RewardPart, "");
        y += bar + g;
        Sheet.Clear();
        Sheet.Lines.Add(new PhoneLine(PhoneLineKind.Main, Word(Key + "register_season_win_count"), PhoneKit.White, PhoneMarkup.Text(View.Wins)));
        Sheet.Lines.Add(new PhoneLine(PhoneLineKind.Main, Word(Key + "register_season_best_rating"), PhoneKit.White, PhoneMarkup.Text(View.Best)));
        void Told(string title, string text)
        {
            Sheet.Lines.Add(new PhoneLine(PhoneLineKind.Head, Word(Key + title), PhoneKit.Gold));
            foreach (var said in PhoneMarkup.Plain(T(Key + text), PhoneKit.White)) Sheet.Lines.Add(said);
        }
        Told("register_how_to", "register_how_to_desc");
        Told("register_reward", "register_reward_desc");
        Told("register_reward_how_to", "register_reward_how_to_desc");
        Told("register_reward_reset", "register_reward_reset_desc");
        SheetLines(page, Sheet, new PhoneRect(room.X, y, room.W, room.Bottom - y));
    }

    void BuildHistory(PhoneRect room)
    {
        int g = M.Gap, size = M.Text(40), line = PhoneKit.LinePitch(size), y = room.Y, wins = room.X + room.W * 7 / 10, rate = room.Right - 2 * g;
        page.Parts.Add(Kit.Text("total", PhoneMarkup.Text(View.Total), size, PhoneKit.Gold, room.X + room.W / 2, y + line / 2, PhoneAlign.Middle, room.W - 2 * g));
        y += line;
        page.Parts.Add(Kit.Text("job head", Word(Key + "histroy_opponent_job"), size, Soft, room.X + 2 * g, y + line / 2, width: room.W * 4 / 10));
        page.Parts.Add(Kit.Text("win head", Word(Key + "histroy_win_count"), size, Soft, wins, y + line / 2, PhoneAlign.Right, room.W * 2 / 10));
        page.Parts.Add(Kit.Text("rate head", Word(Key + "histroy_win_rate"), size, Soft, rate, y + line / 2, PhoneAlign.Right, room.W * 2 / 10));
        y += line + g / 2;
        var l = page.List;
        int high = Rows(l, new PhoneRect(room.X, y, room.W, room.Bottom - y), Math.Max(M.S(RowHigh), line + g), View.History.Count), sign = Math.Min(high - g, M.S(64));
        for (int i = 0; i < View.History.Count; i++)
        {
            var r = View.History[i];
            var p = Card("job " + Id(r.Group), new PhoneRect(0, i * l.Row, l.View.W, high), null);
            int middle = p.Box.Y + high / 2;
            p.Icons.Add(new PhoneIcon(Jobs + Id(r.Sign), new PhoneRect(2 * g, middle - sign / 2, sign, sign)));
            Kit.Put(p, PhoneMarkup.Text(r.Job), size, PhoneKit.White, 3 * g + sign, middle, l.View.W * 45 / 100 - sign);
            Kit.Put(p, PhoneMarkup.Text(r.Wins), size, PhoneKit.White, wins - room.X, middle, l.View.W * 2 / 10, align: PhoneAlign.Right);
            Kit.Put(p, PhoneMarkup.Text(r.Rate), size, r.RateColor switch { RankPvPDialogController.HighRateColor => Good, RankPvPDialogController.RedColor => 0xff6a5a, _ => PhoneKit.White }, rate - room.X, middle, l.View.W * 2 / 10, align: PhoneAlign.Right);
            l.Parts.Add(p);
        }
        Barred(page);
    }

    /// <summary>The grades with the points they begin at, and the ranking behind a button.</summary>
    void ShowGrades()
    {
        if (View.GradeTip() is not { } tip) return;
        Sheet.Clear();
        Sheet.Name = Word(Key + "register_guide_grade");
        for (int n = 1; n <= RankDuelView.Grades; n++)
            if (tip.TryGetValue("rankName" + Id(n), out var name) && tip.TryGetValue("score" + Id(n), out var score))
                Sheet.Lines.Add(new PhoneLine(PhoneLineKind.Main, PhoneMarkup.Text((string)name), n == View.Grade ? PhoneKit.Gold : PhoneKit.White, PhoneMarkup.Text((string)score)));
        Sheet.Slot = 0;
        Sheet.Small.Add(new("ranking", Word(RankDuelView.GradesKey), () => { ClosePopup(); View.ShowGrades(); }));
        ShowSheet(page, p => p.Icons.Add(new PhoneIcon(Mark + Id(View.Grade) + ":all", p.Box.Less(M.S(10)))));
    }
}
