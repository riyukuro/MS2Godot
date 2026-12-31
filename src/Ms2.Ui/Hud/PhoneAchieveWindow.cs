using Ms2.Ui.Items;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The trophies laid out for fingers: the categories left, the last trophies or the list right, the search in the title bar. What it shows
/// and what a tap does is <see cref="AchieveView"/>'s, as for the window with a mouse.
/// </summary>
public sealed class PhoneAchieveWindow : PhoneProgressWindow
{
    /// <summary>The width the layout needs at the reference height, between the safe edges.</summary>
    public const int LayoutWidth = 2360;
    const double TreeWidth = 560, ButtonWidth = 330, CardHigh = 300, Picture = 176;
    public const string TitlePicture = "component_v1#export_common_mainmanu@60";
    /// <summary>The pictures the window needs, loaded before it opens.</summary>
    public static readonly string[] Pictures = [TitlePicture];

    readonly PhoneArea tree, list;
    public AchieveView View { get; } = new();
    public override WindowView Shown => View;
    public PhoneArea Tree => tree;
    public PhoneArea List => list;

    public PhoneAchieveWindow(PhoneKit kit) : base(kit)
    {
        int left = M.S(TreeWidth);
        tree = AddArea("categories", Inside.X, left, true);
        list = AddArea("list", Inside.X + left + M.Gap, Inside.W - left - M.Gap, true);
        View.Moved = Changes;
        Take(View);
    }

    public override void Start() { SetTitle(T("$s_achieve_title"), TitlePicture); SearchHint = T("$s_achieve_search"); MarkAll(); }

    int filled = -1;
    bool summary;

    void Changes(AchieveChange what)
    {
        if ((what & AchieveChange.Tree) != 0) Mark(tree);
        if ((what & (AchieveChange.Page | AchieveChange.Rows)) != 0)
        {
            tops = null;
            if (filled != View.Filled || summary != View.OnSummary)
            {
                if (PopupName != null) ClosePopup();
                list.List.Scroll.Jump(0);
            }
            (filled, summary) = (View.Filled, View.OnSummary);
        }
        if ((what & AchieveChange.Kinds) != 0) ShowKinds();
        if ((what & (AchieveChange.Page | AchieveChange.Filter)) != 0)
        {
            SearchEdges = View.OnSummary ? default : new PhoneRect(list.Box.X, 0, CloseEdges.X - M.Gap - list.Box.X, M.Button);
            ShowSearch(View.Search, View.Line is { Focused: true });
            Mark(Bar);
            PlacesChanged();
        }
        Mark(list);
    }
    /// <summary>The search field came or went.</summary>
    public Action PlacesChanged = static () => { };

    // ---- the search

    public int SearchTextSize => M.S(42);
    protected override void SearchTapped() => View.Line?.Focus(true);
    protected override void SearchCleared()
    {
        View.SetSearch("");
        if (View.Line is not { Focused: true }) View.PickSearch();
    }
    /// <summary>The field was left: the list is that of what is written in it.</summary>
    public void SearchLeft() { ShowSearch(View.Search, false); if (View.Search != View.Sought) View.PickSearch(); }
    public void SearchTyped() => ShowSearch(View.Search, View.Line is { Focused: true });
    protected override bool LeaveSearch()
    {
        if (View.Line is not { Focused: true } line) return false;
        line.Focus(false);
        return true;
    }

    // ---- the areas

    protected override void Build(PhoneArea area)
    {
        if (area == tree) BuildTree();
        else if (area == list) { if (View.OnSummary) BuildSummary(); else BuildList(); }
    }

    void BuildTree()
    {
        var l = tree.List;
        int high = Rows(l, tree.Box.Less(M.Gap), M.Button, View.Nodes.Count);
        for (int i = 0; i < View.Nodes.Count; i++)
        {
            int row = i, inset = View.Nodes[i].Low ? M.S(56) : 0;
            bool on = i == View.Tab;
            var p = new PhonePart
            {
                Name = "category " + Id(View.Nodes[i].Id), Kind = PhoneKind.Field, Clicks = true, Look = on ? PhoneLook.CardOn : View.Nodes[i].Low ? PhoneLook.Card : PhoneLook.CardHead,
                Box = new PhoneRect(inset, i * l.Row, l.View.W - inset, high), Tap = () => View.PickTab(row), Chosen = on,
            };
            Kit.Put(p, PhoneMarkup.Text(View.Nodes[i].Title), M.S(42), PhoneKit.White, p.Box.X + 2 * M.Gap, p.Box.Y + p.Box.H / 2, p.Box.W - 4 * M.Gap);
            l.Parts.Add(p);
        }
        Barred(tree);
    }

