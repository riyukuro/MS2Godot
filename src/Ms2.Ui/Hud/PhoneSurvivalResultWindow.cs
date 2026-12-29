using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The end of a survival round, for fingers: the record left, what the round brought right, and the two buttons under the record.</summary>
public sealed class PhoneSurvivalResultWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double SideWide = 900;
    const string Arrow = "uisurvivalgameresultdialog#survival_game_reuslt_dialog/m_bottom/m_svlLevelBuffUpIcon:all";
    public static readonly string[] Pictures = [Arrow];

    readonly PhoneArea side, page;
    public SurvivalResultView View { get; }
    public override WindowView Shown => View;

    public PhoneSurvivalResultWindow(PhoneKit kit, SurvivalResultView view) : base(kit)
    {
        View = view;
        int left = M.S(SideWide);
        side = AddArea("record", Inside.X, left);
        page = AddArea("gains", Inside.X + left + M.Gap, Inside.W - left - M.Gap);
        Take(view);
        view.Moved = MarkAll;
    }

    public override void Start() { SetTitle(Word(SurvivalLobbyView.TitleKey), null); MarkAll(); }

    protected override void Build(PhoneArea area) { if (area == side) BuildSide(); else if (area == page) BuildPage(); }

    string Word(string key) => PhoneMarkup.Text(T(key));

    void Leave() { View.Press(); if (View.Leaving) View.Left(); }

    void BuildSide()
    {
        var c = ContentOf(side);
        var foot = FootOf(side);
        int g = M.Gap, bottom = foot.Y - g, half = (foot.W - g) / 2;
        if (View.CanWatch)
        {
            side.Parts.Add(Kit.Button("watch", foot with { W = half }, Word(SurvivalResultView.WatchKey), View.PressWatch, PhoneLook.Yellow, View.NobodyLeft ? "" : null, M.Text(44)));
        }
        side.Parts.Add(Kit.Button("leave", View.CanWatch ? foot with { X = foot.X + half + g, W = foot.W - half - g } : foot, Word(SurvivalResultView.LeaveKey), Leave, View.CanWatch ? PhoneLook.Grey : PhoneLook.Yellow, size: M.Text(44)));
        int size = M.Text(46), line = PhoneKit.LinePitch(size) + g, y = bottom - 3 * line;
        Pair(side, "place", SurvivalResultView.RankKey, View.Place, y, line, size, PhoneKit.White, PhoneKit.Gold, c);
        Pair(side, "kills", SurvivalResultView.KillsKey, View.Kills, y + line, line, size, PhoneKit.White, PhoneKit.Gold, c);
        Pair(side, "time", SurvivalResultView.TimeKey, View.Time, y + 2 * line, line, size, PhoneKit.White, PhoneKit.Gold, c);
        Kit.Said(side.Parts, "headline", PhoneMarkup.Text(View.Headline), M.Text(58), PhoneKit.Gold, new PhoneRect(c.X + g, c.Y, c.W - 2 * g, y - c.Y), c.W - 2 * g);
    }

    void Pair(PhoneArea a, string name, string key, string value, int y, int high, int size, uint color, uint its, PhoneRect c)
    {
        int g = M.Gap;
        double said = Math.Min(Kit.Width(value, size), c.W / 2.0);
        a.Parts.Add(Kit.Text(name + " head", Word(key), size, color, c.X + g, y + high / 2, width: c.W - said - 3 * g));
        a.Parts.Add(Kit.Text(name, value, size, its, c.Right - g, y + high / 2, PhoneAlign.Right, said + 2));
    }

    void BuildPage()
    {
        var c = ContentOf(page) with { H = Inside.Bottom - M.Gap - ContentTop };
        int g = M.Gap, size = M.Text(42), line = PhoneKit.LinePitch(size) + g, bar = M.S(60), slot = Math.Max(M.S(150), M.Tap), y = c.Bottom - slot;
        bool any = false;
        for (int i = 0; i < View.Items.Count; i++)
        {
            if (View.Items[i] is not { } item) continue;
            any = true;
            page.Parts.Add(ItemAt("item " + Id(i), new PhoneRect(c.X + i * (slot + g), y, slot, slot), item, page));
        }
        if (any)
        {
            y -= line;
            page.Parts.Add(Kit.Text("items head", Word(SurvivalResultView.ItemsKey), size, Good, c.X + g, y + line / 2, width: c.W - 2 * g));
        }
        // what stands over the items shares the room that is left
        string told = View.Bonus && View.BonusTip() is { } tip && tip.TryGetValue("text", out var said) ? said as string : null;
        int high = told == null ? line : M.Button + g, ends = c.W;
        int rows = 3 * line + high + bar + g, room = y - c.Y, step = Math.Max(0, (room - rows) / 5);
        y = c.Y + step;
        Pair(page, "rating", SurvivalResultView.RatingKey, PhoneMarkup.Text(View.Rating ?? T(SurvivalResultView.UnrankedKey)), y, line, size, PhoneKit.Gold, PhoneKit.White, c);
        y += line + step;
        string level = PhoneMarkup.Text(View.Level);
        if (View.Rose) level = Word(SurvivalResultView.LevelUpKey) + "  " + level;
        if (told != null)
        {
            // what the arrow behind the level tells under a mouse; it ends the line
            int wide = Math.Max(M.S(110), M.Tap);
            page.Parts.Add(Kit.Button("bonus", new PhoneRect(c.Right - wide, y, wide, M.Button), "", () => ShowBonus(told), icon: Arrow, iconHeight: M.S(40)));
            ends -= wide;
        }
        Pair(page, "level", SurvivalResultView.LevelKey, level, y, told == null ? line : M.Button, size, PhoneKit.Gold, View.Rose ? PhoneKit.Gold : PhoneKit.White, c with { W = ends });
        y += high;
        Gauge(page.Parts, "exp", new PhoneRect(c.X + g, y, c.W - 2 * g, bar), View.Share, PhoneMarkup.Text(View.Exp ?? T(SurvivalResultView.MostKey)));
        y += bar + g + step;
        Pair(page, "prestige", SurvivalResultView.PrestigeKey, View.Prestige, y, line, size, Good, PhoneKit.White, c);
        y += line + step;
        Pair(page, "exp earned", SurvivalResultView.ExpKey, View.Earned, y, line, size, Good, PhoneKit.White, c);
    }

    void ShowBonus(string text)
    {
        Sheet.Clear();
        Sheet.Name = Word(SurvivalResultView.LevelKey);
        foreach (var said in PhoneMarkup.Plain(text, PhoneKit.White)) Sheet.Lines.Add(said);
        Sheet.Slot = 0;
        ShowSheet(page, static _ => { });
    }
}
