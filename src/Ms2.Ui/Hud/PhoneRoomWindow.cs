using System;
using System.Collections.Generic;
using System.Linq;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The room before a dungeon starts as a phone page (uidungeonroomdialog): the groups and their rooms on the left, what the chosen
/// room is in the middle, the ways in on the right. Everything is open at once, nothing folds; what the desktop tells beside the pointer
/// is told by a tap.</summary>
public sealed class PhoneRoomWindow : PhonePlainWindow<RoomModel>
{
    const uint Soft = 0xffd8d2c8, Red = 0xffff6a6a;
    static readonly Dictionary<string, uint> Dots = new() { ["green"] = 0xff6ad84a, ["blue"] = 0xff4aa8f0, ["red"] = 0xfff05a4a };
    static readonly string[] Heads =
        { "$s_dungeon_room_dungeon_info", "$s_dungeon_room_require_info", "$s_dungeon_room_reward_name", "$s_dungeon_room_mission", "$s_dungeon_room_seasonRank_reward" };

    readonly PhoneArea rooms, info, enter;
    int shownList = -1, shownRoom = -2;

    public PhoneRoomWindow(PhoneKit kit, RoomModel model = null) : base(kit, model)
    {
        int g = M.Gap, side = (Inside.W - 2 * g) * 27 / 100, right = (Inside.W - 2 * g) * 29 / 100;
        rooms = AddArea("rooms", Inside.X, side, true);
        info = AddArea("info", Inside.X + side + g, Inside.W - side - right - 2 * g, true);
        enter = AddArea("enter", Inside.Right - right, right, true);
    }

    RoomBoard Board => Model.Board;
    bool Free(RoomAsk what) => (Model.Asked & what) == 0;

    protected override void Refreshed(PlainDirty what)
    {
        if ((what & PlainDirty.Content) != 0) SetTitle(PhoneMarkup.Text(T("$s_dungeon_room_dungeon_title")), null);
        if ((what & (PlainDirty.Content | PlainDirty.Rows)) != 0) Mark(rooms);
        if ((what & (PlainDirty.Content | PlainDirty.Values)) != 0) { Mark(info); Mark(enter); }
    }

    protected override void Build(PhoneArea area)
    {
        if (area == rooms) BuildRooms(WholeOf(area));
        else if (area == info) BuildInfo(WholeOf(area));
        else BuildEnter(ContentOf(area));
    }

    /// <summary>The bar of a list that is longer than its view.</summary>
    void Close(PhoneArea area, int content)
    {
        var l = area.List;
        l.Content = content;
        l.Sized();
        l.Bar = l.Content > l.View.H ? new PhoneRect(area.Box.Right - M.S(11), l.View.Y, M.S(6), l.View.H) : default;
    }

    // ---------------------------------------------------------------- left: the groups and their rooms

    void BuildRooms(PhoneRect c)
    {
        int g = M.Gap, row = M.Button;
        area(rooms).Clear();
        string group = Model.Group >= 0 && Model.Group < Model.Groups.Count ? PhoneMarkup.Text(Model.Groups[Model.Group]) : "";
        var pick = new PhoneRect(c.X, c.Y, c.W, row);
        var button = Kit.Button("group", pick, null, OpenGroups, PhoneLook.Cell);
        int arrow = M.S(44), rest = pick.W - g - arrow;
        button.Icons.Add(new PhoneIcon(PhoneKit.Next, new PhoneRect(pick.X + rest, pick.Y + (row - arrow) / 2, arrow, arrow), PhoneKit.InField));
        Kit.Put(button, group, M.Text(42), PhoneKit.InkOn(PhoneLook.Cell), pick.X + rest / 2, pick.Y + row / 2, rest - 2 * M.TextMargin, align: PhoneAlign.Middle);
        rooms.Parts.Add(button);

        var l = rooms.List;
        l.Clear();
        l.View = new PhoneRect(c.X, c.Y + row + g, c.W, c.H / (row + g) * (row + g) - g - row - g);       // whole rows only
        l.Rim = M.Rim;
        l.Row = row + g;
        for (int i = 0, y = 0; i < Model.Rooms.Count; i++, y += row + g)
        {
            int at = i;
            var box = new PhoneRect(0, y, c.W, row);
            bool on = i == Model.Room;
            var part = Kit.Button("room " + i, box, PhoneMarkup.Text(Model.Rooms[i]), () => { if (at != Model.Room) Model.AskRoom(at); }, on ? PhoneLook.CellOn : PhoneLook.Cell, size: M.Text(40));
            part.Key = i.ToString();
            part.Chosen = on;
            l.Parts.Add(part);
        }
        Close(rooms, Math.Max(0, Model.Rooms.Count * (row + g) - g));
        if (shownList == Model.List && shownRoom == Model.Room) return;
        if (shownList != Model.List) l.Scroll.Jump(0);
        shownList = Model.List;
        shownRoom = Model.Room;
        if (l.Parts.FirstOrDefault(p => p.Chosen) is { } chosen) l.Show(chosen);

        static List<PhonePart> area(PhoneArea a) => a.Parts;
    }

