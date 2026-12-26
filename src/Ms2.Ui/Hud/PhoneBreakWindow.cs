using Ms2.Ui.Items;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The dismantle and the donation window laid out for fingers: the listed items left, the bag they come from in the middle, and right the
/// choices that list many at once, what is expected and the large button. What it shows and what its button does are the desktop window's
/// (<see cref="BreakWindowState"/>); the film stands over the listed items.
/// </summary>
public sealed class PhoneBreakWindow : PhoneWorkWindow
{
    /// <summary>The rules of the window, whose changes mark the areas that show them.</summary>
    sealed class Table(PhoneBreakWindow w, BreakKind kind) : BreakWindowState(kind), IBreakWindow
    {
        public bool Going => Runs;
        public void Go(double dt) => Step(dt);
        public bool CoversStage => true;
        public override (double Width, double Height) CentredSize => (w.M.Screen.Width, w.M.Screen.Height);
        // the film shows the list from its top
        public override int TopRow => 0;
        public override void ScrollTo(int row) { }         // the list shows what came in last by itself
        protected override void Mark(BreakDirty what) => w.Take(what);
        public override void Wake() => w.Wake();
        protected override void SlotFilled(string binding) => w.Filled(binding);
        public bool StepBack() => w.TakeBack();
    }
    readonly Table table;
    public BreakWindowState State => table;

    /// <summary>The numbers of the rows' slots, after every number a listed item can have.</summary>
    const int ResultSlots = 1000, PreviewSlots = 10000;
    readonly string title;
    readonly PhoneSheet about = new();
    BreakDirty film;
    bool filmShown;
    int shownItems;

    /// <summary>An item of the bag is to go in; a slot of the list is to be emptied.</summary>
    public Action<Item> PutIn = static _ => { };
    public Action<string> TakeOut = static _ => { };

    public PhoneBreakWindow(PhoneKit kit, BreakKind kind) : base(kit)
    {
        table = new Table(this, kind);
        title = kind == BreakKind.Donation ? "$s_itembreak_donation_title" : "$s_itembreak_title";
    }

    public void Begin()
    {
        SetTitle(T(title), null);
        MarkAll();
    }

    // ---- changes

    /// <summary>The film and the lights over its result; then the result's rows, all of them. A donation's thanks stays.</summary>
    public override bool ShowsFilm => table.Phase == BreakPhase.Running || table.Phase == BreakPhase.Result && (table.Kind == BreakKind.Donation || !table.FilmOver);
    protected override (double Width, double Height) FilmSize => BreakWindow.FilmBox(table.Kind) is var b ? (b.Width, b.Height) : default;
    protected override bool CutsFilm => true;

    /// <summary>What the film has to draw anew since this was last asked.</summary>
    public BreakDirty TakeFilm()
    {
        var f = film;
        film = BreakDirty.None;
        return f;
    }

    void Take(BreakDirty what)
    {
        film |= what & (BreakDirty.Motion | BreakDirty.Sparks | BreakDirty.Items);
        if ((what & BreakDirty.Items) != 0 || filmShown != ShowsFilm) Mark(item);
        filmShown = ShowsFilm;
        if ((what & (BreakDirty.Items | BreakDirty.Buttons)) != 0) Mark(items);
        if ((what & BreakDirty.Texts) != 0) Mark(item);
        if ((what & (BreakDirty.Buttons | BreakDirty.Choices | BreakDirty.Preview | BreakDirty.Texts)) != 0) Mark(materials);
        Wake();
    }

    void Filled(string binding)
    {
        Mark(item);
        Mark(items);
        film |= BreakDirty.Items;
        Wake();
    }

    // the film rests while it is not shown: what it missed is drawn when it comes
    public override bool Dirty => base.Dirty || ShowsFilm && film != BreakDirty.None;
    public override bool Counting => base.Counting || table.Going;
    public override void Advance(double dt)
    {
        base.Advance(dt);
        table.Go(dt);
        if (filmShown != ShowsFilm) Take(BreakDirty.Items);
    }

    // ---- the bag and the list

    protected override bool Has(long uid) => SlotOf(uid) != null;

    string SlotOf(long uid)
    {
        for (int i = 0; i < table.Slots.Count; i++) if (ItemAt(table.Slots[i]) == uid) return table.Slots[i];
        return null;
    }

    /// <summary>In, or out again. Beside a film or a result nothing goes in.</summary>
    protected override void ItemTapped(Item item)
    {
        if (!table.CanChange || table.Asked()) return;
        if (SlotOf(item.Uid) is { } slot) TakeOut(slot); else PutIn(item);
    }

