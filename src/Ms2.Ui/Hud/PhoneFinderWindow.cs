using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The dungeon finder on a phone, a page filling the screen: the weekly reward and the search on the left, the levels and the rooms
/// on the right.</summary>
public sealed class PhoneFinderWindow : PhonePlainWindow<FinderModel>
{
    const string Text = "$s_dungeon_control_center_", Own = "$s_ms2godot_finder_";
    /// <summary>A room's banner is 430 by 160 in both versions.</summary>
    const double BannerShape = 160 / 430.0;
    readonly PhoneArea side, rooms;

    public PhoneFinderWindow(PhoneKit kit, FinderModel model = null) : base(kit, model)
    {
        int left = Math.Max(M.S(620), Inside.W / 4);
        side = AddArea("side", Inside.X, left);
        rooms = AddArea("rooms", Inside.X + left + M.Gap, Inside.W - left - M.Gap, true);
    }

    string Word(string key) => PhoneMarkup.Text(T(Text + key));

    protected override void Refreshed(PlainDirty what)
    {
        if ((what & PlainDirty.Content) != 0) SetTitle(Word("title"), null);
        if ((what & (PlainDirty.Look | PlainDirty.Content | PlainDirty.Values)) != 0) Mark(side);
        if ((what & (PlainDirty.Look | PlainDirty.Content | PlainDirty.Rows)) != 0) Mark(rooms);
    }

    protected override void Build(PhoneArea area)
    {
        if (area == side) Side(area, ContentOf(area));
        else if (area == rooms) Rooms(area, WholeOf(area));
    }

    void Side(PhoneArea area, PhoneRect c)
    {
        var (r, middle, g) = (Model.Reward, c.X + c.W / 2, M.Gap);
        int beside = (r.Count.Length > 0 ? 1 : 0) + (r.Exp.Length > 0 ? 1 : 0) + (r.Meso.Length > 0 ? 1 : 0);
        int cell = Math.Max(M.S(150), M.Tap), size = M.Text(38), big = M.Text(72), y = c.Y;
        // Large letters on a small screen: only as large as leaves the four buttons their places.
        int room = FootOf(area).Y - 3 * (g + M.Button) - g - c.Y;
        int Pitch() => Math.Max(PhoneKit.LinePitch(size), M.S(44) + g / 2);
        int Block() => Math.Max(cell, beside * Pitch());        // the lines may stand higher than the slot
        int High(string text, int s) => string.IsNullOrEmpty(text) ? 0 : PhoneKit.LinePitch(s);
        int Needed() => High(T(Text + "reward_count"), size) + High(r.Weekly, big) + High(r.Daily, size) + g + Block();
        while (size > M.Least && Needed() > room) { size--; big = Math.Max(size, size * 72 / 38); }
        void Line(string name, string text, int s, uint color)
        {
            if (string.IsNullOrEmpty(text)) return;
            int high = PhoneKit.LinePitch(s);
            area.Parts.Add(Kit.Text(name, PhoneMarkup.Text(text), s, color, middle, y + high / 2, PhoneAlign.Middle, c.W - 2 * g));
            y += high;
        }
        Line("reward head", T(Text + "reward_count"), size, PhoneKit.White);
        Line("weekly", r.Weekly, big, PhoneKit.Gold);
        Line("daily", r.Daily, size, PhoneKit.White);
        y += g;
        var slot = Kit.SlotAt("reward item", 0, new PhoneRect(c.X, y, cell, cell), Details);
        slot.Binding = r.Binding.Length > 0 ? r.Binding : null;
        if (slot.Binding != null) slot.Hold = Details;
        area.Parts.Add(slot);
        int pitch = Pitch(), block = Block(), at = y + (block - beside * pitch) / 2 + pitch / 2;
        void Beside(string name, string text, uint color)
        {
            if (text.Length == 0) return;
            int x = c.X + cell + g, coin = name == "meso" ? M.S(44) : 0;
            if (coin > 0)
            {
                var picture = new PhonePart { Name = "coin", Kind = PhoneKind.Picture, Box = new PhoneRect(x, at - coin / 2, coin, coin) };
                picture.Icons.Add(new PhoneIcon(PhoneBagWindow.MesoPicture, picture.Box));
                area.Parts.Add(picture);
                x += coin + g;
            }
            area.Parts.Add(Kit.Text(name, PhoneMarkup.Text(text), size, color, x, at, PhoneAlign.Left, c.Right - g - x));
            at += pitch;
        }
        Beside("count", r.Count, PhoneKit.Gold);
        Beside("exp", r.Exp, PhoneKit.White);
        Beside("meso", r.Meso, PhoneKit.White);
        y += block + g;
        // the buttons one over the other have one size of letters, the one the longest words need
        int label = M.Text(40);
        foreach (string word in new[] { PhoneMarkup.Text(T(Own + "steps")), PhoneMarkup.Text(T(Own + "choose")), Word("find"), Word("match"), Word("find_cancel") })
            label = Math.Min(label, Kit.Fit(word, label, c.W - 2 * M.TextMargin, M.Button - 2 * M.TextMargin).Size);
        area.Parts.Add(Kit.Button("steps", new PhoneRect(c.X, y, c.W, M.Button), PhoneMarkup.Text(T(Own + "steps")), () => Model.Detail(), size: label));

        var foot = FootOf(area);
        string off = Model.FindEnabled ? null : "", waits = Model.FindEnabled && !Model.MatchWaits ? null : "";
        area.Parts.Add(Model.Matching
            ? Kit.Button("cancel match", foot, Word("find_cancel"), () => { if (Model.Matching && Model.FindEnabled && !Model.MatchWaits) Model.CancelMatch(); }, why: waits, size: label)
            : Kit.Button("match", foot, Word("match"), () => { if (!Model.Matching && Model.FindEnabled && !Model.MatchWaits) Model.Match(); }, PhoneLook.Yellow, waits, label));
        foot = foot with { Y = foot.Y - g - M.Button, H = M.Button };
        area.Parts.Add(Kit.Button("search", foot, Word("find"), () => { if (Model.SearchEnabled) Model.Search(); }, why: Model.SearchEnabled ? null : "", size: label));
        foot = foot with { Y = foot.Y - g - M.Button };
        area.Parts.Add(Kit.Button("setting", foot, PhoneMarkup.Text(T(Own + "choose")), () => { if (Model.FindEnabled) Model.Setting(); }, why: off, size: label));
    }