    void OpenGroups()
    {
        int count = Model.Groups.Count, g = M.Gap;
        if (count == 0) return;
        int most = Math.Max(1, (Inside.H - g) / (M.Button + g)), columns = Math.Max(count > 6 ? 2 : 1, (count + most - 1) / most), lines = (count + columns - 1) / columns;
        int w = columns * M.S(760) + (columns + 1) * g, h = lines * (M.Button + g) + g;
        w = Math.Min(w, Inside.W);
        var from = ContentOf(rooms);
        int x = from.X, y = Math.Max(Inside.Y, Math.Min(from.Y + M.Button + g, Inside.Bottom - h));
        OpenPopup("groups", new PhoneRect(x, y, w, h), () =>
        {
            PopupPanel(x, y, w, h);
            int cell = (w - (columns + 1) * g) / columns;
            for (int i = 0; i < Model.Groups.Count; i++)
            {
                int at = i;
                var box = new PhoneRect(x + g + i / lines * (cell + g), y + g + i % lines * (M.Button + g), cell, M.Button);
                var part = Kit.Button("group " + i, box, PhoneMarkup.Text(Model.Groups[i]),
                    () => { ClosePopup(); if (at != Model.Group) Model.AskGroup(at); }, i == Model.Group ? PhoneLook.CellOn : PhoneLook.Cell);
                part.Chosen = i == Model.Group;
                Popup.Parts.Add(part);
            }
        });
    }

    // ---------------------------------------------------------------- middle: what the room is