    // ---- the last trophies

    void BuildSummary()
    {
        var content = ContentOf(list);
        int g = M.Gap, cell = (content.W - 3 * g) / 4;
        (string Label, int Score)[] scores =
        [
            ("$s_achieve_title", View.Score), ("$s_achieve_summaryTrophy_cb", View.Scores[0]), ("$s_achieve_summaryTrophy_ad", View.Scores[1]), ("$s_achieve_summaryTrophy_lf", View.Scores[2]),
        ];
        for (int i = 0; i < scores.Length; i++)
        {
            var p = new PhonePart { Name = "score " + Id(i), Kind = PhoneKind.Panel, Look = PhoneLook.Card, Box = new PhoneRect(content.X + i * (cell + g), content.Y, cell, M.Foot), Row = "scores" };
            Kit.Put(p, T(scores[i].Label), M.S(38), Soft, p.Box.X + cell / 2, p.Box.Y + M.S(46), cell - 2 * g, align: PhoneAlign.Middle);
            Kit.Put(p, Number(scores[i].Score), M.S(50), PhoneKit.Gold, p.Box.X + cell / 2, p.Box.Y + M.S(110), cell - 2 * g, align: PhoneAlign.Middle);
            list.Parts.Add(p);
        }
        int y = content.Y + M.Foot + g, head = M.S(84);
        list.Parts.Add(Kit.Text("recent", T("$s_achieve_summaryTrophy_recentTrophy"), M.S(44), PhoneKit.Gold, content.X + g, y + M.S(28), width: content.W - 2 * g));
        var l = list.List;
        int high = Rows(l, new PhoneRect(content.X, y + head, content.W, content.Bottom + M.Gap + M.Foot - y - head), M.S(200), (View.Clears.Count + 1) / 2), wide = (content.W - g) / 2, pic = M.S(150);
        for (int i = 0; i < View.Clears.Count; i++)
        {
            int n = i;
            var c = View.Clears[i];
            var p = Card("clear " + Id(i), new PhoneRect(i % 2 * (wide + g), i / 2 * l.Row, wide, high), () => View.PickClear(n), PhoneLook.Card);
            p.Key = Id(c.Id);
            p.Icons.Add(new PhoneIcon(c.Icon, new PhoneRect(p.Box.X + g, p.Box.Y + (high - pic) / 2, pic, pic)));
            int x = p.Box.X + pic + 3 * g, room = p.Box.Right - 2 * g - x;
            double date = Kit.Put(p, c.Date, M.S(34), Soft, p.Box.Right - 2 * g, p.Box.Y + M.S(166), room, align: PhoneAlign.Right);
            Kit.Put(p, PhoneMarkup.Text(c.Title), M.S(44), PhoneKit.White, x, p.Box.Y + M.S(42), room);
            Kit.Put(p, PhoneMarkup.Text(c.Desc), M.S(36), Soft, x, p.Box.Y + M.S(104), room, cut: true);
            Kit.Put(p, GradeWord(c.Grade), M.S(34), PhoneKit.Gold, x, p.Box.Y + M.S(166), room - date - g);
            l.Parts.Add(p);
        }
        Barred(list);
    }

    string GradeWord(int grade) => "\u2605 " + Id(grade);

    // ---- the list

    int[] tops;
    int firstRow, lastRow;
    int CardHeight => Math.Max(M.S(CardHigh), M.Button + M.Foot + 3 * M.Gap);

