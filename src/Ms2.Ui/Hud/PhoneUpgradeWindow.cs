using Ms2.Ui.Items;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// A window at the smith's laid out for fingers, in the three parts all of them have: the item with its values left, the items to choose
/// from in the middle, and what the work takes with the large button under it at the right thumb. Holding a slot shows its item.
/// </summary>
public abstract class PhoneUpgradeWindow : PhoneWindow
{
    /// <summary>The width it needs at the reference height between the safe edges.</summary>
    public const int LayoutWidth = ItemWidth + ItemsLeast + MaterialsWidth + 2 * 16;
    const int ItemWidth = 904, ItemsLeast = 800, MaterialsWidth = 760;
    /// <summary>The numbers of the materials' slots, after every number a slot of a list can have.</summary>
    const int MaterialSlot = 10000;
    /// <summary>All pictures of the client the window shows, to be made before it opens.</summary>
    public static readonly string[] Pictures = Array.Empty<string>();

    protected readonly PhoneArea item, items, materials;
    public PhoneArea Item => item;
    public PhoneArea Items => items;
    public PhoneArea Materials => materials;

    public Func<string, string> Translate = static key => key;
    /// <summary>The tooltip of a slot's item; null without one.</summary>
    public Func<string, IReadOnlyDictionary<string, object>> Tip = static _ => null;
    protected string T(string key) => Translate(key);

    /// <summary>A value that rises.</summary>
    protected const uint Gain = 0x7ED321;
    protected readonly PhoneSheet values = new();
    readonly PhoneSheet details = new();

    protected PhoneUpgradeWindow(PhoneKit kit) : base(kit)
    {
        int g = M.Gap, left = M.S(ItemWidth), right = M.S(MaterialsWidth);
        item = AddArea("item", Inside.X, left, true);
        items = AddArea("items", Inside.X + left + g, Inside.W - left - right - 2 * g, true);
        materials = AddArea("materials", Inside.Right - right, right, true);
        int close = M.S(248);
        CloseEdges = new PhoneRect(materials.Box.Right - close, materials.Box.Y, close, materials.Box.H);
    }

    public virtual void Closed() => Rest();

    // ---- the film

    /// <summary>The film of a result stands over the item's half.</summary>
    public abstract bool ShowsFilm { get; }

    /// <summary>The part of the desktop window the film takes up.</summary>
    protected virtual (double Width, double Height) FilmSize => (EnchantWindow.PanelWidth, EnchantWindow.PanelHeight);

    /// <summary>Whether only that part shows, and nothing of the desktop window around it.</summary>
    protected virtual bool CutsFilm => false;

    /// <summary>Where the film's panel stands and how large: whole, in the middle of the item's half and inside its line.</summary>
    public (PhoneRect Box, double X, double Y, double Scale) FilmPlace
    {
        get
        {
            var box = item.Box.Less(M.S(6));
            var (width, height) = FilmSize;
            double scale = Math.Min(box.W / width, box.H / height);
            double x = box.X + (box.W - scale * width) / 2, y = box.Y + (box.H - scale * height) / 2;
            return (CutsFilm ? new((int)x, (int)y, (int)(scale * width), (int)(scale * height)) : box, x, y, scale);
        }
    }

    // ---- changes

    protected void Fill(string binding)
    {
        foreach (var a in Areas)
        {
            foreach (var p in a.Parts) if (p.Binding == binding) MarkSlot(a, p.Slot);
            if (a.List != null) foreach (var p in a.List.Parts) if (p.Binding == binding) MarkSlot(a, p.Slot);
        }
    }

    /// <summary>Back: what is open over the window first, then the window.</summary>
    protected bool TakeBack()
    {
        Back();
        return true;
    }

    // ---- layout

    protected abstract void BuildItem();
    protected abstract void BuildItems();
    protected abstract void BuildMaterials();

    protected override void Build(PhoneArea a)
    {
        if (a == item) BuildItem();
        else if (a == items) BuildItems();
        else if (a == materials) BuildMaterials();
    }

    /// <summary>An area's room down to where the big button of the others ends.</summary>
    protected PhoneRect Whole(PhoneArea a) => ContentOf(a) with { H = FootTop + M.Foot - ContentTop };