    void BuildInfo(PhoneRect c)
    {
        var b = Board;
        var l = info.List;
        int g = M.Gap, w = c.W, size = M.Text(38), y = 0, n = 0;
        l.Clear();
        l.View = c;
        l.Rim = M.Rim;
        l.Row = 0;

        void Text(string html, uint color)
        {
            foreach (var part in PhoneMarkup.Plain(html ?? "", color)) y = Kit.Paragraph(l.Parts, "text " + n++, part.Runs, size, g, y, w - 2 * g);
        }
        void Head(int tab, string tip = null)
        {
            y += g;
            l.Parts.Add(Kit.Divider(0, y, w));
            y += M.S(3) + g;
            bool more = !string.IsNullOrEmpty(tip);
            int high = more ? M.Button : Math.Max(M.S(62), PhoneKit.LinePitch(M.Text(42)));
            l.Parts.Add(Kit.Text("head " + tab, T(Heads[tab]), M.Text(42), PhoneKit.Gold, g, y + high / 2, width: w - 2 * g - (more ? high + g : 0)));
            if (more) l.Parts.Add(Kit.Button("tip " + tab, new PhoneRect(w - high, y, high, high), "?", () => Say(tip)));
            y += high;
        }

        int star = M.Button, high = (int)Math.Round((w - star - g) * 163 / 500.0);
        if (!string.IsNullOrEmpty(b.Banner))
        {
            var box = new PhoneRect(0, y, w - star - g, high);
            var banner = new PhonePart { Name = "banner", Kind = PhoneKind.Picture, Box = box };
            banner.Icons.Add(new PhoneIcon("img://icon:" + b.Banner, box));
            l.Parts.Add(banner);
        }
        l.Parts.Add(Star(new PhoneRect(w - star, y, star, star)));
        y += high + g;
        int title = M.Text(62);
        l.Parts.Add(Kit.Text("title", PhoneMarkup.Text(b.Title ?? ""), M.Text(50), PhoneKit.White, g, y + title / 2, width: w - 2 * g));
        y += title;
        if (!string.IsNullOrEmpty(b.SubTitle))
        {
            l.Parts.Add(Kit.Text("subtitle", PhoneMarkup.Text(b.SubTitle), M.Text(38), PhoneKit.Quiet, g, y + title / 2, width: w - 2 * g));
            y += title;
        }

        if (b.Tabs[0]) { Head(0); Text(b.Description, Soft); }
        if (b.Tabs[1])
        {
            Head(1);
            Text(b.Limits, Soft);
            foreach (var limit in b.Labels)
            {
                string said = T(limit.Text), tip = limit.Tip;
                uint color = limit.Color == DungeonRoomInfoPanel.NotMet ? Red : 0xff000000 | (uint)limit.Color;
                if (string.IsNullOrEmpty(tip)) { Text(said, color); continue; }
                y += g;
                Told(l, "limit " + n++, said, color, tip, ref y, w);
            }
            if (b.Condition is { } need)
            {
                y += g;
                var box = new PhoneRect(0, y, w, M.Button);
                l.Parts.Add(Kit.Button("condition", box, PhoneMarkup.Text(T(need.Text)), () => Model.Condition(), need.Met == false ? PhoneLook.Yellow : PhoneLook.Grey, size: M.Text(40)));
                y += M.Button;
            }
        }
        if (b.Tabs[2]) { Head(2); Slots(l, "reward item", b.Preview.Length, i => string.IsNullOrEmpty(b.Preview[i]) ? null : b.Preview[i], null, ref y, w); }
        if (b.Tabs[3])
        {
            Head(3, b.MissionTip);
            if (!string.IsNullOrEmpty(b.NoMissions)) Text(b.NoMissions, Soft);
            int line = M.Text(58), room = w * 3 / 10;
            foreach (var mission in b.Missions)
            {
                int from = y;
                foreach (var part in PhoneMarkup.Plain(mission.Name ?? "", Soft)) y = Kit.Paragraph(l.Parts, "mission " + n++, part.Runs, size, g, y, w - room - 3 * g);
                y = Math.Max(y, from + line);
                l.Parts.Add(Kit.Text("score " + n++, PhoneMarkup.Text(mission.Score ?? ""), size, PhoneKit.Gold, w - g, from + Math.Min(line, y - from) / 2, PhoneAlign.Right, room));
            }
            // the rank is the best result's, as its sign beside the numbers on the desktop
            Pair(l, "best", "$s_dungeon_room_high_score", string.IsNullOrEmpty(b.RankName) ? b.Best : b.RankName + "  " + b.Best, ref y, w);
            Pair(l, "season", "$s_dungeon_room_season_score", b.Season, ref y, w);
        }
        if (b.Tabs[4])
        {
            Head(4, b.SeasonTip);
            Slots(l, "season item", b.SeasonRewards.Count, i => DungeonRoomDialogController.SeasonSlot + i, i => b.SeasonRewards[i].Done, ref y, w);
        }
        Close(info, y + g);
    }

    PhonePart Star(PhoneRect box)
    {
        bool on = Board.Favourite;
        var part = Kit.Button("favourite", box, on ? "★" : "☆", () => { if (Free(RoomAsk.Favourite)) Model.Favourite(); }, PhoneLook.Grey, Free(RoomAsk.Favourite) ? null : "", M.Big);
        part.Chosen = on;
        return part;
    }

    /// <summary>A text that says more on a tap, whole and in its own colours: over as many lines as it needs, each in the middle.</summary>
    void Told(PhoneList l, string name, string said, uint color, string tip, ref int y, int w)
    {
        int size = M.Text(38), pitch = PhoneKit.LinePitch(size);
        var rows = new List<PhoneRun[]>();
        foreach (var line in PhoneMarkup.Plain(said, color)) rows.AddRange(Kit.Wrap(line.Runs, size, w - 2 * M.TextMargin));
        int high = Math.Max(M.Button, rows.Count * pitch + 2 * M.Gap);
        double middle = y + (high - (rows.Count - 1) * pitch) / 2.0;
        var part = Kit.Button(name, new PhoneRect(0, y, w, high), null, () => Say(tip), PhoneLook.Cell);
        foreach (var row in rows)
        {
            var line = Kit.Line(name, row, size, 0, 0, pitch);
            double end = 0;
            foreach (var t in line.Texts) { var (from, to) = Kit.Font.Ink(t.Text, size); end = Math.Max(end, t.X + to - from); }
            int off = (int)Math.Round((w - end) / 2);
            foreach (var t in line.Texts) part.Texts.Add(t with { X = t.X + off, Y = (int)middle });
            middle += pitch;
        }
        l.Parts.Add(part);
        y += high;
    }

