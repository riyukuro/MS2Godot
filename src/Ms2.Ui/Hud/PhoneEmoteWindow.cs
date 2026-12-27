using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>What the panels of emotes and emoticons have in common: a grid at one side of the screen, beside the open chat and away from
/// the stick, that has parts only for the rows near its view.</summary>
public abstract class PhonePickPanel : PhoneProgressWindow
{
    /// <summary>The width the pictures are sized for, as the pages have it; the panel itself is <see cref="PanelWidth"/> wide.</summary>
    public const int LayoutWidth = 2360;
    const double PanelWidth = 1240, PanelLeast = 900;

    /// <param name="left">On the left side of the screen: the stick is on the right.</param>
    /// <param name="chat">Where the open chat window ends on the panel's side, in pixels; null while it is shut.</param>
    protected PhonePickPanel(PhoneKit kit, bool left, int? chat) : base(kit, Across(kit.M, left, chat)) { }

    static (int X, int Width) Across(PhoneMetrics m, bool left, int? chat)
    {
        int most = m.S(PanelWidth), least = m.S(PanelLeast), free = 2 * m.S(20) + m.Gap;
        int room = chat is not { } edge ? most : left ? edge - free - m.SafeLeft : m.SafeRight - edge - free;
        int wide = Math.Clamp(room, Math.Min(least, most), most);
        return (left ? m.SafeLeft : m.SafeRight - wide, wide);
    }

    int first, last, rows;
    /// <summary>Lays out the rows of the grid near its view.</summary>
    protected void Near(PhoneList l, int count, Action<int> row)
    {
        rows = count;
        (first, last) = (Math.Max(0, (l.Scroll.Offset - l.View.H) / l.Row), Math.Min(count - 1, (l.Scroll.Offset + 2 * l.View.H) / l.Row));
        for (int i = first; i <= last; i++) row(i);
    }
    /// <summary>The next rows are laid out before the last of them comes into the view.</summary>
    protected override void Rolled(PhoneArea area)
    {
        var l = area.List;
        if (l == null || area.Stale || area.Popup || rows == 0 || l.Row == 0) return;
        int at = l.Scroll.Offset, half = l.View.H / 2;
        if ((first == 0 || at - half >= first * l.Row) && (last == rows - 1 || at + l.View.H + half <= (last + 1) * l.Row)) return;
        Mark(area);
    }
}

/// <summary>
/// The emotes laid out for fingers, those done alone and those for two. A tap does the emote at once and the panel stays, so that the
/// player can walk and write beside it. A held finger, or a tap while "Details" is on, tells about an emote: its words for the chat, and
/// the buttons for a favourite, a look at it and a quick slot.
/// </summary>
public sealed class PhoneEmoteWindow : PhonePickPanel
{
    const double TileWidth = 220, Picture = 132, LeastPicture = 96;
    const string QuickPopup = "quick slots";
    /// <summary>The mark of a favourite in the original's window.</summary>
    public const string Star = "uidynamicaction#BookMarkRadio@selected_up:all";
    /// <summary>The star only where the movie has it: the global version has no favourites.</summary>
    public static readonly string[] Pictures = ["uidynamicaction#BookMarkRadio*@selected_up:all"];
    public const string DetailsLabel = "$s_ms2godot_emote_details", FavoritesLabel = "$s_ms2godot_emote_favorites", NewestLabel = "$s_ms2godot_say_newest";

    readonly PhoneArea grid;
    public PhoneArea Grid => grid;
    public EmoteView View { get; }
    public override WindowView Shown => View;

    /// <summary>How many quick slots there are, 0 when an emote cannot go to one.</summary>
    public int QuickSlots;
    public Func<int, string> QuickIcon = static _ => "";
    public Func<int, bool> QuickFree = static _ => true;
    public Action<uint, int> PutQuick = static (_, _) => { };

    public PhoneEmoteWindow(PhoneKit kit, EmoteView view, bool left, int? chat) : base(kit, left, chat)
    {
        View = view;
        grid = AddArea("emotes", Inside.X, Inside.W, true);
        view.Moved = Changes;
        Take(view);
        if (view.HasTools) SearchEdges = new PhoneRect(Inside.X + Inside.W * 2 / 5, 0, CloseEdges.X - M.Gap - Inside.X - Inside.W * 2 / 5, M.Button);
    }

    public override void Start()
    {
        SetTitle(T("$s_dynamic_title"), null);
        SearchHint = T("$s_ugc_cube_palette_dialog_search_item");
        MarkAll();
    }