    protected static void NoList(PhoneArea a)
    {
        a.List.Clear();
        (a.List.View, a.List.Bar, a.List.Content) = (default, default, 0);
        a.List.Sized();
    }

    /// <summary>The item's slot and name, over a line in a second colour; the room below them.</summary>
    protected PhoneRect Head(string name, string binding)
    {
        var line = PhoneMarkup.Plain(name ?? "", PhoneKit.White);
        values.Name = PhoneMarkup.Text(name ?? "");
        values.NameColor = line.Count > 0 && line[0].Runs.Count > 0 ? line[0].Runs[0].Color : PhoneKit.White;
        (values.Slot, values.Binding) = (0, binding);
        var room = Whole(item);
        item.List.Clear();
        item.List.Bar = default;
        SheetHead(item, values, room with { H = M.Foot });
        Holds(item.Parts[0], binding, tapped: true);
        return new PhoneRect(room.X, room.Y + M.Foot + M.Gap, room.W, room.H - M.Foot - M.Gap);
    }

    /// <summary>The slots of the item's half: the item, then what it becomes or what comes out.</summary>
    public const int ChosenSlot = 0, ResultSlot = 1;

    /// <summary>A row for what comes of the item: its slot and its name under a line; the room below.</summary>
    protected PhoneRect Becomes(PhoneRect room, int index, string name, string binding)
    {
        int g = M.Gap, size = M.Button;
        item.Parts.Add(Kit.Divider(room.X, room.Y, room.W));
        SlotRow("result " + index, ResultSlot + index, new PhoneRect(room.X, room.Y + g, size, size), binding, name, room.Right - g);
        int used = size + 2 * g;
        return new PhoneRect(room.X, room.Y + used, room.W, room.H - used);
    }

    /// <summary>A slot of the item's half and the text beside it, in two lines where one would be small; the slot.</summary>
    protected PhonePart SlotRow(string row, int number, PhoneRect box, string binding, string text, int right, PhoneArea area = null)
    {
        var parts = (area ?? item).Parts;
        var slot = Kit.SlotAt(row, number, box, null);
        if (!string.IsNullOrEmpty(binding)) Holds(slot, binding, tapped: true);
        parts.Add(slot);
        var line = PhoneMarkup.Plain(text ?? "", PhoneKit.White);
        uint color = line.Count > 0 && line[0].Runs.Count > 0 ? line[0].Runs[0].Color : PhoneKit.White;
        int x = box.Right + M.Gap, wide = right - x;
        var (names, letters) = Kit.Fit(PhoneMarkup.Text(text ?? ""), M.Text(44), wide, box.H, 2);
        for (int i = 0; i < names.Length; i++)
            parts.Add(Kit.Text($"{row} name {i}", names[i], letters, color, x, box.Y + (int)Math.Round((i + .5) * box.H / names.Length), width: wide));
        return slot;
    }

    /// <summary>The bag's items, in as many whole rows as the area has room for.</summary>
    protected void Bag(IReadOnlyList<string> bindings, Action<long> tap, Func<long, bool> chosen) => Bag(Whole(items), bindings, tap, chosen);

    /// <summary>The same in a part of the area.</summary>
    protected void Bag(PhoneRect room, IReadOnlyList<string> bindings, Action<long> tap, Func<long, bool> chosen)
    {
        if (bindings.Count == 0) { NoList(items); return; }
        int g = M.Gap, rows = Math.Max(1, (int)Math.Floor((room.H + g) / (double)(M.S(188) + g) + 0.02)), cell = (room.H - (rows - 1) * g) / rows;
        Grid(items, room, cell, bindings, tap, chosen);
    }

    /// <summary>Which item stands in a slot of the lists. The names of most slots end in it; a window with other names says it itself.</summary>
    public Func<string, long> ItemAt = EnchantWindowState.UidOf;