    /// <summary>A name on the left, its number on the right; a number that has no room beside the name stands under it.</summary>
    void Pair(PhoneList l, string name, string key, string value, ref int y, int w)
    {
        int line = M.Text(58), g = M.Gap, room = w - 2 * g;
        string said = PhoneMarkup.Text(T(key)), number = PhoneMarkup.Text(value ?? "");
        l.Parts.Add(Kit.Text(name + " name", said, M.Text(38), PhoneKit.Quiet, g, y + line / 2, width: room));
        if (Kit.Width(said, M.Text(38)) + g + Kit.Width(number, M.Text(42)) > room) y += PhoneKit.LinePitch(M.Text(38));
        l.Parts.Add(Kit.Text(name, number, M.Text(42), PhoneKit.Gold, w - g, y + line / 2, PhoneAlign.Right, room));
        y += line;
    }

    void Slots(PhoneList l, string name, int count, Func<int, string> binding, Func<int, bool> done, ref int y, int w)
    {
        // the ring around a reached one stays clear of the heading, of its neighbour's ring and of the edge
        int cell = M.Hit(150), left = M.Gap, gap = M.Gap + M.Rim, columns = Math.Max(1, (w - 2 * left + gap) / (cell + gap)), shown = 0;
        y += gap;
        for (int i = 0; i < count; i++)
        {
            if (binding(i) is not { } item) continue;
            var box = new PhoneRect(left + shown % columns * (cell + gap), y + shown / columns * (cell + gap), cell, cell);
            shown++;
            void Details() => ShowDetails(item, box.Moved(l.View.X, l.View.Y - (int)l.Scroll.Offset));
            var slot = Kit.SlotAt(name, i, box, Details);
            slot.Binding = item;
            slot.Hold = Details;
            slot.Chosen = done?.Invoke(i) ?? false;
            l.Parts.Add(slot);
        }
        y += (shown + columns - 1) / columns * (cell + gap);
    }

    // ---------------------------------------------------------------- right: where the player stands and the ways in

