using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The lobby of the survival round, for fingers: the season's grade and the large button left, the season, the own level and its next
/// reward right. What it shows and what a tap does is <see cref="SurvivalLobbyView"/>'s, as for the window with a mouse.</summary>
public sealed class PhoneSurvivalLobbyWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double SideWide = 800, MarkShape = 278 / 318.0;
    const string Mark = "uimaplesurvivaldialog#UIMapleSurvivalDialog/m_mainPage/m_rankMarkMovie@_", Key = "$s_maple_survival_";
    public static readonly string[] Pictures = [.. Enumerable.Range(0, SurvivalLobbyView.Grades + 1).Select(static n => Mark + Id(n) + ":all")];

    readonly PhoneArea side, page;
    public SurvivalLobbyView View { get; }
    public override WindowView Shown => View;

    public PhoneSurvivalLobbyWindow(PhoneKit kit, SurvivalLobbyView view) : base(kit)
    {
        View = view;
        int left = M.S(SideWide);
        side = AddArea("grade", Inside.X, left);
        page = AddArea("season", Inside.X + left + M.Gap, Inside.W - left - M.Gap, true);
        Take(view);
        view.Moved = MarkAll;
    }

    public override void Start() { SetTitle(PhoneMarkup.Text(T(SurvivalLobbyView.TitleKey)), null); MarkAll(); }

    protected override void Build(PhoneArea area) { if (area == side) BuildSide(); else if (area == page) BuildPage(); }

    string Word(string key) => PhoneMarkup.Text(T(key));

    void BuildSide()
    {
        var c = ContentOf(side);
        int g = M.Gap, y = FootOf(side).Y - g, size = M.Text(40);
        bool waits = View.Waits;
        side.Parts.Add(Kit.Button("act", FootOf(side), Word(waits ? SurvivalLobbyView.CancelKey : SurvivalLobbyView.RegisterKey), () => { if (View.Waits == waits) View.Press(); }, waits ? PhoneLook.Grey : PhoneLook.Yellow, size: M.Big));
        if (waits)
        {
            int high = 2 * PhoneKit.LinePitch(size);
            y -= high;
            Kit.Said(side.Parts, "waits", Word(SurvivalLobbyView.SearchKey), size, PhoneKit.Gold, new PhoneRect(c.X, y, c.W, high), c.W);
            y -= g;
        }
        int half = (c.W - g) / 2;
        y -= M.Button;
        bool graded = View.GradeTip() != null;
        side.Parts.Add(Kit.Button("ranking", new PhoneRect(c.X, y, half, M.Button), Word(SurvivalLobbyView.RankingKey), graded ? ShowGrades : () => View.Ranking(), size: size));
        side.Parts.Add(Kit.Button("info", new PhoneRect(c.X + half + g, y, c.W - half - g, M.Button), Word(SurvivalLobbyView.InfoKey), () => View.Info(), size: size));
        int points = M.Text(52), line = PhoneKit.LinePitch(points);
        side.Parts.Add(Kit.Text("points", PhoneMarkup.Text(View.Rating), points, PhoneKit.Gold, c.X + c.W / 2, y - g - line / 2, PhoneAlign.Middle, c.W - 2 * g));
        int room = y - g - line - g - c.Y, wide = Math.Min(c.W, (int)(room / MarkShape)), tall = (int)(wide * MarkShape);
        if (tall < M.S(80)) return;
        string picture = Mark + Id(View.Grade) + ":all";
        var mark = new PhonePart { Name = "mark", Kind = PhoneKind.Picture, Key = picture, Box = new PhoneRect(c.X + (c.W - wide) / 2, c.Y + (room - tall) / 2, wide, tall) };
        mark.Icons.Add(new PhoneIcon(picture, mark.Box));
        side.Parts.Add(mark);
    }

    void BuildPage()
    {
        page.List.Clear();
        var c = ContentOf(page) with { H = Inside.Bottom - M.Gap - ContentTop };
        int g = M.Gap, bar = M.S(60), size = M.Text(42), line = PhoneKit.LinePitch(size), slot = Math.Max(M.S(150), M.Tap), y = c.Bottom - slot;
        if (View.RewardOf == null) Kit.Said(page.Parts, "most", Word(Key + "survival_level_max"), size, PhoneKit.Gold, new PhoneRect(c.X, y, c.W, slot), c.W - 2 * g);
        else
        {
            int button = Math.Max(M.S(300), M.Tap), x = c.X + g;
            for (int i = 0; i < View.Rewards.Count; i++)
            {
                if (View.Rewards[i] is not { } item) continue;
                page.Parts.Add(ItemAt("reward " + Id(i), new PhoneRect(x, y, slot, slot), item, page));
                x += slot + g;
            }
            var take = Kit.Button("take", new PhoneRect(c.Right - g - button, y + (slot - M.Button) / 2, button, M.Button), Word(SurvivalLobbyView.TakeKey), View.PressTake, View.Gained ? PhoneLook.Yellow : PhoneLook.Grey, size: M.Text(40));
            if (!View.CanTake) take.Why = PhoneMarkup.Text(View.RewardOf);
            page.Parts.Add(take);
            y -= line;
            page.Parts.Add(Kit.Text("reward of", PhoneMarkup.Text(View.RewardOf), size, View.Gained ? Good : Soft, c.X + g, y + line / 2, width: c.W - 2 * g));
        }
        y -= g + bar;
        Gauge(page.Parts, "exp", new PhoneRect(c.X + g, y, c.W - 2 * g, bar), View.Share, PhoneMarkup.Text(View.Exp));
        y -= line;
        page.Parts.Add(Kit.Text("level head", Word(Key + "survival_level"), size, PhoneKit.Gold, c.X + g, y + line / 2, width: c.W / 2 - g));
        page.Parts.Add(Kit.Text("level", PhoneMarkup.Text(View.Level), size, PhoneKit.White, c.Right - g, y + line / 2, PhoneAlign.Right, c.W / 2 - 2 * g));
        Sheet.Clear();
        Sheet.Lines.Add(new PhoneLine(PhoneLineKind.Head, PhoneMarkup.Text(View.Season), PhoneKit.Gold));
        foreach (var said in PhoneMarkup.Plain(View.Period, PhoneKit.White)) Sheet.Lines.Add(said);
        Sheet.Lines.Add(new PhoneLine(PhoneLineKind.Head, Word(Key + "season_reward"), PhoneKit.Gold));
        foreach (var said in PhoneMarkup.Plain(T(Key + "season_reward_deatil"), PhoneKit.White)) Sheet.Lines.Add(said);
        SheetLines(page, Sheet, new PhoneRect(c.X, c.Y, c.W, y - g - c.Y));
    }

    /// <summary>The grades with the points they begin at, and the ranking behind a button.</summary>
    void ShowGrades()
    {
        if (View.GradeTip() is not { } tip) return;
        Sheet.Clear();
        Sheet.Name = Word(Key + "grade_text");
        for (int n = 1; n <= SurvivalLobbyView.Grades; n++)
            if (tip.TryGetValue("rankName" + Id(n), out var name) && tip.TryGetValue("score" + Id(n), out var score))
                Sheet.Lines.Add(new PhoneLine(PhoneLineKind.Main, PhoneMarkup.Text((string)name), n == View.Grade ? PhoneKit.Gold : PhoneKit.White, PhoneMarkup.Text((string)score)));
        Sheet.Slot = 0;
        Sheet.Small.Add(new("ranking", Word(SurvivalLobbyView.RankingKey), () => { ClosePopup(); View.Ranking(); }));
        ShowSheet(page, p => p.Icons.Add(new PhoneIcon(Mark + Id(View.Grade) + ":all", p.Box.Less(M.S(10)))));
    }
}