    protected void Grid(PhoneArea a, PhoneRect room, int cell, IReadOnlyList<string> bindings, Action<long> tap, Func<long, bool> chosen)
    {
        int g = M.Gap, columns = Math.Max(1, (room.W + g) / (cell + g)), wide = columns * (cell + g) - g;
        string area = a.Name;
        Kit.Slots(a.List, room with { X = room.X + (room.W - wide) / 2, W = wide }, columns, cell, bindings.Count, i => area + " " + i,
            i => { if (i < bindings.Count) tap(ItemAt(bindings[i])); });
        for (int i = 0; i < a.List.Parts.Count; i++)
        {
            var p = a.List.Parts[i];
            Holds(p, bindings[i], tapped: false);
            p.Chosen = chosen(ItemAt(bindings[i]));
        }
        a.List.Bar = a.List.Content > a.List.View.H ? new PhoneRect(a.Box.Right - M.S(11), a.List.View.Y, M.S(6), a.List.View.H) : default;
    }

    /// <summary>The slot shows this item; holding it, or a tap where a tap does nothing else, opens what the item is.</summary>
    protected void Holds(PhonePart p, string binding, bool tapped)
    {
        if (string.IsNullOrEmpty(binding)) return;           // an empty slot
        p.Binding = binding;
        p.Hold = () => ShowDetails(binding);
        if (tapped) p.Tap = p.Hold;
    }

    // ---- the attributes of an item

