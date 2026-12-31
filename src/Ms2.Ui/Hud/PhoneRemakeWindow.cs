using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The Change Attributes window laid out for fingers: the item with its bonus attributes, each with its lock; the bag's items, and in
/// their place the two sets to choose from once the server has rolled; and what the change takes with the button under it. What it shows
/// and what its buttons do are the desktop window's (<see cref="RemakeWindowState"/>).
/// </summary>
public sealed class PhoneRemakeWindow : PhoneUpgradeWindow
{
    const int MaterialPlaces = 3;

    /// <summary>The rules of the window, whose changes mark the areas that show them.</summary>
    sealed class Table(PhoneRemakeWindow w) : RemakeWindowState, IRemakeWindow
    {
        public bool Going => Runs;
        public override bool CoversStage => true;
        public void Go(double dt) => Step(dt);
        public override void Wake() => w.Wake();
        protected override void Mark(RemakeDirty what) => w.Take(what);
        protected override void SlotFilled(string binding) => w.Filled(binding);
        public bool StepBack() => w.TakeBack();
    }
    readonly Table table;
    public RemakeWindowState State => table;
    internal IRemakeWindow Seam => table;

    RemakeDirty film;
    bool keptShown;

    public PhoneRemakeWindow(PhoneKit kit) : base(kit) => table = new Table(this);

    public void Start()
    {
        SetTitle(T("$s_inventory_item_remakeoption"), null);
        MarkAll();
    }

    // ---- changes

    public override bool ShowsFilm => table.Phase is RemakePhase.Film or RemakePhase.Choice or RemakePhase.Applied;

    /// <summary>What the film has to draw anew since this was last asked.</summary>
    public RemakeDirty TakeFilm()
    {
        var f = film;
        film = RemakeDirty.None;
        return f;
    }

    void Take(RemakeDirty what)
    {
        if (ShowsFilm) film |= what & (RemakeDirty.Motion | RemakeDirty.Info);
        // the kept attributes come when the item has reached its last place
        bool kept = table.Phase == RemakePhase.Applied && table.Frame >= RemakeWindowState.KeepRest;
        if (kept != keptShown) { keptShown = kept; Mark(item); }
        if ((what & (RemakeDirty.Info | RemakeDirty.Values | RemakeDirty.Locks)) != 0) Mark(item);
        if ((what & (RemakeDirty.Info | RemakeDirty.Items | RemakeDirty.Boxes)) != 0) Mark(items);
        if ((what & (RemakeDirty.Info | RemakeDirty.Values | RemakeDirty.Button)) != 0) Mark(materials);
        Wake();
    }

    void Filled(string binding)
    {
        Fill(binding);
        if (ShowsFilm && binding == table.Outcome?.Binding) film |= RemakeDirty.Info;
        Wake();
    }

    public override bool Dirty => base.Dirty || film != RemakeDirty.None;
    public override bool Counting => base.Counting || table.Going;
    public override void Advance(double dt)
    {
        base.Advance(dt);
        table.Go(dt);
    }

    // ---- layout

    protected override void BuildItem()
    {
        values.Clear();
        if (ShowsFilm)
        {
            NoList(item);
            if (keptShown && table.Kept is { } kept) BuildKept(kept.Text);
            return;
        }
        if (table.Phase == RemakePhase.Empty || table.Shown is not { } s)
        {
            (values.Nothing, values.Empty) = (true, T("$s_itemremake_item_select"));
            BuildSheet(item, values);
            return;
        }
        values.Under = PhoneMarkup.Text(s.Count ?? "");
        var room = Head(s.ItemName, s.EnchantItem);
        var lines = PhoneMarkup.Plain(s.Option ?? "", PhoneKit.White, PhoneLineKind.Main);
        var sale = PhoneMarkup.Plain(s.SaleDesc ?? "", PhoneKit.Gold, PhoneLineKind.Small);
        if (!table.HasLocks)
        {
            values.Lines.AddRange(lines);
            values.Lines.AddRange(sale);
            SheetLines(item, values, room);
            return;
        }
        LockRows(room, lines, Math.Max(0, lines.Count - (int)s.OptionCount), sale, n => table.Locked == n, table.ToggleLock);
    }

    /// <summary>The attributes the item has now, on the film's lower part.</summary>
    void BuildKept(string html)
    {
        int g = M.Gap;
        var (box, _, top, scale) = FilmPlace;
        int y = (int)Math.Round(top + scale * (RemakeWindow.KeptY - RemakeWindow.PanelY - 20));
        var room = new PhoneRect(box.X + g, y, box.W - 2 * g, box.Bottom - g - y);
        var p = new PhonePart { Name = "kept", Kind = PhoneKind.Slot, Look = PhoneLook.Card, Box = room };
        var (lines, size) = Largest(html, room.W - 4 * g, room.H - 2 * g);
        Lines(p, lines, size, room.X + 2 * g, room.Y + (room.H - lines.Count * PhoneKit.LinePitch(size)) / 2);
        item.Parts.Add(p);
    }

    protected override void BuildItems()
    {
        if (table.Phase != RemakePhase.Choice || table.Outcome is not { } o)
        {
            Bag(table.Items, uid => table.ChooseItem(uid), uid => table.Marked == uid);
            return;
        }
        SetCards(o.Before, o.After, table.Selected, table.Select);
    }

    protected override void BuildMaterials()
    {
        NoList(materials);
        materials.Parts.Add(Kit.Button("change", FootOf(materials), T(table.ButtonKey), () => table.Press(), PhoneLook.Yellow, table.ButtonOn ? null : "", M.Big));
        if (table.Phase == RemakePhase.Choice)
        {
            // what the button does now costs nothing: in the place of the price stands what is to be done
            choice.Clear();
            choice.Lines.AddRange(PhoneMarkup.Plain(T("$s_itemremake_desc_top_select"), PhoneKit.White, PhoneLineKind.Main));
            choice.Lines.AddRange(PhoneMarkup.Plain(T("$s_itemremake_desc_bottom_warning"), PhoneKit.White, PhoneLineKind.Small));
            SheetLines(materials, choice, ContentOf(materials));
            return;
        }
        if (table.Phase != RemakePhase.Chosen || table.Shown is not { } s) return;
        var put = new List<(string, int, EnchantSlotLine)>();
        for (int i = 0; i < Math.Min(s.Ingredients?.Count ?? 0, MaterialPlaces); i++) put.Add(("material " + i, i, s.Ingredients[i]));
        MaterialRow(MaterialPlaces, put);
        Fee(s.Fee, MaterialPlaces);
    }
    readonly PhoneSheet choice = new();
}
