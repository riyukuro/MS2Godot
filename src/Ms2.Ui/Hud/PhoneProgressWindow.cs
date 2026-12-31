using System.Globalization;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>What the phone's pages of the player's progress have in common: the cards, the panel of an item, and the rewards on the way
/// to a level as a column of cards.</summary>
public abstract class PhoneProgressWindow : PhoneWindow
{
    protected const uint Soft = 0xccd2da, Good = 0x9be04a;
    const double CloseWidth = 248;
    protected const string SheetPopup = "details", OkLabel = "$s_achieve_reward_filter_ok", WaitLabel = "$s_ms2godot_shop_wait";

    /// <summary>What the page shows, for the canvas that draws its items.</summary>
    public abstract WindowView Shown { get; }
    /// <summary>Gives the text of a "$key" in the player's language.</summary>
    public Func<string, string> Translate = static k => k;

    protected PhoneProgressWindow(PhoneKit kit, bool dims = true) : base(kit, dims: dims) { }
    /// <summary>A panel at one side of the screen, which leaves the rest to the game (<see cref="PhoneWindow"/>).</summary>
    protected PhoneProgressWindow(PhoneKit kit, (int X, int Width) across) : base(kit, dims: false, across: across) { }

    /// <summary>A window in the lower part of the screen, from <paramref name="top"/> down, which leaves the rest to the game.</summary>
    protected PhoneProgressWindow(PhoneKit kit, int top) : base(kit, top, dims: false) { }

    /// <summary>Where a figure that the engine renders stands under the parts of an area, null for none, and its picture's address by its size.</summary>
    public virtual (PhoneArea Area, PhoneRect Box)? Figure => null;
    public Func<int, int, string> FigureOf = static (_, _) => null;

    /// <summary>The page lies on the screen's own place and Back closes its innermost box.</summary>
    protected void Take(WindowView view)
    {
        int close = Dims ? M.S(CloseWidth) : M.Button;
        CloseEdges = new PhoneRect(Inside.Right - close, 0, close, M.Button);
        view.CentredSize = (M.Screen.Width, M.Screen.Height);
        view.CoversStage = true;
        view.Back = StepBack;
    }

    /// <summary>The words that wait for the translator.</summary>
    public abstract void Start();

    /// <summary>The name of the page's part that stands for a control of the movie a guide's arrow points at, null for none.</summary>
    public virtual string GuidePart(string name) => null;
    /// <summary>The window is gone from its stage.</summary>
    public void Closed() { Gone = true; Rest(); }
    protected bool Gone { get; private set; }

    protected string T(string key) => Translate(key);
    protected static string Number(long n) => n.ToString("N0", CultureInfo.InvariantCulture);
    protected static string Id(int n) => n.ToString(CultureInfo.InvariantCulture);

    protected static PhonePart Card(string name, PhoneRect box, Action tap, PhoneLook look = PhoneLook.Card) => new() { Name = name, Kind = PhoneKind.Field, Look = look, Box = box, Tap = tap, Clicks = tap != null };

    static string Plain(string s) => s.Contains('<') ? ChatFileLogger.StripHtml(s) : s;

    /// <summary>A switch, or one of a choice with the dots for <paramref name="yes"/> and <paramref name="no"/>.</summary>
    protected PhonePart Tick(string name, PhoneRect box, string key, bool on, Action tap, string yes = PhoneOptionWindow.BoxOn, string no = PhoneOptionWindow.BoxOff, PhoneLook look = PhoneLook.Cell, string why = null)
    {
        var p = Kit.Button(name, box, Plain(T(key)), tap, look, why: why, size: M.S(40), icon: on ? yes : no, iconHeight: M.S(56));
        p.Key = on ? "on" : "off";
        return p;
    }

    /// <summary>The lines of the sheet, and below them the places and the persons <paramref name="html"/> names, as buttons.</summary>
    protected void SheetWithLinks(PhoneArea a, PhoneRect room, string html, Action<string> follow)
    {
        var links = PhoneQuestWindow.Links(html);
        SheetLines(a, Sheet, room, links.Count > 0);
        if (links.Count == 0) return;
        var l = a.List;
        int g = M.Gap, y = l.Content + 2 * g, half = (l.View.W - g) / 2, lines = (links.Count + 1) / 2, step = M.Tap + g;
        if (y + lines * step - g > l.View.H)
        {       // a page that scrolls: the buttons stand on whole rows of the view, so none is cut where it comes to rest
            step = (l.View.H + g) / Math.Max(1, (l.View.H + g) / step);
            y = (l.Content + g + step - 1) / step * step;
        }
        for (int i = 0; i < links.Count; i++)
        {
            string address = links[i].Address;
            l.Parts.Add(Kit.Button("link " + Id(i), new PhoneRect(i % 2 * (half + g), y + i / 2 * step, links.Count == 1 ? l.View.W : half, M.Tap), PhoneMarkup.Text(links[i].Name), () => follow(address), size: M.S(38)));
        }
        l.Content = y + lines * step - g;
        l.Row = step;
        Barred(a);
    }

