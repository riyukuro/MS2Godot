using Ms2.Ui.Items;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The masteries laid out for fingers: the tabs with their masteries left, the list in the middle under the level and how far the next one
/// is, the chosen row's page right. The rewards of the levels, and what runes are shown, open in the list's place. What it shows and does
/// is <see cref="MasteryView"/>'s.
/// </summary>
public sealed class PhoneMasteryWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double TreeWidth = 480, ListWidth = 880, CardHigh = 170;
    public const string TitlePicture = "component_v1#export_common_mainmanu@319";
    public static readonly string[] Pictures = [TitlePicture];

    readonly PhoneArea tree, list, page;
    public MasteryView View { get; } = new();
    public override WindowView Shown => View;
    public PhoneArea Tree => tree;
    public PhoneArea List => list;
    public PhoneArea Page => page;
    /// <summary>The list's place shows the rewards of the levels, or the kinds of runes.</summary>
    public bool Turned { get; private set; }

    public PhoneMasteryWindow(PhoneKit kit) : base(kit)
    {
        int left = M.S(TreeWidth), middle = M.S(ListWidth), x = Inside.X + left + M.Gap;
        tree = AddArea("masteries", Inside.X, left, true);
        list = AddArea("list", x, middle, true);
        page = AddArea("page", x + middle + M.Gap, Inside.Right - x - middle - M.Gap, true);
        View.Moved = Changes;
        View.First = () => list.List.Row > 0 && !Turned ? list.List.Scroll.Offset / list.List.Row : kept;
        View.ScrollTo = row => { kept = row; jump = true; Mark(list); };
        Take(View);
    }

    int kept, ways = -1, shown;
    bool jump;

    public override void Start() { SetTitle(T("$s_mastery_dialog_title"), TitlePicture); MarkAll(); }

    void Changes(MasteryChange what)
    {
        if ((what & MasteryChange.Tabs) != 0) Mark(tree);
        if (ways != View.Ways) { ways = View.Ways; Turned = false; }
        if ((what & (MasteryChange.Tabs | MasteryChange.Path | MasteryChange.Rows | MasteryChange.Picked | MasteryChange.Filter)) != 0) Mark(list);
        if ((what & MasteryChange.Page) == 0) return;
        if (shown != (View.Page?.Id ?? 0)) { shown = View.Page?.Id ?? 0; page.List.Scroll.Jump(0); if (PopupName != null) ClosePopup(); }
        Mark(page);
    }

    void Turn()
    {
        if (!Turned) kept = View.First();
        Turned = !Turned;
        jump = true;
        Mark(list);
    }

    protected override void Build(PhoneArea area)
    {
        if (area == tree) BuildTree(); else if (area == list) BuildList(); else if (area == page) BuildPage();
    }

    // ---- the tabs and their masteries

    static readonly string[] tabWords = ["$s_mastery_dialog_main_tab_gathering", "$s_mastery_dialog_main_tab_manufacturing", "$s_mastery_dialog_main_tab_leisure", "$s_mastery_dialog_main_tab_magicScroll"];

    /// <summary>The tab buttons of the movie are the rows of the tree; the sub tab bar is where the first of the tab's masteries stands.</summary>
    public override string GuidePart(string name) => name switch
    {
        "m_manufacturing" => "tab " + Id(1),
        "m_leisure" => "tab " + Id(2),
        "m_subTab" when View.Subs.Count > 0 => "mastery " + Id(0),
        _ => null,
    };

    void BuildTree()
    {
        var rows = new List<(string Name, string Label, bool Low, bool On, bool Waits, Action Tap)>();
        for (int i = 0; i < MasteryView.Tabs; i++)
        {
            int tab = i;
            if (!View.HasTab(i)) continue;
            rows.Add(("tab " + Id(i), T(tabWords[i]), false, i == View.Tab && View.Subs.Count == 0, View.Waits(i), () => View.PickTab(tab)));
            if (i == View.Tab)
                for (int s = 0; s < View.Subs.Count; s++) { int sub = s; rows.Add(("mastery " + Id(s), PhoneMarkup.Text(View.Subs[s]), true, s == View.Sub, false, () => View.PickSub(sub))); }
        }
        var l = tree.List;
        int high = Rows(l, tree.Box.Less(M.Gap), M.Button, rows.Count);
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            int inset = r.Low ? M.S(56) : 0;
            var p = Card(r.Name, new PhoneRect(inset, i * l.Row, l.View.W - inset, high), r.Tap, r.On ? PhoneLook.CardOn : r.Low ? PhoneLook.Card : PhoneLook.CardHead);
            p.Chosen = r.On;
            Kit.Put(p, r.Label, M.S(42), PhoneKit.White, p.Box.X + 2 * M.Gap, p.Box.Y + high / 2, p.Box.W - (r.Waits ? 7 : 4) * M.Gap);
            if (r.Waits) Kit.Put(p, "\u25cf", M.S(40), PhoneKit.Gold, p.Box.Right - 2 * M.Gap, p.Box.Y + high / 2, 3 * M.Gap, align: PhoneAlign.Right);
            l.Parts.Add(p);
        }
        Barred(tree);
    }

    // ---- the list, under the level

    static string SlotWord(int i) => "$s_mastery_dialog_slot_category_" + Id(i + 1);
    static string GradeWord(int i) => "$s_mastery_dialog_grade_category_" + Id(i + 1);

    void BuildList()
    {
        var content = ContentOf(list);
        int g = M.Gap, button = M.S(300), x = content.X + g, room = content.W - button - 3 * g;
        var head = new PhonePart { Name = "level", Kind = PhoneKind.Panel, Look = PhoneLook.Card, Box = new PhoneRect(content.X, content.Y, content.W, M.Button + 2 * g) };
        int middle = head.Box.Y + head.Box.H / 2;
        list.Parts.Add(head);
        if (View.HasPath)
        {
            // how far it is stands beside the level, so that no figure lies over the end of the bar
            var far = Kit.Text("far", PhoneMarkup.Text(View.Gauge is ['$', ..] ? T(View.Gauge) : View.Gauge), M.S(36), PhoneKit.White, x + room, middle - M.S(34), PhoneAlign.Right, room / 2);
            list.Parts.Add(Kit.Text("rank", PhoneMarkup.Text(View.Level), M.S(44), PhoneKit.Gold, x, middle - M.S(34), width: room - room / 2 - g));
            list.Parts.Add(far);
            Gauge(list.Parts, "level", new PhoneRect(x, middle + M.S(8), room, M.S(44)), View.Part, "");
        }
        else
        {
            list.Parts.Add(Kit.Text("gear", T(SlotWord(View.Slot)), M.S(44), PhoneKit.Gold, x, middle - M.S(32), width: room));
            list.Parts.Add(Kit.Text("grade", T(GradeWord(View.Grade)), M.S(40), Soft, x, middle + M.S(32), width: room));
        }
        int ready = 0;
        for (int i = 0; i < View.Path.Count; i++) if (View.HasPath && View.Path.Ready(i)) ready++;
        string word = Turned ? T("$s_mastery_dialog_title") : View.HasPath ? T("$s_achieve_reward") + (ready > 0 ? " (" + Id(ready) + ")" : "") : T("$s_mastery_dialog_slot_category");
        var turn = Kit.Button("turn", new PhoneRect(content.Right - g - button, content.Y + g, button, M.Button), word, Turn, ready > 0 && !Turned ? PhoneLook.Yellow : PhoneLook.Grey, size: M.S(42));
        list.Parts.Add(turn);
        int y = head.Box.Bottom + g;
        var view = new PhoneRect(content.X, y, content.W, FootTop + M.Foot - y);
        if (!Turned) BuildRows(view);
        else if (View.HasPath) BuildPath(list, view, View.Path, View.CanClaim, View.PickReward, T("$s_achieve_reward_accept"));
        else BuildFilter(view);
        if (!jump) return;
        jump = false;
        if (!Turned) list.List.Scroll.Jump(Math.Clamp(kept * list.List.Row, 0, Math.Max(0, list.List.Content - list.List.View.H)));
        else if (View.HasPath) ShowNext(list, View.Path); else list.List.Scroll.Jump(0);
    }

    void BuildRows(PhoneRect view)
    {
        var l = list.List;
        int g = M.Gap, high = Rows(l, view, Math.Max(M.S(CardHigh), M.Tap), View.Rows.Count), pic = high - 2 * g;
        for (int i = 0; i < View.Rows.Count; i++)
        {
            int row = i;
            var r = View.Rows[i];
            var p = Card("row " + Id(r.Id), new PhoneRect(0, i * l.Row, l.View.W, high), () => View.PickRow(row), i == View.Row ? PhoneLook.CardOn : r.Active ? PhoneLook.Card : PhoneLook.Cell);
            p.Key = Id(r.Id);
            p.Chosen = i == View.Row;
            int x = 2 * g, room = l.View.W - 4 * g, y = p.Box.Y;
            uint color = r.Active ? PhoneKit.White : PhoneKit.OffInk;
            if (r.Level > 0) { Kit.Put(p, r.Level.ToString(System.Globalization.CultureInfo.InvariantCulture), M.S(46), r.Active ? PhoneKit.Gold : PhoneKit.OffInk, l.View.W - 2 * g, y + high / 2, M.S(120), align: PhoneAlign.Right); room -= M.S(120) + g; }
            if (r.Icon.Length > 0) { p.Icons.Add(new PhoneIcon(r.Icon, new PhoneRect(g, y + g, pic, pic), r.Active ? 0xffffff : 0x5a5a5au)); x += pic; room -= pic; }
            string state = PhoneMarkup.Text(r.State);
            Kit.Put(p, PhoneMarkup.Text(r.Name), M.S(44), color, x, y + (state.Length > 0 ? high / 2 - M.S(32) : high / 2), room);
            Kit.Put(p, state, M.S(36), r.Active ? Good : PhoneKit.OffInk, x, y + high / 2 + M.S(36), room);
            l.Parts.Add(p);
        }
        Barred(list);
    }

    /// <summary>What runes are shown: the gear they are for, and their grade.</summary>
    void BuildFilter(PhoneRect view)
    {
        var l = list.List;
        l.Clear();
        (l.View, l.Rim) = (view, M.Rim);
        int g = M.Gap, cell = (view.W - 2 * g) / 3, y = 0;
        void Head(string key) { l.Parts.Add(Kit.Text(key, T(key), M.S(42), PhoneKit.Gold, g, y + M.S(35), width: view.W - 2 * g)); y += M.S(70); }
        void Cells(int from, int count, Func<int, bool> has, Func<int, string> name, string part, int on, Action<int> pick)
        {
            int n = 0;
            for (int i = from; i < from + count; i++)
            {
                int k = i;
                if (!has(i)) continue;
                var b = Kit.Button(part + Id(i), new PhoneRect(n % 3 * (cell + g), y + n / 3 * (M.Button + g), cell, M.Button), T(name(i)), () => pick(k), i == on ? PhoneLook.CellOn : PhoneLook.Cell, size: M.S(40));
                b.Chosen = i == on;
                l.Parts.Add(b);
                n++;
            }
            y += (n + 2) / 3 * (M.Button + g);
        }
        if (View.AllSlots)
        {
            Head("$s_mastery_dialog_slot_category_weapon");
            Cells(0, MasteryView.Weapons, static _ => true, SlotWord, "slot ", View.Slot, View.PickSlot);
            Head("$s_mastery_dialog_slot_category_equip");
            Cells(MasteryView.Weapons, MasteryView.Slots - MasteryView.Weapons, static _ => true, SlotWord, "slot ", View.Slot, View.PickSlot);
        }
        else { Head("$s_mastery_dialog_slot_category"); Cells(0, MasteryView.FewSlots, static _ => true, SlotWord, "slot ", View.Slot, View.PickSlot); }
        Head("$s_mastery_dialog_grade_category");
        Cells(0, MasteryView.Grades, View.HasGrade, GradeWord, "grade ", View.Grade, View.PickGrade);
        l.Content = y - g;
        Barred(list);
    }

    // ---- the page of the chosen row

    void BuildPage()
    {
        var l = page.List;
        l.Clear();
        var content = ContentOf(page);
        if (View.Page is not { } p) { l.View = default; Barred(page); return; }
        int g = M.Gap;
        if (p.Kind == MasteryPageKind.Furniture) { BuildThings(l, p, new PhoneRect(content.X, content.Y, content.W, FootTop + M.Foot - content.Y)); return; }
        l.Rim = M.Rim;
        l.View = new PhoneRect(content.X, content.Y, content.W, (View.Crafts ? FootTop - g : FootTop + M.Foot) - content.Y);
        int pic = M.S(150), x = pic + 2 * g, room = l.View.W - x - g, slot = Math.Max(M.S(150), M.Tap), y = pic + g;
        var top = new PhonePart { Name = "name", Kind = PhoneKind.Text, Box = new PhoneRect(0, 0, l.View.W, pic) };
        top.Icons.Add(new PhoneIcon(p.Icon, new PhoneRect(0, 0, pic, pic)));
        Kit.Put(top, PhoneMarkup.Text(p.Name.Length > 0 ? p.Name : p.Gain), M.S(48), PhoneKit.White, x, M.S(50), room);
        if (p.Name.Length > 0) Kit.Put(top, PhoneMarkup.Text(p.Gain), M.S(38), Soft, x, M.S(108), room);
        l.Parts.Add(top);
        if (p.OtherJob) y = Say(l, "job", T("$s_magic_scroll_dialog_crafting_job_warn"), 0xff7f7f, y) + g;
        if (p.About.Length > 0) y = Say(l, "about", p.About, Soft, y) + g;
        if (p.Places.Length > 0)
        {
            y = Head(l, "$s_mastery_dialog_place", y);
            var places = PhoneQuestWindow.Links(p.Places);
            int across = Math.Min(2, places.Count), half = (l.View.W - (across - 1) * g) / Math.Max(1, across);
            for (int i = 0; i < places.Count; i++)
            {
                string address = places[i].Address;
                l.Parts.Add(Kit.Button("place " + Id(i), new PhoneRect(i % 2 * (half + g), y + i / 2 * (M.Tap + g), half, M.Tap), PhoneMarkup.Text(places[i].Name), () => View.Follow(address), size: M.S(38)));
            }
            y += (places.Count + 1) / 2 * (M.Tap + g);
        }
        if (p.Needs.Count > 0)
        {
            y = Head(l, "$s_mastery_dialog_require_item", y);
            for (int i = 0; i < p.Needs.Count; i++)
            {
                var need = ItemAt("need " + Id(i), new PhoneRect(i * (slot + 2 * g), y, slot, slot), p.Needs[i].Item, page, "needs");
                l.Parts.Add(need);
                l.Parts.Add(Kit.Text("have " + Id(i), PhoneMarkup.Text(p.Needs[i].Count).Replace('\n', ' '), M.S(36), p.Needs[i].Enough ? PhoneKit.White : 0xff7f7f, need.Box.X + g, y + slot + M.S(28), width: slot));
            }
            y += slot + M.S(56) + g;
        }
        if (p.Results.Count > 0)
        {
            y = Head(l, "$s_mastery_dialog_reward", y);
            for (int i = 0; i < p.Results.Count; i++) l.Parts.Add(ItemAt("result " + Id(i), new PhoneRect(i * (slot + 2 * g), y, slot, slot), p.Results[i], page, "results"));
            y += slot + g;
        }
        if (View.Crafts && T(p.Kind == MasteryPageKind.Rune ? "$s_magic_scroll_dialog_crafting_warn" : "$s_mastery_dialog_crafting_warn") is { Length: > 0 } warn) y = Say(l, "warn", warn, Soft, y) + g;
        l.Content = Math.Max(0, y - g);
        Barred(page);
        if (!View.Crafts) return;
        bool rune = p.Kind == MasteryPageKind.Rune;
        int ok = Math.Min(M.S(460), content.W / 2);
        page.Parts.Add(Kit.Text("cost", T(rune ? "$s_mastery_dialog_crafting_magic_scroll_meso" : "$s_mastery_dialog_crafting_meso"), M.S(38), Soft, content.X + g, FootTop + M.S(44), width: content.W - ok - 3 * g));
        page.Parts.Add(Kit.Text("sum", Number(p.Meso), M.S(48), PhoneKit.Gold, content.X + g, FootTop + M.S(104), width: content.W - ok - 3 * g));
        page.Parts.Add(Kit.Button("craft", new PhoneRect(content.Right - ok, FootTop, ok, M.Foot), T(rune ? "$s_mastery_dialog_craft_magic_scroll" : "$s_mastery_dialog_craft"), View.PickCraft, PhoneLook.Yellow,
            p.CanCraft ? null : T("$s_mastery_dialog_require_item"), M.S(46)));
    }

    int Head(PhoneList l, string key, int y)
    {
        l.Parts.Add(Kit.Text(key, T(key), M.S(40), PhoneKit.Gold, M.Gap, y + M.S(30), width: l.View.W - 2 * M.Gap));
        return y + M.S(66);
    }

    int Say(PhoneList l, string name, string html, uint color, int y)
    {
        foreach (string line in PhoneMarkup.Text(html).Split('\n')) y = line.Length == 0 ? y + M.S(20) : Kit.Paragraph(l.Parts, name + " " + Id(y), [new PhoneRun(line, color)], M.S(38), M.Gap, y, l.View.W - 2 * M.Gap);
        return y;
    }

    /// <summary>The furniture of a kind; what the house has no level for is dark.</summary>
    void BuildThings(PhoneList l, MasteryPage p, PhoneRect view)
    {
        int g = M.Gap, columns = Math.Max(1, (view.W + g) / (M.S(170) + g)), cell = (view.W + g) / columns - g;
        Rows(l, view, cell, (p.Things.Count + columns - 1) / columns);
        for (int i = 0; i < p.Things.Count; i++)
        {
            var thing = p.Things[i];
            var c = Card("thing " + Id(thing.Id), new PhoneRect(i % columns * (cell + g), i / columns * l.Row, cell, cell), () => ShowThing(thing), PhoneLook.Slot);
            c.Icons.Add(new PhoneIcon(thing.Icon, c.Box.Less(M.S(12)), thing.Locked ? 0x5a5a5au : 0xffffff));
            l.Parts.Add(c);
        }
        Barred(page);
    }

    void ShowThing(MasteryThing thing)
    {
        if (View.Tip("housingSlot", thing.Id) is not IReadOnlyDictionary<string, object> tip) return;
        Sheet.Clear();
        ItemSheet.Fill(Sheet, tip, "", "");
        Sheet.Slot = 0;
        ShowSheet(page, s => s.Icons.Add(new PhoneIcon(thing.Icon, s.Box.Less(M.S(10)))));
    }
}
