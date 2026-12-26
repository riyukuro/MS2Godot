using Ms2.Ui.Items;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The window of a scroll laid out for fingers: the item with what will become of it, the items of the bag the scroll can be used on, and
/// what the scroll does with the large button under it. What it shows and what its button does are the desktop window's
/// (<see cref="ScrollWindowState"/>).
/// </summary>
public sealed class PhoneScrollWindow : PhoneUpgradeWindow
{
    /// <summary>The rules of the window, whose changes mark the areas that show them.</summary>
    sealed class Table(PhoneScrollWindow w) : ScrollWindowState, IScrollWindow
    {
        public bool Going => Runs;
        public override bool CoversStage => true;
        public override bool ListsBag => true;
        public void Go(double dt) => Step(dt);
        protected override void Mark(ScrollDirty what) => w.Take(what);
        public override void Wake() => w.Wake();
        public override bool StepBack() => w.TakeBack();
    }
    readonly Table table;
    public ScrollWindowState State => table;
    readonly ScrollPlan plan;
    readonly PhoneSheet told = new();
    string title;

    public PhoneScrollWindow(PhoneKit kit, ScrollPlan plan) : base(kit) => (table, this.plan) = (new Table(this), plan);

    /// <summary>The words that wait for the translator.</summary>
    public void Start()
    {
        MostLabel = T(ScrollPlan.StepWords[^1]);
        MarkAll();
    }

    public override bool ShowsFilm => false;

    void Take(ScrollDirty what)
    {
        if (title != table.Board.Title) SetTitle(PhoneMarkup.Text(T(title = table.Board.Title)), null);
        if ((what & (ScrollDirty.Page | ScrollDirty.Texts | ScrollDirty.Slots | ScrollDirty.Values)) != 0) { Mark(item); Mark(materials); }
        if ((what & (ScrollDirty.Button | ScrollDirty.Count)) != 0) Mark(materials);
        if ((what & ScrollDirty.Choices) != 0 || (what & (ScrollDirty.Page | ScrollDirty.Values)) != 0 && plan.ShowsValues || (Makes || plan.Beside) && (what & (ScrollDirty.Slots | ScrollDirty.Count)) != 0 || OthersAreIn()) Mark(items);
        Wake();
    }

    public override bool Counting => base.Counting || table.Going;
    public override void Advance(double dt)
    {
        base.Advance(dt);
        table.Go(dt);
    }

    // ---- layout

    ScrollBoard Board => table.Board;
    /// <summary>The scroll makes something new and takes no item of the bag: what it takes stands where the bag's items are else.</summary>
    bool Makes => plan.Kind == ScrollKind.Exchange;
    string SaidIn(string field) => Board.TextOf(field) is { Length: > 0 } text ? T(text) : null;

    void Tell(PhoneSheet sheet, string text, PhoneLineKind kind = PhoneLineKind.Main, uint color = PhoneKit.White)
    {
        if (text != null) sheet.Lines.AddRange(PhoneMarkup.Plain(text, color, kind));
    }

    protected override void BuildItem()
    {
        values.Clear();
        if (Makes) { BuildMade(); return; }
        if (Board.Item == 0)
        {
            item.List.Clear();
            Tell(values, SaidIn(plan.EmptyField));
            TellLevels();
            var under = Whole(item);
            if (ShowsMade) under = Made(under with { Y = under.Y + under.H - MadeHeight, H = MadeHeight }) with { Y = under.Y, H = under.H - MadeHeight };
            SheetLines(item, values, under);
            return;
        }
        // while the player chooses between two sets, the rest of the item is there to compare
        if (Board.Choice != null && TipOf(Board.Slots[0].Binding) is { } tip) ItemSheet.Fill(values, tip, "", "");
        var room = Head(Board.ItemName, Board.Slots[0].Binding);
        if (Board.Values is { } own)
        {
            var lines = PhoneMarkup.Plain(own.Text, PhoneKit.White, PhoneLineKind.Main);
            if (own.Open) { LockRows(room, lines, Math.Max(0, lines.Count - own.Count), [], own.Keeps, table.Keep); return; }
            values.Lines.AddRange(lines.Select(static l => l with { Ranged = true }));
        }
        foreach (string field in plan.ItemFields) Tell(values, SaidIn(field));
        TellLevels();
        bool first = true;
        foreach (var change in Board.Changes)
        {
            values.Lines.Add(new PhoneLine(PhoneLineKind.Main, PhoneMarkup.Text(change.Name), PhoneKit.White, PhoneMarkup.Text(change.Before) + " > " + PhoneMarkup.Text(change.After), Gain) { Parted = first });
            first = false;
        }
        // what comes of the item stands under it
        if (ShowsMade) room = Made(room);
        if (Board.Gauge is { } far)
        {
            int high = M.S(72);
            Gauge(item.Parts, "item", new PhoneRect(room.X, room.Y + room.H - high, room.W, high), far.Share, far.Text);
            room = room with { H = room.H - high - M.Gap };
        }
        SheetLines(item, values, room);
    }