    // ---- the cooldown of an item

    const double ClockEvery = 0.25;
    PhoneArea cools;
    double clockIn;
    /// <summary>An item in the area shows how long it still cools down.</summary>
    public void Cools(PhoneArea area) => cools = area;
    public override void Advance(double dt)
    {
        base.Advance(dt);
        if (cools == null) { clockIn = ClockEvery; return; }
        if ((clockIn -= dt) > 0) return;
        clockIn = ClockEvery;
        var area = cools;
        cools = null;       // the picture says it again while it lasts
        Mark(area);
    }

    // ---- the panel of an item

    protected readonly PhoneSheet Sheet = new();

    /// <summary>An item's slot; a tap tells about it.</summary>
    protected PhonePart ItemAt(string name, PhoneRect box, ItemInfoSlot item, PhoneArea over, string row = null)
    {
        var p = Kit.SlotAt(name, 0, box, () => ShowItem(item, over), row);
        p.Shows = item;
        return p;
    }

    /// <param name="own">What the window itself says of it, null for the item's own tooltip.</param>
    protected void ShowItem(ItemInfoSlot item, PhoneArea over, IDictionary<string, object> own = null)
    {
        if ((own ?? Shown.TipOf(item)) is not IReadOnlyDictionary<string, object> tip) return;
        Sheet.Clear();
        ItemSheet.Fill(Sheet, tip, "", "");
        Sheet.Slot = 0;
        ShowSheet(over, p => p.Shows = item);
    }

    /// <summary>The sheet's button that shuts it, beside its own one if it has one.</summary>
    protected void SheetOk()
    {
        var ok = new PhoneKit.Cell("sheet ok", T(OkLabel), ClosePopup, Look: Sheet.Main == null ? PhoneLook.Yellow : PhoneLook.Grey);
        if (Sheet.Main == null) Sheet.Main = ok; else Sheet.Small.Add(ok);
    }

    /// <summary>Opens the panel with what <see cref="Sheet"/> holds; <paramref name="slot"/> says what its slot shows.</summary>
    protected void ShowSheet(PhoneArea over, Action<PhonePart> slot)
    {
        SheetOk();
        // over an area as wide as the page it is only as wide as its lines need
        int wide = Math.Min(over.Box.W, M.S(1400));
        OpenPopup(SheetPopup, over.Box, () =>
        {
            PopupPanel(over.Box.X + (over.Box.W - wide) / 2, over.Box.Y, wide, over.Box.H);
            BuildSheet(Popup, Sheet);
            foreach (var p in Popup.Parts) if (p.Kind == PhoneKind.Slot) { slot(p); break; }
        });
    }

    /// <summary>The panel of a thing that has only a tooltip's text: its first line is the name. <paramref name="act"/>: its button.</summary>
    protected void ShowText(IDictionary<string, object> tip, PhoneArea over, string icon, PhoneKit.Cell? act = null)
    {
        if (tip == null || !tip.TryGetValue("text", out var value) || value is not string text) return;
        Sheet.Clear();
        foreach (string line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            string plain = PhoneMarkup.Text(line);
            if (Sheet.Name.Length == 0) Sheet.Name = plain; else if (plain.Length > 0) Sheet.Lines.Add(new PhoneLine(PhoneLineKind.Main, plain, PhoneKit.White));
        }
        (Sheet.Slot, Sheet.Main) = (0, act);
        ShowSheet(over, p => { if (!string.IsNullOrEmpty(icon)) p.Icons.Add(new PhoneIcon(icon, p.Box.Less(M.S(10)))); });
    }

    // ---- the rewards on a way