    uint shown;
    void Changes(EmoteChange what)
    {
        if ((what & EmoteChange.List) != 0 && View.Newest != shown) (shown, reach) = (View.Newest, true);
        if ((what & EmoteChange.Search) != 0) { ShowSearch(View.Search, View.Line is { Focused: true }); PlacesChanged(); }
        if (about != 0 && PopupName != null && View.Find(about) == null) ClosePopup();
        Mark(grid);
    }
    bool reach;
    /// <summary>The search field came or went.</summary>
    public Action PlacesChanged = static () => { };

    // ---- the search

    public int SearchTextSize => M.S(42);
    protected override void SearchTapped() => View.Line?.Focus(true);
    protected override void SearchCleared() => View.ClearSearch();
    public void SearchTyped() => ShowSearch(View.Search, View.Line is { Focused: true });
    /// <summary>The field was left: the list is that of what is written in it.</summary>
    public void SearchLeft() { ShowSearch(View.Search, false); View.PickSearch(); }
    protected override bool LeaveSearch()
    {
        if (View.Line is not { Focused: true } line) return false;
        line.Focus(false);
        return true;
    }

    // ---- the grid

    bool details;

    protected override void Build(PhoneArea area)
    {
        if (area != grid) return;
        int g = M.Gap;
        var content = ContentOf(grid);
        var l = grid.List;
        int columns = Math.Max(3, (content.W + g) / (M.S(TileWidth) + g)), wide = (content.W - (columns - 1) * g) / columns;
        // the pictures give way a little when one more row fits then
        int size = M.S(34), rest = 2 * PhoneKit.LinePitch(size) + M.S(38), most = M.S(Picture), fit = (content.H + g) / (most + rest + g) + 1, pic = (content.H + g) / fit - g - rest;
        if (pic < M.S(LeastPicture)) pic = most;
        int count = View.Emotes.Count, rows = (count + columns - 1) / columns, high = Rows(l, content, pic + rest, rows);
        l.Sized();
        if (reach && View.IndexOf(shown) is >= 0 and var at) l.Scroll.Jump(Math.Clamp(at / columns * l.Row, 0, Math.Max(0, l.Content - l.View.H)));
        reach = false;
        Near(l, rows, row =>
        {
            for (int c = 0, i = row * columns; c < columns && i < count; c++, i++)
            {
                var e = View.Emotes[i];
                uint id = e.Id;
                var p = Card(Named("emote ", id), new PhoneRect(c * (wide + g), row * l.Row, wide, high), () => Tapped(id), PhoneLook.Card);
                (p.Key, p.Hold, p.Dot) = (id.ToString(System.Globalization.CultureInfo.InvariantCulture), () => ShowAbout(id), e.IsNew);
                p.Icons.Add(new PhoneIcon(e.Icon, new PhoneRect(p.Box.X + (wide - pic) / 2, p.Box.Y + M.S(14), pic, pic), e.Locked ? 0x5a5a5au : PhoneKit.White));
                if (e.Favorite && View.HasTools) p.Icons.Add(new PhoneIcon(Star, new PhoneRect(p.Box.X + M.S(10), p.Box.Y + M.S(12), M.S(36), M.S(36)), PhoneKit.White));
                int top = p.Box.Y + M.S(14) + pic, room = high - (top - p.Box.Y);
                var (lines, letters) = Kit.Fit(PhoneMarkup.Text(View.NameOf(id)), size, wide - 2 * g, 2 * PhoneKit.LinePitch(size) + M.S(8), 2);
                int pitch = PhoneKit.LinePitch(letters), middle = top + room / 2 - (lines.Length - 1) * pitch / 2;
                for (int n = 0; n < lines.Length; n++) Kit.Put(p, lines[n], letters, e.Locked ? PhoneKit.Quiet : PhoneKit.White, p.Box.X + wide / 2, middle + n * pitch, wide - 2 * g, cut: true, align: PhoneAlign.Middle);
                l.Parts.Add(p);
            }
        });
        Barred(grid);
        var foot = new List<PhoneKit.Cell>();
        if (View.HasTools)
        {
            foot.Add(new("favorites", T(FavoritesLabel), View.PickFavoriteOnly, Look: Lit(View.FavoriteOnly), Key: View.FavoriteOnly ? "on" : "off"));
            foot.Add(new("newest", T(NewestLabel), View.PickOrder, Look: Lit(View.Descending), Key: View.Descending ? "on" : "off"));
        }
        foot.Add(new("details", T(DetailsLabel), () => { details = !details; Mark(grid); }, Look: Lit(details), Key: details ? "on" : "off"));
        Kit.ButtonRow(grid.Parts, "foot", FootOf(grid), foot, M.S(42));
    }
    static PhoneLook Lit(bool on) => on ? PhoneLook.CellOn : PhoneLook.Cell;
    static string Named(string what, uint id) => what + id.ToString(System.Globalization.CultureInfo.InvariantCulture);

