using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The daily missions laid out for fingers: what the points of the day give left, the groups and their missions right. What it shows and
/// what a tap does is <see cref="DailyMissionView"/>'s, as for the window with a mouse.
/// </summary>
public sealed class PhoneDailyMissionWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double PathWidth = 800, CardHigh = 240, ButtonWidth = 270;
    public const string TitlePicture = "component_v1#export_common_mainmanu@490";
    public static readonly string[] Pictures = [TitlePicture];

    readonly PhoneArea path, list;
    public DailyMissionView View { get; } = new();
    public override WindowView Shown => View;
    public PhoneArea Path => path;
    public PhoneArea List => list;

    public PhoneDailyMissionWindow(PhoneKit kit) : base(kit)
    {
        int left = M.S(PathWidth);
        path = AddArea("rewards", Inside.X, left, true);
        list = AddArea("missions", Inside.X + left + M.Gap, Inside.W - left - M.Gap, true);
        View.Moved = Changes;
        Take(View);
    }

    public override void Start() { SetTitle(T("$s_dailymission_title"), TitlePicture); MarkAll(); }

    int filled = -1;
    void Changes(DailyChange what)
    {
        if ((what & (DailyChange.Guide | DailyChange.Rows)) != 0) Mark(path);
        if ((what & (DailyChange.Tabs | DailyChange.List | DailyChange.Rows)) != 0) Mark(list);
        if (filled == View.Filled) return;
        filled = View.Filled;
        list.List.Scroll.Jump(0);
        if (PopupName != null) ClosePopup();
    }

    protected override void Build(PhoneArea area)
    {
        if (area == path) BuildPoints(); else if (area == list) BuildMissions();
    }

    void BuildPoints()
    {
        var content = ContentOf(path);
        var head = new PhonePart { Name = "points", Kind = PhoneKind.Panel, Look = PhoneLook.Card, Box = new PhoneRect(content.X, content.Y, content.W, M.S(150)) };
        Kit.Put(head, T("$s_dailymission_point"), M.S(40), Soft, content.X + 2 * M.Gap, content.Y + M.S(44), content.W - 4 * M.Gap);
        double part = View.MostPoints > 0 ? Math.Clamp((double)View.Path.Reached / View.MostPoints, 0, 1) : 0;
        path.Parts.Add(head);
        Gauge(path.Parts, "points", new PhoneRect(content.X + 2 * M.Gap, content.Y + M.S(84), content.W - 4 * M.Gap, M.S(46)), part, Number(View.Path.Reached) + " / " + Number(View.MostPoints));
        int y = head.Box.Bottom + M.Gap;
        BuildPath(path, new PhoneRect(content.X, y, content.W, FootTop + M.Foot - y), View.Path, View.CanTake, View.PickReward, T("$s_achieve_reward_accept"));
    }

    void BuildMissions()
    {
        var content = ContentOf(list);
        int g = M.Gap, columns = Math.Max(1, (View.Groups.Count + 1) / 2);
        // six groups take two rows
        for (int from = 0; from < View.Groups.Count; from += columns)
        {
            var cells = new List<PhoneKit.Cell>();
            for (int i = from; i < Math.Min(View.Groups.Count, from + columns); i++)
            {
                int n = i;
                var group = View.Groups[i];
                cells.Add(new("group " + Id(i), PhoneMarkup.Text(T(group.Label)) + (group.Ready > 0 ? " (" + Id(group.Ready) + ")" : ""), () => View.PickGroup(n), group.On ? null : PhoneMarkup.Text(T(group.Label))));
            }
            Kit.TabRow(list.Parts, "groups " + Id(from), new PhoneRect(content.X, content.Y + from / columns * (M.Foot + g), content.W, M.Foot), cells, View.Group - from, M.S(42));
        }
        int y = content.Y + (View.Groups.Count + columns - 1) / columns * (M.Foot + g);
        var l = list.List;
        int high = Rows(l, new PhoneRect(content.X, y, content.W, FootTop - g - y), Math.Max(M.S(CardHigh), M.Tap + 2 * g), View.Rows.Count);
        for (int i = 0; i < View.Rows.Count; i++) BuildMission(l, i, high);
        Barred(list);
        var (lines, size) = Kit.Fit(PhoneMarkup.Text(T("$s_levelup_guide_reset_desc")), M.S(36), content.W - 2 * g, M.Foot, 2);
        for (int i = 0; i < lines.Length; i++)
            list.Parts.Add(Kit.Text("note " + Id(i), lines[i], size, Soft, content.X + g, FootTop + M.Foot / 2 + (2 * i - lines.Length + 1) * PhoneKit.LinePitch(size) / 2, width: content.W - 2 * g));
    }

    void BuildMission(PhoneList l, int row, int high)
    {
        var r = View.Rows[row];
        int g = M.Gap, slot = Math.Max(M.S(150), M.Tap), button = Math.Max(M.S(ButtonWidth), M.Tap), y = row * l.Row, right = l.View.W - g;
        string key = Id(r.Id);
        var p = Card("mission " + key, new PhoneRect(0, y, l.View.W, high), null, r.Ready ? PhoneLook.CardOn : PhoneLook.Card);
        int item = right - button - g - slot, room = item - 3 * g;
        // what the original draws a line through
        var (lines, size) = Kit.Fit(PhoneMarkup.Text(r.Text).Replace('\n', ' '), M.S(42), room, high - M.S(80), 2);
        for (int i = 0; i < lines.Length; i++) Kit.Put(p, lines[i], size, r.Taken ? PhoneKit.OffInk : PhoneKit.White, 2 * g, y + M.S(lines.Length == 1 ? 80 : 52) + i * PhoneKit.LinePitch(size), room, cut: true);
        var gain = new List<string>();
        if (r.Points > 0) gain.Add(T("$s_dailymission_point") + " +" + Number(r.Points));
        if (r.Exp > 0) gain.Add("EXP +" + Number(r.Exp));
        Kit.Put(p, string.Join("   ", gain), M.S(36), r.Taken ? PhoneKit.OffInk : Good, 2 * g, y + high - M.S(44), room);
        l.Parts.Add(p);
        if (r.Reward != null) l.Parts.Add(ItemAt("item " + key, new PhoneRect(item, y + (high - slot) / 2, slot, slot), r.Reward, list));
        var box = new PhoneRect(right - button, y + (high - M.Tap) / 2, button, M.Tap);
        if (r.Taken) { Kit.Put(p, "\u2713", M.S(60), Good, box.X + button / 2, box.Y + box.H / 2, button, align: PhoneAlign.Middle); return; }
        string why = View.CanClaim(row) ? null : r.Ready ? T(WaitLabel) : PhoneMarkup.Text(r.Text);
        l.Parts.Add(Kit.Button("claim " + key, box, T("$s_achieve_reward_accept"), () => { if (View.IndexOf(r.Id) is >= 0 and var now) View.PickClaim(now); }, PhoneLook.Yellow, why, M.S(40)));
    }
}