    /// <summary>The attributes as rows to tap: the one with the golden closed lock stays as it is in the change, the others show an open one.</summary>
    protected void LockRows(PhoneRect room, List<PhoneLine> lines, int first, List<PhoneLine> sale, Func<int, bool> kept, Action<int> tap)
    {
        // the open lock is the wider one, as its shackle stands aside
        int g = M.Gap, sign = M.S(60), text = room.W - 5 * g - Math.Max(Wide("unlocked"), Wide("locked"));
        int Wide(string icon) => (int)Math.Round(sign * Kit.Font.Shape(icon));
        int size = M.Text(40), least = Math.Min(size, M.S(36));
        var rows = new List<List<PhoneRun[]>>();
        int Pitch() => PhoneKit.LinePitch(size);
        int High(int row) => Math.Max(M.Button, rows[row].Count * Pitch() + 2 * g);
        int whole;
        while (true)
        {
            rows.Clear();
            whole = 0;
            for (int i = 0; i < lines.Count + sale.Count; i++)
            {
                bool own = i >= first && i < lines.Count;
                rows.Add(Wrap((i < lines.Count ? lines[i] : sale[i - lines.Count]).Runs, size, own ? text : room.W - 2 * g));
                whole += own ? High(i) + g : rows[i].Count * Pitch();
            }
            if (whole <= room.H || size <= least) break;
            size = Math.Max(least, size - 2);
        }
        var list = item.List;
        list.View = room;
        list.Row = M.Button + g;
        int y = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            if (i < first || i >= lines.Count)
            {
                foreach (var runs in rows[i]) { list.Parts.Add(Kit.Line("item line " + list.Parts.Count, runs, size, g, y, Pitch())); y += Pitch(); }
                continue;
            }
            int n = i - first, high = High(i);
            bool on = kept(n);
            var p = new PhonePart
            {
                Name = "lock " + n, Kind = PhoneKind.Slot, Look = on ? PhoneLook.CardOn : PhoneLook.Card, Box = new PhoneRect(0, y, room.W, high),
                Tap = () => tap(n),
            };
            Lines(p, rows[i], size, 2 * g, y + (high - rows[i].Count * Pitch()) / 2);
            string icon = on ? "locked" : "unlocked";
            p.Icons.Add(new PhoneIcon(icon, new PhoneRect(room.W - 2 * g - Wide(icon), y + (high - sign) / 2, Wide(icon), sign), on ? PhoneKit.Gold : PhoneKit.Quiet));
            list.Parts.Add(p);
            y += high + g;
        }
        list.Content = Math.Max(0, y - (sale.Count == 0 ? g : 0));
        list.Sized();
        if (list.Content > room.H) list.Bar = new PhoneRect(item.Box.Right - M.S(13), room.Y, M.S(6), room.H);
    }

    /// <summary>Lines of a text as a part's own.</summary>
    protected void Lines(PhonePart p, List<PhoneRun[]> lines, int size, int x, int y)
    {
        int pitch = PhoneKit.LinePitch(size);
        foreach (var runs in lines) { p.Texts.AddRange(Kit.Line(p.Name, runs, size, x, y, pitch).Texts); y += pitch; }
    }

    /// <summary>The lines of a text; what stands in brackets, the range of an attribute, is not divided where it has room in one line.</summary>
    List<PhoneRun[]> Wrap(IReadOnlyList<PhoneRun> runs, int size, int width)
    {
        const char kept = '\u00a0';
        var whole = new PhoneRun[runs.Count];
        for (int i = 0; i < whole.Length; i++)
        {
            whole[i] = runs[i];
            if (runs[i].Text is not { } text || text.IndexOf('(') is not (>= 0 and var from) || text.IndexOf(')', from) is not (> 0 and var to)) continue;
            string range = text[from..(to + 1)];
            if (Kit.Width(range, size) < width - size) whole[i] = runs[i] with { Text = text[..from] + range.Replace(' ', kept) + text[(to + 1)..] };
        }
        var lines = Kit.Wrap(whole, size, width);
        foreach (var line in lines)
            for (int i = 0; i < line.Length; i++)
                if (line[i].Text != null) line[i] = line[i] with { Text = line[i].Text.Replace(kept, ' ') };
        return lines;
    }

    /// <summary>A text in the largest letters that let all of it stand in its room.</summary>
    protected (List<PhoneRun[]> Lines, int Size) Largest(string html, int width, int height)
    {
        var text = PhoneMarkup.Plain(html ?? "", PhoneKit.White, PhoneLineKind.Main);
        var lines = new List<PhoneRun[]>();
        for (int size = M.Text(42); ; size -= 2)
        {
            lines.Clear();
            foreach (var line in text) lines.AddRange(Wrap(line.Runs, size, width));
            if (lines.Count * PhoneKit.LinePitch(size) <= height || size <= M.S(30)) return (lines, size);
        }
    }

    /// <summary>The two sets of attributes to choose from, in the place of the bag's items, which do nothing until one is kept.</summary>
    protected void SetCards(string before, string after, int chosen, Action<int> tap)
    {
        NoList(items);
        int g = M.Gap;
        var room = Whole(items);
        int high = (room.H - g) / 2;
        for (int i = 0; i < 2; i++)
        {
            int n = i;
            bool on = chosen == n;
            var box = new PhoneRect(room.X, i == 0 ? room.Y : room.Bottom - high, room.W, high);
            var p = new PhonePart { Name = "set " + n, Kind = PhoneKind.Slot, Look = on ? PhoneLook.CardOn : PhoneLook.Card, Box = box, Row = "sets", Chosen = on, Tap = () => tap(n) };
            var (lines, size) = Largest(n == 0 ? before : after, box.W - 4 * g, box.H - 2 * g);
            Lines(p, lines, size, box.X + 2 * g, box.Y + (box.H - lines.Count * PhoneKit.LinePitch(size)) / 2);
            items.Parts.Add(p);
        }
    }

    int MaterialCell(int places) => Math.Min(M.S(176), (ContentOf(materials).W - (places - 1) * M.Gap) / places);

    /// <summary>What the work takes, each in its place of <paramref name="places"/>, with how much of it the player has; the counts in
    /// letters of one size. What has a place beyond the last goes on in the next row. <paramref name="down"/>: how far below the area's top.</summary>
    protected void MaterialRow(int places, IReadOnlyList<(string Name, int Place, EnchantSlotLine Line)> taken, int down = 0)
    {
        var room = ContentOf(materials);
        room = room with { Y = room.Y + down };
        int cell = MaterialCell(places), most = M.Text(34), pitch = PhoneKit.LinePitch(most), letters = most;
        // with room to spare every material stands in the middle of its share; else they fill the row
        int share = room.W / places, first = cell + 2 * M.Gap <= share ? (share - cell) / 2 : 0, step = (room.W - cell - 2 * first) / (places - 1);
        // the count keeps clear of its neighbour, and of the edge
        int wider = Math.Min(step - M.Gap, cell + 2 * first - 2 * M.Gap);
        // the count keeps its colours, which tell what is missing
        var counts = new PhoneRun[taken.Count][];
        // as one text: the space between two colours counts too
        double Wide(PhoneRun[] runs) => Kit.Width(string.Concat(runs.Select(r => r.Text)), letters);
        for (int i = 0; i < counts.Length; i++)
        {
            var text = PhoneMarkup.Plain(taken[i].Line.Count ?? "", PhoneKit.White);
            counts[i] = text.Count > 0 ? text[0].Runs.ToArray() : Array.Empty<PhoneRun>();
            if (Wide(counts[i]) is var wide && wide > wider) letters = Math.Max(M.Least / 2, (int)(letters * wider / wide));
        }
        for (int i = 0; i < counts.Length; i++)
        {
            var (name, place, line) = taken[i];
            if (line.Binding == null) continue;
            var box = new PhoneRect(room.X + first + place % places * step, room.Y + place / places * RowStep(places), cell, cell);
            var p = Kit.SlotAt(name, MaterialSlot + place, box, null);
            Holds(p, line.Binding, tapped: true);
            materials.Parts.Add(p);
            if (counts[i].Length > 0)
                materials.Parts.Add(Kit.Line(name + " count", counts[i], letters, box.X + (int)Math.Round((cell - Wide(counts[i])) / 2), box.Bottom, pitch));
        }
    }

    /// <summary>From one row of materials to the next.</summary>
    int RowStep(int places) => MaterialCell(places) + PhoneKit.LinePitch(M.Text(34)) + M.Gap;

    /// <summary>How high a row of materials and the price under it are.</summary>
    protected int CostHeight(int places) => RowStep(places) - M.Gap + M.Text(56);

    /// <summary>The price under the <paramref name="rows"/> of materials; where the room below it begins.</summary>
    protected int Fee(string fee, int places, int rows = 1, int down = 0)
    {
        var room = ContentOf(materials);
        int y = room.Y + down + rows * RowStep(places) - M.Gap;
        materials.Parts.Add(Price(fee, room.X + room.W / 2, y + M.Text(56) / 2, room.W - 2 * M.Gap));
        return y + M.Text(56);
    }

    /// <summary>A price with the coin of its text behind it, wherever the text has it, both in the middle of their room.</summary>
    protected PhonePart Price(string fee, int middle, int y, int width)
    {
        string words = PhoneMarkup.Text(fee ?? "").TrimEnd(), coin = null;
        foreach (var line in PhoneMarkup.Paragraphs(fee, PhoneKit.White)) foreach (var run in line) coin = run.Icon ?? coin;
        int size = M.Text(38);
        if (coin == null || words.Length == 0) return Kit.Text("fee", words, size, PhoneKit.White, middle, y, PhoneAlign.Middle, width);
        var p = Kit.Text("fee", words, size, PhoneKit.White, middle, y, PhoneAlign.Middle, width - Kit.SignWidth(coin, size) - PhoneKit.SignGap(size));
        size = p.LabelSize;
        int wide = Kit.SignWidth(coin, size), high = PhoneKit.SignHeight(size), gap = PhoneKit.SignGap(size);
        p = Kit.Text("fee", p.Label, size, PhoneKit.White, middle - (wide + gap) / 2, y, PhoneAlign.Middle);
        p.Icons.Add(new PhoneIcon(coin, new PhoneRect(p.Box.Right + gap, y - high / 2, wide, high)));
        return p;
    }

    // ---- what an item is

    /// <summary>What there is to say about a slot's item, null for nothing.</summary>
    protected virtual IReadOnlyDictionary<string, object> TipOf(string binding) => Tip(binding);

    protected void ShowDetails(string binding)
    {
        if (binding == null || TipOf(binding) is not { } tip) return;
        details.Clear();
        ItemSheet.Fill(details, tip, "", "");
        (details.Slot, details.Binding) = (0, binding);
        details.Main = new PhoneKit.Cell("item ok", T("$s_worldmap_setting_ok"), ClosePopup, Look: PhoneLook.Yellow);
        OpenPopup("item", items.Box, () =>
        {
            PopupPanel(items.Box.X, items.Box.Y, items.Box.W, items.Box.H);
            BuildSheet(Popup, details);
        });
    }
}