    void Tapped(uint id)
    {
        if (details) ShowAbout(id); else View.Use(id);
    }

    // ---- about one of them

    uint about;

    void ShowAbout(uint id)
    {
        if (View.Find(id) is not { } e) return;
        about = id;
        Sheet.Clear();
        (Sheet.Name, Sheet.Slot) = (PhoneMarkup.Text(View.NameOf(id)), 0);
        if (View.WordsOf(id) is { Length: > 0 } words) Sheet.Lines.Add(new PhoneLine(PhoneLineKind.Main, PhoneMarkup.Text(words), PhoneKit.White));
        if (View.Tip(id) is { } tip)
        {
            if (tip.TryGetValue("skillPeriod", out var until) && until is string { Length: > 0 } period) Sheet.Limit = PhoneMarkup.Text(period);
            if (tip.TryGetValue("skillDescription", out var told) && told is string { Length: > 0 } desc)
                foreach (string line in PhoneMarkup.Text(desc).Split('\n')) if (line.Length > 0) Sheet.Lines.Add(new PhoneLine(PhoneLineKind.Main, line, Soft));
        }
        Sheet.Main = new("use", T("$s_ms2godot_bag_use"), () => { ClosePopup(); View.Use(id); }, Look: PhoneLook.Yellow);
        if (View.HasTools) Sheet.Row.Add(new("favorite", T(FavoritesLabel), () => { View.PickFavorite(id); if (View.Find(id) != null) ShowAbout(id); }, Look: Lit(e.Favorite), Key: e.Favorite ? "on" : "off"));
        if (View.HasKeys) Sheet.Row.Add(new("preview", T("$s_ms2godot_bag_preview"), () => { ClosePopup(); View.Preview(id); }));
        if (View.HasKeys && QuickSlots > 0 && !e.Locked) Sheet.Row.Add(new("quick slot", T("$s_ms2godot_bag_quick_slot"), () => PickSlot(id)));
        ShowSheet(grid, p => p.Icons.Add(new PhoneIcon(e.Icon, p.Box.Less(M.S(10)))));
    }

    /// <summary>The quick slots the player may fill; a tap on one puts the emote there.</summary>
    void PickSlot(uint id) => OpenPopup(QuickPopup, grid.Box, () =>
    {
        // as many side by side as a finger can tell apart
        int g = M.Gap, title = M.S(70), count = 0, across = Math.Clamp((grid.Box.W - 3 * g) / (M.Tap + g), 1, 6);
        for (int i = 0; i < QuickSlots; i++) if (QuickFree(i)) count++;
        int cell = Math.Min(Math.Max(M.S(170), M.Tap), (grid.Box.W - 2 * g - (across + 1) * g) / across), rows = (count + across - 1) / across, w = across * (cell + g) + g, h = title + rows * (cell + g) + 2 * g;
        var inside = PopupPanel(grid.Box.X + (grid.Box.W - w) / 2, grid.Box.Y + (grid.Box.H - h) / 2, w, h);
        Popup.Parts.Add(Kit.Text("title", T("$s_ms2godot_bag_place"), M.S(42), PhoneKit.Gold, inside.X + g, inside.Y + title / 2, width: inside.W - 2 * g));
        for (int i = 0, n = 0; i < QuickSlots; i++)
        {
            if (!QuickFree(i)) continue;
            int quick = i;
            var box = new PhoneRect(inside.X + n % across * (cell + g), inside.Y + title + g + n / across * (cell + g), cell, cell);
            var p = Kit.SlotAt("quick " + Id(i), -1, box, () => { ClosePopup(); PutQuick(id, quick); });
            if (QuickIcon(i) is { Length: > 0 } icon) p.Icons.Add(new PhoneIcon(icon, box.Less(Math.Max(1, cell / 9))));
            Popup.Parts.Add(p);
            n++;
        }
    });
}