    /// <summary>The rewards from the top to the bottom, each with its goal, how far the player is on the way to it, and its button.
    /// <paramref name="first"/>: the goal of the beginning, numbered -1, when it has one.</summary>
    protected void BuildPath(PhoneArea a, PhoneRect view, RewardPath path, Func<int, bool> can, Action<int> take, string takeLabel, Action<int> look = null, Func<int, bool> chosen = null, string first = null)
    {
        var l = a.List;
        int g = M.Gap, slot = Math.Max(M.S(150), M.Tap), high = Rows(l, view, Math.Max(slot + 2 * g, M.Tap + M.S(60) + 3 * g), path.Count + (first != null ? 1 : 0)), button = Math.Max(M.S(270), M.Tap);
        if (first != null)
        {
            var p = Card("goal start", new PhoneRect(0, 0, view.W, high), () => look(-1), chosen(-1) ? PhoneLook.CardOn : PhoneLook.Card);
            p.Chosen = chosen(-1);
            // no reward: it says what stands there in the window with a mouse, from the card's edge, so that no slot seems to be missing
            Kit.Put(p, PhoneMarkup.Text(first), M.S(42), PhoneKit.Gold, 2 * g, high / 2 - M.S(34), view.W - 4 * g);
            Kit.Put(p, PhoneMarkup.Text(T("$s_levelup_guide_start")).ReplaceLineEndings(" "), M.S(42), PhoneKit.White, 2 * g, high / 2 + M.S(34), view.W - 4 * g);
            l.Parts.Add(p);
        }
        for (int i = 0; i < path.Count; i++)
        {
            int n = i;
            var r = path[i];
            var p = Card("goal " + Id(r.Id), new PhoneRect(0, (first != null ? i + 1 : i) * l.Row, view.W, high), look == null ? null : () => look(n), (chosen?.Invoke(i) ?? r.State == PathState.Ready) ? PhoneLook.CardOn : PhoneLook.Card);
            p.Chosen = chosen?.Invoke(i) == true;
            p.Key = Id(r.Id);
            int x = 2 * g + slot, y = p.Box.Y, room = view.W - x - 2 * g;
            Kit.Put(p, PhoneMarkup.Text(r.Label), M.S(42), r.State == PathState.Locked ? PhoneKit.White : PhoneKit.Gold, x, y + g + M.S(26), room);
            l.Parts.Add(p);
            if (r.State != PathState.Taken) Gauge(l.Parts, Id(r.Id), new PhoneRect(x, p.Box.Bottom - g - M.S(42), room - button - g, M.S(42)), path.PartOf(i), "");
            if (!r.Bare)
            {
                var gift = Kit.SlotAt("item " + Id(r.Id), 0, new PhoneRect(g, y + (high - slot) / 2, slot, slot), () => { if (r.Reward is { } item) ShowItem(item, a); });
                gift.Shows = r;        // its item is made when it comes into sight
                l.Parts.Add(gift);
            }
            string why = can(i) ? null : r.State == PathState.Ready ? T(WaitLabel) : PhoneMarkup.Text(r.Label);
            var box = new PhoneRect(view.W - button - g, p.Box.Bottom - g - M.Tap, button, M.Tap);
            if (r.State == PathState.Taken) Kit.Put(p, "\u2713", M.S(60), Good, box.X + button / 2, box.Y + box.H / 2, button, align: PhoneAlign.Middle);
            else l.Parts.Add(Kit.Button("take " + Id(r.Id), box, takeLabel, () => { if (n < path.Count && path[n].Id == r.Id) take(n); }, PhoneLook.Yellow, why, M.S(40)));
        }
        Barred(a);
    }

    /// <summary>Items under each other, each a card with its name; a tap tells about it.</summary>
    protected void BuildItems(PhoneArea a, PhoneRect view, IReadOnlyList<ItemInfoSlot> items, int slot)
    {
        var l = a.List;
        int g = M.Gap, high = Rows(l, view, slot + 2 * g, items.Count);
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var p = Card("card " + Id(i), new PhoneRect(0, i * l.Row, view.W, high), () => ShowItem(item, a));
            string name = Shown.Model.Tables.ItemName(item.Item?.Data.Id ?? 0) ?? "";
            Kit.Put(p, PhoneMarkup.Text(name), M.S(42), PhoneKit.White, 2 * g + slot, p.Box.Y + high / 2, view.W - slot - 4 * g, cut: true);
            l.Parts.Add(p);
            l.Parts.Add(ItemAt("item " + Id(i), new PhoneRect(g, p.Box.Y + (high - slot) / 2, slot, slot), item, a));
        }
        Barred(a);
    }

    /// <summary>Puts the reward the player is at in sight. <paramref name="before"/>: so many cards stand before the first one.</summary>
    protected static void ShowNext(PhoneArea a, RewardPath path, int before = 0)
    {
        if (path.Count == 0) return;
        // whole cards show, the one of the reward among the first
        int shown = Math.Max(1, (a.List.View.H + a.List.Row / 2) / a.List.Row), first = Math.Clamp(path.Next + before - shown / 2, 0, Math.Max(0, path.Count + before - shown));
        a.List.Scroll.Jump(first * a.List.Row);
    }

    /// <summary>A button that is pressed several times in a row, as fast as the finger likes.</summary>
    protected static PhonePart Quick(PhonePart p) { p.Again = true; return p; }
}