    /// <summary>How many pieces of a stack go in, asked over the bag.</summary>
    public bool AskCount(Item item, Action<int> done)
    {
        MostLabel = Word("s_common_max_size", MostLabel);
        AskNumber(new PhoneNumberAsk(PhoneMarkup.Text(Word("s_msg_item_break", "")), 1, item.Count, item.Count,
            Word("s_word_ok", T("$s_ms2godot_shop_take")), Word("s_word_cancel", ""), n => done((int)n)));
        return true;
    }

    // ---- layout

    protected override void BuildItem()
    {
        about.Clear();
        if (ShowsFilm) { NoList(item); return; }
        var room = Whole(item);
        if (table.Phase == BreakPhase.Result)
        {
            Rows(item, room, table.Result.Select(static r => (r.Binding, r.Text)).ToArray(), ResultSlots);
            return;
        }
        var listed = table.Slots.Where(s => ItemAt(s) != 0).ToArray();
        if (listed.Length == 0)
        {
            shownItems = 0;
            // a donation says what to do beside its button
            if (table.Kind == BreakKind.Dismantle) about.Lines.AddRange(PhoneMarkup.Plain(table.Description, PhoneKit.White, PhoneLineKind.Main));
            about.Lines.AddRange(PhoneMarkup.Plain(table.Tip, PhoneKit.OnCell));
            item.List.Clear();
            SheetLines(item, about, room);
            return;
        }
        int g = M.Gap, columns = Math.Max(1, (room.W + g) / (Math.Max(M.S(156), M.Tap) + g)), cell = (room.W + g) / columns - g;
        Grid(item, room, cell, listed, uid => { if (table.CanChange && !table.Asked() && SlotOf(uid) is { } slot) TakeOut(slot); }, static _ => false);
        if (listed.Length > shownItems) item.List.Show(item.List.Parts[^1]);
        shownItems = listed.Length;
    }

    protected override void BuildMaterials()
    {
        materials.Parts.Add(Kit.Button("submit", FootOf(materials), T(table.ButtonLabel), table.Press, PhoneLook.Yellow, table.ButtonOn ? null : "", M.Big));
        var room = ContentOf(materials);
        int g = M.Gap;
        if (table.Kind == BreakKind.Donation)
        {
            about.Clear();
            about.Lines.AddRange(PhoneMarkup.Plain(table.Description, PhoneKit.White, PhoneLineKind.Main));
            materials.List.Clear();
            SheetLines(materials, about, room);
            return;
        }
        string why = table.CanChange ? null : "";
        PhoneKit.Cell Choice(string name, IReadOnlyList<BreakChoice> of, int chosen, Action<int> pick) =>
            new(name, chosen < of.Count ? PhoneMarkup.Text(of[chosen].Label) : "", () => ShowChoices(name, of, chosen, pick), why, "down");
        Kit.ButtonRow(materials.Parts, "choices", new PhoneRect(room.X, room.Y, room.W, M.Button),
            [Choice("type", table.Types, table.Type, table.PickType), Choice("rank", table.Ranks, table.Rank, table.PickRank)], M.S(42), M.S(28));
        int y = room.Y + M.Button + g;
        materials.Parts.Add(Kit.Button("many", new PhoneRect(room.X, y, room.W, M.Button), T("$s_itembreak_bundle_register"), table.PressMany, PhoneLook.Grey, why, M.Big));
        y += M.Button + g;
        int head = M.Text(64);
        materials.Parts.Add(Kit.Text("expected", PhoneMarkup.Text(T("$s_itembreak_preview")), M.Text(40), PhoneKit.Gold, room.X + room.W / 2, y + head / 2, PhoneAlign.Middle, room.W - 2 * g));
        y += head;
        materials.Parts.Add(Kit.Divider(room.X, y, room.W));
        y += g;
        Rows(materials, new PhoneRect(room.X, y, room.W, room.Bottom - y), table.Preview.Select(static r => (r.Binding, r.Text)).ToArray(), PreviewSlots);
    }

    void ShowChoices(string name, IReadOnlyList<BreakChoice> of, int chosen, Action<int> pick) =>
        ShowMenu(name, materials, of.Select((c, i) => new PhoneKit.Cell(name + " " + i, PhoneMarkup.Text(c.Label), () => { if (table.CanChange) pick(i); },
            Look: i == chosen ? PhoneLook.Yellow : PhoneLook.Grey)).ToArray(), materials.Box.W - 2 * M.Gap);
}
