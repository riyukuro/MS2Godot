using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The level-up guide laid out for fingers: the rewards of the levels left, where those of an event take their place when they are asked
/// for, and what there is to do at the chosen level right. What it shows and what a tap does is <see cref="LevelUpGuideView"/>'s, as for
/// the window with a mouse.
/// </summary>
public sealed class PhoneLevelUpGuideWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2640;
    const double PathWidth = 1080;
    public const string TitlePicture = "component_v1#export_common_mainmanu@190";
    public static readonly string[] Pictures = [TitlePicture];
    static readonly string[] kindWords = ["$s_levelup_guide_contents_etc", "$s_levelup_guide_contents_boss", "$s_levelup_guide_contents_dungeon"];

    readonly PhoneArea path, list;
    public LevelUpGuideView View { get; } = new();
    public override WindowView Shown => View;
    public PhoneArea Path => path;
    public PhoneArea List => list;
    /// <summary>The rewards of the event show, not those of the levels.</summary>
    public bool OnEvent { get; private set; }

    public PhoneLevelUpGuideWindow(PhoneKit kit) : base(kit)
    {
        int left = M.S(PathWidth);
        path = AddArea("rewards", Inside.X, left, true);
        list = AddArea("contents", Inside.X + left + M.Gap, Inside.W - left - M.Gap, true);
        View.Moved = Changes;
        Take(View);
    }

    public override void Start() { SetTitle(T("$s_levelup_guide_title"), TitlePicture); MarkAll(); }

    bool jump = true;
    int filled;
    void Changes(GuideChange what)
    {
        if ((what & (GuideChange.Path | GuideChange.Event)) != 0) Mark(path);
        if ((what & GuideChange.Contents) == 0) return;
        if (filled != View.Filled)
        {
            filled = View.Filled;
            list.List.Scroll.Jump(0);
            if (PopupName != null) ClosePopup();
        }
        Mark(list);
    }

    void Turn(bool toEvent)
    {
        if (OnEvent == toEvent) return;
        (OnEvent, jump) = (toEvent, true);
        Mark(path);
    }

    protected override void Build(PhoneArea area) { if (area == path) BuildRewards(); else if (area == list) BuildContents(); }

    void BuildRewards()
    {
        var content = ContentOf(path);
        int y = content.Y;
        if (View.HasEvent)
        {
            Kit.TabRow(path.Parts, "whose", new PhoneRect(content.X, y, content.W, M.Foot),
                [new("levels", T("$s_achieve_reward"), () => Turn(false)), new("event", T("$s_levelup_boost_title"), () => Turn(true))], OnEvent ? 1 : 0, M.S(42));
            y += M.Foot + M.Gap;
        }
        else OnEvent = false;
        var view = new PhoneRect(content.X, y, content.W, FootTop + M.Foot - y);
        string take = T("$s_levelup_guide_receive_reward");
        if (OnEvent) BuildPath(path, view, View.Event, View.CanTakeEvent, View.PickEventReward, take);
        else BuildPath(path, view, View.Path, View.CanTake, View.PickReward, take, View.PickLevel, View.IsChosen, T("$s_levelup_guide_1lv"));
        var of = OnEvent ? View.Event : View.Path;
        if (!jump || of.Count == 0) return;
        jump = false;
        ShowNext(path, of, OnEvent ? 0 : 1);
    }

    void BuildContents()
    {
        var content = ContentOf(list);
        int g = M.Gap, y = content.Y, head = M.S(100);
        list.Parts.Add(Kit.Text("range", PhoneMarkup.Text(View.Title), M.S(44), PhoneKit.Gold, content.X + g, y + M.S(38), width: content.W - 2 * g));
        y += head;
        // what is ticked shows
        int X(int i, int of) => i * (content.W + g) / of;
        for (int i = 0; i < LevelUpGuideView.Kinds; i++)
        {
            int kind = i;
            bool on = View.Shows(i);
            var b = Kit.Button("kind " + Id(i), new PhoneRect(content.X + X(i, LevelUpGuideView.Kinds), y, X(i + 1, LevelUpGuideView.Kinds) - g - X(i, LevelUpGuideView.Kinds), M.Foot), (on ? "\u2713 " : "") + T(kindWords[i]), () => View.PickKind(kind), on ? PhoneLook.CellOn : PhoneLook.Cell, size: M.S(42));
            b.Chosen = on;
            list.Parts.Add(b);
        }
        y += M.Foot + g + M.S(12);      // the light round a ticked one stays off the list
        var l = list.List;
        int pic = Math.Max(M.S(150), M.Tap), columns = content.W >= M.S(1300) ? 3 : 2;
        int high = Rows(l, new PhoneRect(content.X, y, content.W, FootTop + M.Foot - y), pic + 2 * g, (View.Contents.Count + columns - 1) / columns);
        for (int i = 0; i < View.Contents.Count; i++)
        {
            var c = View.Contents[i];
            var p = Card("content " + Id(c.Id), new PhoneRect(X(i % columns, columns), i / columns * l.Row, X(i % columns + 1, columns) - g - X(i % columns, columns), high), () => ShowContent(c));
            p.Icons.Add(new PhoneIcon(c.Image, new PhoneRect(p.Box.X + g, p.Box.Y + (high - pic) / 2, pic, pic)) { Cut = true });
            int x = p.Box.X + pic + 2 * g, room = p.Box.Right - g - x;
            var (lines, size) = Kit.Fit(PhoneMarkup.Text(c.Label).Replace('\n', ' '), M.S(40), room, high - 2 * g, 3);
            for (int n = 0; n < lines.Length; n++) Kit.Put(p, lines[n], size, PhoneKit.White, x, p.Box.Y + high / 2 + (2 * n - lines.Length + 1) * PhoneKit.LinePitch(size) / 2, room, cut: true);
            l.Parts.Add(p);
        }
        Barred(list);
    }

    /// <summary>What there is about a thing to do, and the button that opens its window or the map.</summary>
    void ShowContent(GuideContent c)
    {
        Sheet.Clear();
        Sheet.Slot = 0;
        Sheet.Name = PhoneMarkup.Text(c.Label).Replace('\n', ' ');
        Sheet.Under = T(kindWords[Math.Clamp(c.Kind, 0, kindWords.Length - 1)]);
        if (View.ContentTip(c.Id) is { } tip)
        {
            if (tip.TryGetValue("text", out var value) && value is string text)
                foreach (string line in PhoneMarkup.Text(text).Split('\n', StringSplitOptions.RemoveEmptyEntries)) Sheet.Lines.Add(new PhoneLine(PhoneLineKind.Main, line, PhoneKit.White));
            if (tip.TryGetValue("ranks", out var ranks) && ranks is List<object> { Count: > 0 } list && list[0] is IDictionary<string, object> rank && rank.TryGetValue("level", out var level) && level is string say)
                Sheet.Lines.Add(new PhoneLine(PhoneLineKind.Small, PhoneMarkup.Text(say), Soft));
            foreach (var (icon, name) in View.ContentItems(c.Id)) Sheet.Lines.Add(new PhoneLine(PhoneLineKind.Main, PhoneMarkup.Text(name), PhoneKit.White, icon: icon));
        }
        if (c.Opens) Sheet.Main = new("open", T("$s_ms2godot_bag_open"), () => { ClosePopup(); if (IndexOf(c.Id) is >= 0 and var row) View.PickContent(row); }, Look: PhoneLook.Yellow);
        ShowSheet(this.list, p => p.Icons.Add(new PhoneIcon(c.Image, p.Box.Less(M.S(10))) { Cut = true }));
    }

    int IndexOf(int id) { for (int i = 0; i < View.Contents.Count; i++) if (View.Contents[i].Id == id) return i; return -1; }
}