    bool ShowsMade => !plan.Beside && plan.Slots.Count > 1 && Board.Slots.Count > 1 && Board.Slots[1] is var made && (ItemAt(made.Binding) != 0 || made.Name.Length > 0);
    int MadeHeight => M.Button + 2 * M.Gap;
    PhoneRect Made(PhoneRect room) => Becomes(room, 0, Board.Slots[1].Name, Board.Slots[1].Binding);

    /// <summary>The level the item is for, and the one of what it becomes.</summary>
    void TellLevels()
    {
        if (ShowsMade && Board.Slots[0].Level is { Length: > 0 } now && Board.Slots[1].Level is { Length: > 0 } then)
            values.Lines.Add(new PhoneLine(PhoneLineKind.Main, PhoneMarkup.Text(now) + " > " + PhoneMarkup.Text(then), Gain));
    }

    // ---- something new

    void BuildMade()
    {
        if (Board.Slots.Count < 2) { item.List.Clear(); return; }
        var made = Board.Slots[1];
        // nothing is chosen here, so what is made has the room to say what it is
        if (TipOf(made.Binding) is { } tip) ItemSheet.Fill(values, tip, "", "");
        SheetLines(item, values, Head(made.Name, made.Binding));
    }

    /// <summary>What the scroll takes, a row each: the scrolls themselves, then the materials, with how many there are and how many go.</summary>
    void BuildNeeds()
    {
        NoList(items);
        var room = Whole(items);
        int g = M.Gap, size = M.Text(44), pitch = PhoneKit.LinePitch(size), rows = 0;
        needs.Clear();
        for (int i = 0; i < Board.Slots.Count; i++)
        {
            if (i == 1 || Board.Slots[i].Binding == null) continue;
            rows++;
            // the count keeps its colours, which tell what is missing
            var said = PhoneMarkup.Plain(Board.Slots[i].Name, PhoneKit.White);
            var runs = said.Count > 0 ? said[0].Runs.ToArray() : [];
            needs.Add((i, runs, (int)Math.Ceiling(Kit.Width(string.Concat(runs.Select(static x => x.Text)), size))));
        }
        if (rows == 0) return;
        int high = Math.Min(M.S(188), (room.H - (rows - 1) * g) / rows), y = room.Y, left = high + g, right = room.W - g;
        // with one name too long to stand beside its count, all of them stand over theirs
        bool over = needs.Exists(n => Kit.Width(PhoneMarkup.Text(Board.Slots[n.Slot].Shows ?? ""), size) + n.Wide + g > right - left) && high >= 2 * pitch;
        // the names keep one size, the longest one's
        int lettered = size, names = high - pitch;
        if (over) foreach (var n in needs) lettered = Math.Min(lettered, Kit.Fit(PhoneMarkup.Text(Board.Slots[n.Slot].Shows ?? ""), size, right - left, names, 2).Item2);
        int apart = PhoneKit.LinePitch(lettered);
        foreach (var (i, runs, wide) in needs)
        {
            var need = Board.Slots[i];
            var box = new PhoneRect(room.X, y, high, high);
            string name = "need " + i;
            if (over)
            {
                var slot = Kit.SlotAt(name, 1 + i, box, null);
                Holds(slot, need.Binding, tapped: true);
                items.Parts.Add(slot);
                var line = PhoneMarkup.Plain(need.Shows ?? "", PhoneKit.White);
                uint color = line.Count > 0 && line[0].Runs.Count > 0 ? line[0].Runs[0].Color : PhoneKit.White;
                string[] lines = Kit.Fit(PhoneMarkup.Text(need.Shows ?? ""), lettered, right - left, names, 2).Item1;
                int top = y + (high - pitch - lines.Length * apart) / 2;
                for (int l = 0; l < lines.Length; l++) items.Parts.Add(Kit.Text(name + " name " + l, lines[l], lettered, color, room.X + left, top + l * apart + apart / 2, width: right - left));
                items.Parts.Add(Kit.Line(name + " count", runs, size, room.X + left, top + lines.Length * apart, pitch));
            }
            else
            {
                SlotRow(name, 1 + i, box, need.Binding, need.Shows, room.X + right - wide - g, items);
                items.Parts.Add(Kit.Line(name + " count", runs, size, room.X + right - wide, y + (high - pitch) / 2, pitch));
            }
            y += high + g;
        }
    }
    readonly List<(int Slot, PhoneRun[] Runs, int Wide)> needs = new();

