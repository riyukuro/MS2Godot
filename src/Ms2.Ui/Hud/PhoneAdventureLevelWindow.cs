using System.Globalization;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The adventure level laid out for fingers: the level and its rewards left, the missions of the week and the abilities right. What it shows
/// and what a tap does is <see cref="AdventureLevelView"/>'s, as for the window with a mouse.
/// </summary>
public sealed class PhoneAdventureLevelWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double PathWidth = 900, CardHigh = 220, ButtonWidth = 270, CellWide = 210;
    public const string TitlePicture = "component_v1#export_common_mainmanu@530";
    public static readonly string[] Pictures = [TitlePicture];

    readonly PhoneArea path, list;
    public AdventureLevelView View { get; } = new();
    public override WindowView Shown => View;
    public PhoneArea Path => path;
    public PhoneArea List => list;

    public PhoneAdventureLevelWindow(PhoneKit kit) : base(kit)
    {
        int left = M.S(PathWidth);
        path = AddArea("rewards", Inside.X, left, true);
        list = AddArea("missions", Inside.X + left + M.Gap, Inside.W - left - M.Gap, true);
        View.Moved = Changes;
        Take(View);
    }

    public override void Start() { SetTitle(T("$s_adventure_level_dialog_title"), TitlePicture); MarkAll(); }

    bool placed;
    void Changes(AdventureChange what)
    {
        if ((what & (AdventureChange.Path | AdventureChange.Level)) != 0) Mark(path);
        if ((what & (AdventureChange.Abilities | AdventureChange.Missions)) != 0) Mark(list);
    }

    protected override void Build(PhoneArea area)
    {
        if (area == path) BuildLevel(); else if (area == list) BuildMissions();
    }

    void BuildLevel()
    {
        var content = ContentOf(path);
        var head = new PhonePart { Name = "level", Kind = PhoneKind.Panel, Look = PhoneLook.Card, Box = new PhoneRect(content.X, content.Y, content.W, M.S(150)) };
        int room = content.W - 4 * M.Gap;
        Kit.Put(head, "Lv. " + Id(View.Level), M.S(46), PhoneKit.Gold, content.X + 2 * M.Gap, content.Y + M.S(44), room);
        path.Parts.Add(head);
        Gauge(path.Parts, "level", new PhoneRect(content.X + 2 * M.Gap, content.Y + M.S(84), room, M.S(46)), View.Part, (100 * View.Part).ToString("0.00", CultureInfo.InvariantCulture) + " %");
        int y = head.Box.Bottom + M.Gap;
        BuildPath(path, new PhoneRect(content.X, y, content.W, FootTop + M.Foot - y), View.Path, View.CanTake, View.PickReward, T("$s_levelup_guide_receive_reward"));
        if (placed || View.Path.Count == 0) return;
        placed = true;
        ShowNext(path, View.Path);
    }

    /// <summary>The missions, then the abilities in rows of cells, all in one list that swipes.</summary>
    void BuildMissions()
    {
        var content = ContentOf(list);
        var l = list.List;
        l.Clear();
        l.Rim = M.Rim;
        int g = M.Gap, head = M.S(80), y = 0;
        l.View = new PhoneRect(content.X, content.Y, content.W, FootTop + M.Foot - content.Y);
        if (View.Missions.Count > 0)
        {
            l.Parts.Add(Kit.Text("missions", T("$s_adventure_level_weekly_mission_title"), M.S(44), PhoneKit.Gold, g, y + head / 2, width: l.View.W - 2 * g));
            y += head;
            int high = Math.Max(M.S(CardHigh), M.Tap + 2 * g);
            for (int i = 0; i < View.Missions.Count; i++, y += high + g) BuildMission(l, View.Missions[i], y, high);
            var (lines, size) = Kit.Fit(PhoneMarkup.Text(T("$s_adventure_level_weekly_mission_desc")), M.S(36), l.View.W - 2 * g, M.S(110), 2);
            for (int i = 0; i < lines.Length; i++, y += PhoneKit.LinePitch(size)) l.Parts.Add(Kit.Text("note " + Id(i), lines[i], size, Soft, g, y + PhoneKit.LinePitch(size) / 2, width: l.View.W - 2 * g));
            y += g;
        }
        l.Parts.Add(Kit.Text("abilities", T("$s_adventure_level_ability_list_title"), M.S(44), PhoneKit.Gold, g, y + head / 2, width: l.View.W - 2 * g));
        y += head;
        int columns = Math.Max(1, (l.View.W + g) / (M.S(CellWide) + g)), wide = (l.View.W + g) / columns - g, tall = wide + M.S(56), pic = wide - 2 * M.S(20);
        for (int i = 0; i < View.Abilities.Count; i++)
        {
            var a = View.Abilities[i];
            var p = Card("ability " + Id(i), new PhoneRect(i % columns * (wide + g), y + i / columns * (tall + g), wide, tall), () => ShowText(View.AbilityTip(a.Id), list, a.Icon), a.Locked ? PhoneLook.Cell : PhoneLook.CardOn);
            p.Key = Id((int)a.Id);
            var at = new PhoneRect(p.Box.X + M.S(20), p.Box.Y + M.S(16), pic, pic);
            p.Icons.Add(new PhoneIcon(a.Icon, at, a.Locked ? 0x5a5a5au : 0xffffff));
            string strong = "+" + a.Percent.ToString("0.0", CultureInfo.InvariantCulture) + "%";
            Kit.Put(p, a.Locked ? PhoneMarkup.Text(a.Label) : strong, M.S(36), a.Locked ? Soft : PhoneKit.Gold, p.Box.X + wide / 2, p.Box.Bottom - M.S(34), wide - g, align: PhoneAlign.Middle);
            l.Parts.Add(p);
        }
        l.Content = y + (View.Abilities.Count + columns - 1) / columns * (tall + g) - g;
        Barred(list);
    }

    void BuildMission(PhoneList l, AdventureMission m, int y, int high)
    {
        int g = M.Gap, slot = Math.Max(M.S(150), M.Tap), button = Math.Max(M.S(ButtonWidth), M.Tap), right = l.View.W - g, x = 2 * g + slot, room = right - button - g - x;
        string key = Id((int)m.Id);
        var p = Card("mission " + key, new PhoneRect(0, y, l.View.W, high), null, m.Ready && !m.Taken ? PhoneLook.CardOn : PhoneLook.Card);
        Kit.Put(p, PhoneMarkup.Text(m.ItemName), M.S(42), m.Taken ? PhoneKit.OffInk : PhoneKit.White, x, y + high / 2 - M.S(38), room, cut: true);
        Kit.Put(p, PhoneMarkup.Text(m.Text), M.S(38), m.Taken ? PhoneKit.OffInk : Soft, x, y + high / 2 + M.S(34), room, cut: true);
        l.Parts.Add(p);
        if (m.Reward != null) l.Parts.Add(ItemAt("item " + key, new PhoneRect(g, y + (high - slot) / 2, slot, slot), m.Reward, list));
        var box = new PhoneRect(right - button, y + (high - M.Tap) / 2, button, M.Tap);
        if (m.Taken) { Kit.Put(p, "\u2713", M.S(60), Good, box.X + button / 2, box.Y + box.H / 2, button, align: PhoneAlign.Middle); return; }
        int at = -1;
        for (int i = 0; i < View.Missions.Count; i++) if (View.Missions[i].Id == m.Id) at = i;
        string why = View.CanClaim(at) ? null : m.Ready ? T(WaitLabel) : PhoneMarkup.Text(m.Text);
        l.Parts.Add(Kit.Button("claim " + key, box, T("$s_levelup_guide_receive_reward"), () => { for (int i = 0; i < View.Missions.Count; i++) if (View.Missions[i].Id == m.Id) { View.PickMission(i); break; } }, PhoneLook.Yellow, why, M.S(40)));
    }
}