    /// <summary>The top of every row; the closed ones are alike, so only the open ones are read for it.</summary>
    int[] Tops()
    {
        if (tops != null) return tops;
        var t = new int[View.Count + 1];
        int card = CardHeight + M.Gap;
        for (int i = 0; i < View.Count; i++) t[i + 1] = t[i] + card + (View.IsOpen(i) ? DetailHeight(View.RowOf(i)) + M.Gap : 0);
        return tops = t;
    }
    int RowAt(int y)
    {
        int at = Array.BinarySearch(Tops(), y);
        return Math.Clamp(at >= 0 ? at : ~at - 1, 0, Math.Max(0, View.Count - 1));
    }
    /// <summary>Only the rows in the view, and as many above and below it, have parts: all trophies are more than a thousand.</summary>
    (int First, int Last) Near()
    {
        int at = list.List.Scroll.Offset, view = list.List.View.H;
        return (RowAt(Math.Max(0, at - view)), RowAt(at + 2 * view));
    }
    /// <summary>The list moved, by itself or under the finger: the next rows are laid out before the last of them comes into the view.</summary>
    protected override void Rolled(PhoneArea area)
    {
        if (area != list || View.OnSummary || list.Stale || View.Count == 0) return;
        int at = list.List.Scroll.Offset, half = list.List.View.H / 2;
        if ((firstRow == 0 || at - half >= Tops()[firstRow]) && (lastRow == View.Count - 1 || at + list.List.View.H + half <= Tops()[lastRow + 1])) return;
        Mark(list);
    }

    void BuildList()
    {
        var content = ContentOf(list);
        int g = M.Gap, kinds = M.S(520), many = View.ManyShown ? M.S(330) + g : 0;
        var top = new PhoneRect(content.X, content.Y, content.W, M.Foot);
        if (View.HasFilter)
        {
            var tabs = new PhoneKit.Cell[AchieveView.Filters];
            for (int i = 0; i < tabs.Length; i++) { int f = i; tabs[i] = new("filter " + Id(i), T(AchieveView.FilterLabel(i)), () => View.PickFilter(f)); }
            Kit.TabRow(list.Parts, "filters", top with { W = top.W - kinds - many - g }, tabs, View.Filter, M.S(42));
        }
        else if (View.Tab < View.Nodes.Count)
            list.Parts.Add(Kit.Text("heading", View.Nodes[View.Tab].Label, M.Big, PhoneKit.Gold, top.X + g, top.Y + top.H / 2, width: top.W - kinds - many - 3 * g));
        list.Parts.Add(Kit.Button("kinds", new PhoneRect(top.Right - kinds, top.Y, kinds, top.H), T("$s_achieve_reward_filter_button"), View.OpenKinds, size: M.S(42)));
        if (View.ManyShown)
            list.Parts.Add(Kit.Button("many", new PhoneRect(top.Right - kinds - many, top.Y, many - g, top.H), T(View.ManyText), View.PickMany, PhoneLook.Yellow, View.CanMany ? null : T(NoReward), M.S(42)));
        var l = list.List;
        l.Clear();
        int y = top.Bottom + g + M.Rim;
        l.View = new PhoneRect(content.X, y, content.W, FootTop + M.Foot - y);
        (l.Row, l.Rim) = (0, M.Rim);
        l.Content = Math.Max(0, Tops()[View.Count] - g);
        Barred(list);
        if (View.Count == 0)
        {
            list.Parts.Add(Kit.Text("nothing", PhoneMarkup.Text(T(View.EmptyText)), M.S(46), Soft, l.View.X + l.View.W / 2, l.View.Y + l.View.H / 2, PhoneAlign.Middle, l.View.W - 4 * g));
            return;
        }
        (firstRow, lastRow) = Near();
        for (int i = firstRow; i <= lastRow; i++) BuildRow(l, i, Tops()[i]);
    }

    int RowOfId(int id)
    {
        for (int i = firstRow; i <= lastRow && i < View.Count; i++) if (View.IdOf(i) == id) return i;
        return -1;
    }