    void Rooms(PhoneArea area, PhoneRect c)
    {
        int g = M.Gap, marks = Math.Max(M.S(420), c.W / 5), y = c.Y;
        Kit.TabRow(area.Parts, "tabs", new PhoneRect(c.X, y, c.W - marks - g, M.Button), new PhoneKit.Cell[]
        {
            new("tab levels", Word("tab_scenario"), () => { if (Model.Tab != FinderModel.LevelTab) Model.AskTab(FinderModel.LevelTab); }),
            new("tab events", Word("tab_etc"), () => { if (Model.Tab != FinderModel.EventTab) Model.AskTab(FinderModel.EventTab); }),
        }, Model.Tab, M.Text(40));
        area.Parts.Add(Kit.Button("bookmarks", new PhoneRect(c.Right - marks, y, marks, M.Button), Word("bookmark"), () => Model.Bookmarks(), size: M.Text(40)));
        y += M.Button + g;
        if (Model.Tab == FinderModel.LevelTab && Model.Levels.Count > 0)
        {
            var cells = new PhoneKit.Cell[Model.Levels.Count];
            for (int i = 0; i < cells.Length; i++)
            {
                int at = i;
                cells[i] = new("level " + i, Word("dungeon_select_lv" + Model.Levels[i]), () => { if (Model.Level != at) Model.AskLevel(at); });
            }
            Kit.TabRow(area.Parts, "levels", new PhoneRect(c.X, y, c.W, M.Button), cells, Model.Level, M.Text(38));
            y += M.Button + g;
        }
        Tiles(area, new PhoneRect(c.X, y, c.W, c.Bottom - y));
    }

    void Tiles(PhoneArea area, PhoneRect view)
    {
        var list = area.List;
        int g = M.Gap, size = M.Text(36), line = PhoneKit.LinePitch(size) + g, head = Math.Max(M.Tap, M.Small);
        int columns = Math.Clamp(view.W / M.S(560), 1, FinderLayout.Columns), wide = (view.W - (columns - 1) * g) / columns, rim = M.S(6);
        int banner = (int)Math.Round((wide - 2 * rim) * BannerShape), high = banner + 2 * rim + line, y = 0, flat = 0;
        list.Clear();
        list.View = view;
        list.Row = 0;       // the headings make the rows uneven, so it rests anywhere
        for (int n = 0; n < Model.Groups.Count; n++)
        {
            var group = Model.Groups[n];
            int over = group.HasLobby ? head : line, button = group.HasLobby ? Math.Min(M.S(420), view.W / 3) : 0;
            list.Parts.Add(Kit.Text("group " + n, PhoneMarkup.Text(group.Name), M.Text(42), PhoneKit.Gold, g, y + over / 2, PhoneAlign.Left, view.W - button - 3 * g));
            if (group.HasLobby)
            {
                var part = Kit.Button("lobby " + n, new PhoneRect(view.W - button, y, button, head), Word("dungeon_lobby"),
                    () => { if (!Model.LobbyWaits) Model.AskLobby((int)group.GroupType); }, why: Model.LobbyWaits ? "" : null, size: M.Text(38));
                part.Key = group.Name;
                list.Parts.Add(part);
            }
            y += over + g;
            for (int i = 0; i < group.Rooms.Count; i++, flat++)
            {
                var room = group.Rooms[i];
                var box = new PhoneRect(i % columns * (wide + g), y + i / columns * (high + g), wide, high);
                var tile = Kit.Button("room " + flat, box, null, () => Model.OpenRoom(room.Id), PhoneLook.Cell);
                tile.Key = room.Id.ToString();
                if (room.Banner.Length > 0) tile.Icons.Add(new PhoneIcon(room.Banner, new PhoneRect(box.X + rim, box.Y + rim, wide - 2 * rim, banner)));
                Kit.Put(tile, PhoneMarkup.Text(room.Title), size, PhoneKit.InkOn(tile.Look), box.X + wide / 2, box.Bottom - rim - line / 2, wide - 2 * M.S(20), align: PhoneAlign.Middle);
                list.Parts.Add(tile);
            }
            y += (group.Rooms.Count + columns - 1) / columns * (high + g) + g;
        }
        list.Content = Math.Max(0, y - 2 * g);
        list.Sized();
        list.Bar = list.Content > view.H ? new PhoneRect(area.Box.Right - M.S(11), view.Y, M.S(6), view.H) : default;
    }

    void Details()
    {
        if (Model.Reward.Binding.Length > 0) ShowDetails(Model.Reward.Binding, rooms.Box);
    }
}