    void BuildEnter(PhoneRect c)
    {
        var b = Board;
        enter.Parts.Clear();
        int g = M.Gap, row = M.Button, foot = b.Solo || b.Search ? row + g : 0;
        BuildWays(FootOf(enter));

        var l = enter.List;
        int w = c.W, y = 0, n = 0, size = M.Text(38), line = M.Text(58);
        l.Clear();
        l.View = new PhoneRect(c.X, c.Y, c.W, c.H - foot);
        l.Rim = M.Rim;
        l.Row = 0;
        void Text(string html, uint color)
        {
            if (string.IsNullOrEmpty(html)) return;
            if (l.Parts.Count > 0 && l.Parts[^1].Kind == PhoneKind.Button) y += g;
            foreach (var part in PhoneMarkup.Plain(html, color)) y = Kit.Paragraph(l.Parts, "state " + n++, part.Runs, size, g, y, w - 2 * g);
        }
        // A press in the list: the condition is asked again at the tap, the page may be a frame behind.
        void Press(string name, string label, RoomAsk what, Action act, string tip = null)
        {
            y += g;
            int room = string.IsNullOrEmpty(tip) ? w : w - row - g;
            l.Parts.Add(Kit.Button(name, new PhoneRect(0, y, room, row), PhoneMarkup.Text(T(label)), () => { if (Free(what)) act(); }, PhoneLook.Grey, Free(what) ? null : "", M.Text(40)));
            if (room != w) l.Parts.Add(Kit.Button(name + " tip", new PhoneRect(w - row, y, row, row), "?", () => Say(tip)));
            y += row;
        }

        if (b.Summary)
        {
            Pair(l, "summary", "$s_dungeon_room_seasonRank_summary", $"{b.SummaryValue} / {b.SummaryMost}", ref y, w);
            if (Model.Words("m_seasonSummary") is { Length: > 0 } words) { y += g; Told(l, "summary tip", T("$s_dungeon_room_seasonRank_reward"), PhoneKit.White, words, ref y, w); y += g; }
        }
        Text(b.ClearCount, PhoneKit.White);
        if (!string.IsNullOrEmpty(b.Reward1)) { y += g; Reward(l, "reward 1", b.Reward1, b.RewardTip1, ref y, w); }
        if (!string.IsNullOrEmpty(b.Reward2) && b.SecondReward) { y += g; Reward(l, "reward 2", b.Reward2, b.RewardTip2, ref y, w); }
        Text(b.EnterStatus, PhoneKit.White);       // the heading of the marks, as on the desktop
        if (b.Marks.Any(m => m != null))
        {
            y += g;
            var part = Kit.Button("members", new PhoneRect(0, y, w, row), null, () => { if (!string.IsNullOrEmpty(b.MarksTip)) Say(b.MarksTip); }, PhoneLook.Cell);
            int dot = Math.Min(M.S(34), (w - 2 * M.TextMargin) / b.Marks.Length - M.S(8)), step = dot + M.S(8), shown = 0;
            foreach (string mark in b.Marks) if (mark != null && Dots.ContainsKey(mark)) shown++;
            int x = (w - shown * step + M.S(8)) / 2;
            foreach (string mark in b.Marks)
            {
                if (mark == null || !Dots.TryGetValue(mark, out uint color)) continue;
                part.Icons.Add(new PhoneIcon(PhoneIcon.Fill, new PhoneRect(x, y + (row - dot) / 2, dot, dot), color));
                x += step;
            }
            l.Parts.Add(part);
            y += row;
        }
        Text(b.HelpStatus, PhoneKit.White);
        if (b.HelpCoin) Text(b.HelpCoins, PhoneKit.White);
        if (b.HelpEvent) Text(T("$s_dungeon_room_findHelper_event"), PhoneKit.Gold);
        if (b.Cooldown && Model.Words("m_cooldownIcon") is { Length: > 0 } wait) { if (l.Parts.Count > 0 && l.Parts[^1].Kind != PhoneKind.Button) y += g; Text(wait, Soft); }
        if (b.FindHelper) Press("find helper", b.FindHelperLabel, RoomAsk.Help, () => Model.FindHelper(), b.FindHelperTip);
        if (b.FindMember) Press("find member", RoomWindow.FindMemberLabel, RoomAsk.Help, () => Model.FindMember(), b.FindMemberTip);
        if (b.ChangeExpert) Press("change expert", RoomWindow.ChangeExpertLabel, RoomAsk.Expert, () => Model.Expert());
        if (b.Extra != null) Press("extra", b.Extra, RoomAsk.Extra, () => Model.Extra());
        if (b.Reset) Press("reset", RoomWindow.ResetLabel, RoomAsk.Enter, () => Model.Reset());
        if (b.SearchSign) { y += g; l.Parts.Add(Kit.Text("searching", PhoneMarkup.Text(T("$s_dungeonSearch_progress_message")), size, PhoneKit.Gold, w / 2, y + line / 2, PhoneAlign.Middle, w - 2 * g)); y += line; }
        Close(enter, y + g);
    }

    void Reward(PhoneList l, string name, string said, string tip, ref int y, int w)
    {
        if (!string.IsNullOrEmpty(tip)) { Told(l, name, said, PhoneKit.White, tip, ref y, w); return; }
        foreach (var line in PhoneMarkup.Plain(said, PhoneKit.White)) y = Kit.Paragraph(l.Parts, name, line.Runs, M.Text(38), M.Gap, y, w - 2 * M.Gap);
    }

    /// <summary>The ways in, always in sight: alone and by the search above, with the party below.</summary>
    void BuildWays(PhoneRect c)
    {
        var b = Board;
        int g = M.Gap, row = M.Button;
        var cells = new List<PhoneKit.Cell>();
        if (b.Solo)
        {
            bool can = b.SoloOn && Free(RoomAsk.Enter);
            cells.Add(new("solo", PhoneMarkup.Text(T("$s_dungeon_room_solo_enter")), () => { if (Board.SoloOn && Free(RoomAsk.Enter)) Model.Solo(); }, can ? null : ""));
        }
        if (b.Search)
            cells.Add(new("search", PhoneMarkup.Text(T(b.Searching ? "$s_dungeonSearch_cancel_button" : "$s_dungeonSearch_find_button")),
                () => { if (Free(RoomAsk.Search)) Model.Search(); }, Free(RoomAsk.Search) ? null : ""));
        if (cells.Count > 0) Kit.ButtonRow(enter.Parts, "ways", new PhoneRect(c.X, c.Y - g - row, c.W, row), cells.ToArray(), M.Text(40));
        bool party = b.PartyOn && Free(RoomAsk.Enter);
        enter.Parts.Add(Kit.Button("party", c, PhoneMarkup.Text(T(b.PartyLabel)),
            () => { if (Board.PartyOn && Free(RoomAsk.Enter)) Model.Party(); }, PhoneLook.Yellow, party ? null : "", M.Text(40)));
    }
}