    /// <summary>A trophy: a card that a tap opens and shuts, with its picture, what it asks for, how far it is and what it gives; its mark and
    /// its reward at the right.</summary>
    void BuildRow(PhoneList l, int row, int y)
    {
        var r = View.RowOf(row);
        int g = M.Gap, high = CardHeight, button = Math.Max(M.S(ButtonWidth), M.Tap), pic = M.S(Picture), width = l.View.W - button - g, id = r.Id;
        string key = Id(id);
        var p = Card("trophy " + key, new PhoneRect(0, y, width, high), () => View.PickOpen(RowOfId(id)), View.IsOpen(row) ? PhoneLook.CardOn : PhoneLook.Card);
        p.Key = key;
        int x = pic + 3 * g, right = width - 2 * g, room = right - x;
        p.Icons.Add(new PhoneIcon(r.Icon, new PhoneRect(g, y + M.S(26), pic, pic)));
        Kit.Put(p, GradeWord(r.Grade) + (r.Grades.Count > 0 ? " / " + Id(r.Grades.Count) : ""), M.S(38), PhoneKit.Gold, g + pic / 2, y + high - M.S(50), pic, align: PhoneAlign.Middle);
        int name = room;
        if (r.Done) name -= (int)Math.Ceiling(Kit.Put(p, r.Date, M.S(36), Good, right, y + M.S(44), room / 2, align: PhoneAlign.Right)) + g;
        Kit.Put(p, PhoneMarkup.Text(r.Name), M.S(46), PhoneKit.White, x, y + M.S(44), name);
        var (lines, size) = Kit.Fit(PhoneMarkup.Text(r.Desc).Replace('\n', ' '), M.S(36), room, M.S(96), 2);
        for (int i = 0; i < lines.Length; i++) Kit.Put(p, lines[i], size, Soft, x, y + M.S(lines.Length == 1 ? 118 : 98) + i * PhoneKit.LinePitch(size), room, cut: true);
        PhoneRect bar = new PhoneRect(x, y + M.S(172), room, M.S(42));
        BuildReward(p, r, x, y + high - M.S(44), room);
        l.Parts.Add(p);
        if (!r.Done) Gauge(l.Parts, key, bar, r.Part, r.Progress.Length > 0 ? PhoneMarkup.Text(r.Progress) : Number(r.Count) + " / " + Number(r.Goal));
        var mark = Kit.Button("mark " + key, new PhoneRect(width + g, y, button, (high - g) / 2), T(AchieveView.FilterLabel(3)), () => View.PickMark(RowOfId(id)), r.Marked ? PhoneLook.CellOn : PhoneLook.Cell, size: M.S(38));
        mark.Key = r.Marked ? "on" : "off";
        l.Parts.Add(mark);
        string claim = T("$s_achieve_reward_accept");
        if (r.Waiting > 1) claim += " (" + Id(r.Waiting) + ")";
        string why = View.CanClaim(row) ? null : r.Waiting > 0 ? T("$s_ms2godot_shop_wait") : T(NoReward);
        l.Parts.Add(Kit.Button("claim " + key, new PhoneRect(width + g, y + high - (high - g) / 2, button, (high - g) / 2), claim, () => View.PickClaim(RowOfId(id)), PhoneLook.Yellow, why, M.S(42)));
        if (View.IsOpen(row)) BuildDetail(l, row, r, y + high + g);
    }
    /// <summary>Said by the button of a trophy whose reward is not reached.</summary>
    public const string NoReward = "$s_ms2godot_trophy_no_reward";

    void BuildReward(PhonePart p, AchieveRow r, int x, int y, int room)
    {
        int box = M.S(40), at = x;
        foreach (var c in r.Colors)
        {
            p.Icons.Add(new PhoneIcon(PhoneIcon.Fill, new PhoneRect(at, y - box / 2, box, box), (c.Second ?? c.Color) & 0xffffff));
            at += box + M.S(6);
        }
        if (at > x) at += M.Gap - M.S(6);
        Kit.Put(p, PhoneMarkup.Text(r.Reward), M.S(36), Good, at, y, room - (at - x));
    }

    // ---- what an open trophy shows

    int Line => M.S(58);
    int GradeSize => Math.Max(M.S(150), M.Tap);
    int DetailHeight(AchieveRow r) => 2 * M.Gap + r.Conditions.Count * Line + r.Needs.Count * (M.Tap + M.Gap) + (r.Conditions.Count > 0 ? M.Gap : 0) + r.Links.Count * (M.Tap + M.Gap) + (r.Item != 0 ? M.Tap + M.Gap : 0) + GradeSize;