    protected override void BuildItems()
    {
        if (Makes) BuildNeeds();
        else if (Board.Choice is { } choice) SetCards(choice.Before, choice.After, choice.Chosen, table.Choose);
        else Bag(Board.Choices, table.Pick, IsIn);
    }

    /// <summary>The items in the window when the list was drawn: one can come in later than it is chosen, when the server has answered.</summary>
    readonly List<long> within = new();

    bool OthersAreIn()
    {
        var slots = Board.Slots;
        bool same = within.Count == slots.Count;
        for (int i = 0; same && i < slots.Count; i++) same = within[i] == ItemAt(slots[i].Binding);
        if (same) return false;
        within.Clear();
        foreach (var slot in slots) within.Add(ItemAt(slot.Binding));
        return true;
    }

    bool IsIn(long uid)
    {
        foreach (var slot in Board.Slots) if (ItemAt(slot.Binding) == uid) return true;
        return false;
    }

    protected override void BuildMaterials()
    {
        materials.Parts.Add(Kit.Button("use", FootOf(materials), T(Board.Label), table.Press, PhoneLook.Yellow, table.ButtonOn ? null : "", M.Big));
        told.Clear();
        int counted = 0;
        materials.List.Clear();
        foreach (string field in plan.TaskFields) Tell(told, SaidIn(field), color: plan.Warnings.Contains(field) ? PhoneKit.Bad : PhoneKit.White);
        var room = ContentOf(materials);
        if (!Makes && Board.Slots.Count > plan.Slots.Count)
        {
            int places = Math.Max(4, Board.Slots.Count - plan.Slots.Count);
            MaterialRow(places, [.. Board.Slots.Skip(plan.Slots.Count).Select((n, i) => ("material " + i, i, new EnchantSlotLine(n.Binding, n.Name)))]);
            int high = CostHeight(places) - M.Text(56) + M.Gap;
            room = room with { Y = room.Y + high, H = room.H - high };
        }
        // the item that lets values be kept, where they can be
        if (plan.Beside && Board.Slots.Count > 1 && (Board.Values is { Open: true } || ItemAt(Board.Slots[1].Binding) != 0))
        {
            MaterialRow(4, [("beside", 0, new EnchantSlotLine(Board.Slots[1].Binding, ""))]);
            int high = CostHeight(4) - M.Text(56) + M.Gap;
            room = room with { Y = room.Y + high, H = room.H - high };
        }
        if (Board.Count is { } count)
        {
            if (count.Open)
            {
                var row = new PhoneRect(room.X, room.Bottom - (Board.Fee != null ? M.Text(56) + M.Gap : 0) - M.Button, room.W, M.Button);
                AmountRow(materials.Parts, row, count.Value, count.Most, count.Most, PhoneMarkup.Text(T(Board.TextOf("m_tfCount") ?? "")), T("$s_common_confirm"), T("$s_common_cancel"), n => table.SetCount(n));
                int head = M.Text(56);
                materials.Parts.Add(Kit.Text("count", PhoneMarkup.Text(T(Board.TextOf("m_tfCount") ?? "")), M.Text(44), PhoneKit.Gold, row.X + row.W / 2, row.Y - head / 2 - M.Gap / 2, PhoneAlign.Middle, row.W));
                counted = M.Button + head + 2 * M.Gap;
            }
            else Tell(told, SaidIn("m_tfCountNotice"));
        }
        if (Board.Fee != null)
        {
            int high = M.Text(56);
            materials.Parts.Add(Price(Board.Fee, room.X + room.W / 2, room.Bottom - high / 2, room.W - 2 * M.Gap));
            room = room with { H = room.H - high - M.Gap };
        }
        room = room with { H = room.H - counted };
        SheetLines(materials, told, room);
    }
}