    void BuildDetail(PhoneList l, int row, AchieveRow r, int y)
    {
        int g = M.Gap, width = l.View.W, id = r.Id;
        string key = Id(id);
        l.Parts.Add(new PhonePart { Name = "details " + key, Kind = PhoneKind.Panel, Look = PhoneLook.Field, Box = new PhoneRect(0, y, width, DetailHeight(r)) });
        y += g;
        for (int i = 0; i < r.Conditions.Count; i++, y += Line)
            l.Parts.Add(Kit.Text("condition " + key + " " + Id(i), (r.Conditions[i].Done ? "\u2713 " : "\u00b7 ") + PhoneMarkup.Text(r.Conditions[i].Text), M.S(38), r.Conditions[i].Done ? Good : PhoneKit.OnCell, 2 * g, y + Line / 2, width: width - 4 * g));
        if (r.Conditions.Count > 0) y += g;
        for (int i = 0; i < r.Links.Count; i++, y += M.Tap + g)
        {
            string address = r.Links[i].Address;
            l.Parts.Add(Kit.Button("link " + key + " " + Id(i), new PhoneRect(g, y, width - 2 * g, M.Tap), PhoneMarkup.Text(r.Links[i].Name), () => View.Follow(address), size: M.S(38)));
        }
        for (int i = 0; i < r.Needs.Count; i++, y += M.Tap + g)
        {
            int n = i;
            var need = r.Needs[i];
            var p = Card("need " + key + " " + Id(i), new PhoneRect(g, y, width - 2 * g, M.Tap), () => View.PickNeed(RowOfId(id), n), PhoneLook.Card);
            p.Key = Id(need.Id);
            Kit.Put(p, (need.Done ? "\u2713 " : "") + PhoneMarkup.Text(need.Name) + "  " + GradeWord(need.Grade), M.S(40), need.Done ? Good : PhoneKit.White, p.Box.X + 2 * g, p.Box.Y + p.Box.H / 2, p.Box.W - 4 * g);
            l.Parts.Add(p);
        }
        if (r.Item != 0)
        {
            var p = Card("reward " + key, new PhoneRect(g, y, width - 2 * g, M.Tap), () => ShowItem(r.Item), PhoneLook.Card);
            Kit.Put(p, PhoneMarkup.Text(r.Reward), M.S(40), Good, p.Box.X + 2 * g, p.Box.Y + p.Box.H / 2, p.Box.W - 4 * g);
            l.Parts.Add(p);
            y += M.Tap + g;
        }
        // nine grades have room side by side
        int size = GradeSize, step = r.Grades.Count > 1 ? Math.Min(size + g, (width - 2 * g - size) / (r.Grades.Count - 1)) : 0;
        for (int i = 0; i < r.Grades.Count; i++)
        {
            var grade = r.Grades[i];
            var p = Card("grade " + key + " " + Id(grade.Grade), new PhoneRect(g + i * step, y, size, size), () => ShowGrade(id, grade.Grade), PhoneLook.Slot);
            p.Row = "grades " + key;
            int pic = size - M.S(24);
            p.Icons.Add(new PhoneIcon(r.Icon, new PhoneRect(p.Box.X + (size - pic) / 2, y + (size - pic) / 2, pic, pic), grade.Done ? PhoneKit.White : 0x5a5a5au));
            p.Texts.Add(new PhoneText(Id(grade.Grade), M.S(44), grade.Marked ? PhoneKit.Gold : PhoneKit.White, p.Box.Right - M.S(16), p.Box.Bottom - M.S(32), PhoneAlign.Right, Math.Max(1, M.S(4))));
            l.Parts.Add(p);
        }
    }

    // ---- the panels over the list

    void ShowGrade(int id, int grade)
    {
        if (View.GradeTip(id, grade) is not { } tip) return;
        string S(string key) => tip.TryGetValue(key, out var v) && v is string s ? PhoneMarkup.Text(s) : "";
        Sheet.Clear();
        (Sheet.Name, Sheet.Under, Sheet.Limit) = (S("title"), GradeWord(grade), S("state"));
        foreach (string line in S("desc").Split('\n')) if (line.Length > 0) Sheet.Lines.Add(new PhoneLine(PhoneLineKind.Main, line, PhoneKit.White));
        if (S("reward") is { Length: > 0 } reward) foreach (string line in reward.Split('\n')) if (line.Length > 0) Sheet.Lines.Add(new PhoneLine(PhoneLineKind.Main, line, Good) { Parted = true });
        ShowPicture(S("imgPath"));
    }

    void ShowItem(int id)
    {
        if (View.ItemTip(id) is not IReadOnlyDictionary<string, object> { Count: > 0 } tip) return;
        Sheet.Clear();
        ItemSheet.Fill(Sheet, tip, "", "");
        ShowPicture(tip.TryGetValue("slot", out var s) && s is IReadOnlyDictionary<string, object> slot && slot.TryGetValue("iconPath", out var i) ? i as string : tip.TryGetValue("iconPath", out var p) ? p as string : null);
    }

    void ShowPicture(string picture) => ShowSheet(list, p => { if (!string.IsNullOrEmpty(picture)) p.Icons.Add(new PhoneIcon(picture, p.Box.Less(M.S(10)))); });

    const string KindsPopup = "kinds";

    void ShowKinds()
    {
        if (!View.KindsOpen) { if (PopupName == KindsPopup) ClosePopup(); return; }
        if (PopupName == KindsPopup) { Mark(Popup); return; }
        OpenPopup(KindsPopup, new PhoneRect(0, 0, M.Screen.Width, M.Screen.Height), BuildKinds);
    }
    protected override void PopupClosed() => View.CloseKinds();

    /// <summary>The kinds of rewards in three columns, the global client's 13 in four; all of them first.</summary>
    void BuildKinds()
    {
        int[] kinds = View.KindRows;
        int columns = kinds.Length > 9 ? 4 : 3, rows = (kinds.Length + columns - 1) / columns + 1;
        int g = M.Gap, head = M.S(80), pitch = M.Button + g, w = Math.Min(M.S(columns * 550 + 400), Inside.W), h = head + rows * pitch + g + M.Foot + 2 * g;
        var box = PopupPanel(Inside.X + (Inside.W - w) / 2, Math.Max(Inside.Y, (M.Screen.Height - h) / 2), w, h);
        Popup.Parts.Add(Kit.Text("title", T("$s_achieve_reward_title"), M.S(46), PhoneKit.Gold, box.X + box.W / 2, box.Y + head / 2, PhoneAlign.Middle, box.W));
        int each = (box.W - (columns - 1) * g) / columns, y = box.Y + head;
        Popup.Parts.Add(Tick("all", new PhoneRect(box.X, y, box.W, M.Button), AchieveView.AllLabel, View.AllTicked, View.TickAll));
        for (int i = 0; i < kinds.Length; i++)
        {
            int kind = kinds[i];
            Popup.Parts.Add(Tick(Id(kind), new PhoneRect(box.X + i % columns * (each + g), y + (i / columns + 1) * pitch, each, M.Button), AchieveView.KindLabel(kind), View.Ticked(kind), () => View.Tick(kind)));
        }
        Kit.ButtonRow(Popup.Parts, "kinds foot", new PhoneRect(box.X, box.Bottom - M.Foot, box.W, M.Foot),
        [
            new("kinds cancel", T("$s_achieve_reward_filter_cancel"), View.CloseKinds),
            new("kinds ok", T("$s_achieve_reward_filter_ok"), View.SetKinds, View.CanSetKinds ? null : T("$s_achieve_reward_title"), Look: PhoneLook.Yellow),
        ], M.Big);
    }

    PhonePart Tick(string name, PhoneRect box, string label, bool on, Action tap)
    {
        var p = Kit.Button("kind " + name, box, T(label), tap, on ? PhoneLook.CellOn : PhoneLook.Cell, size: M.S(42));
        p.Key = on ? "on" : "off";
        return p;
    }
}
