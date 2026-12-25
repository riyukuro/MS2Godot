using Ms2.Ui.Items;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The limit break and the transfer window laid out for fingers: the item and what comes of it with its values, the bag's items, and what
/// the work takes with the button under it. What it shows and what its button does are the desktop window's
/// (<see cref="BoardWindowState"/>); the result's film stands over the item's half.
/// </summary>
public sealed class PhoneBoardWindow : PhoneUpgradeWindow
{
    /// <summary>The slots of the item's half: the item, then what it becomes or what comes out.</summary>
    public const int ChosenSlot = 0, ResultSlot = 1;

    /// <summary>The rules of the window, whose changes mark the areas that show them.</summary>
    sealed class Table(PhoneBoardWindow w, BoardKind kind) : BoardWindowState(kind), IBoardWindow
    {
        public bool Going => Runs;
        public bool CoversStage => true;
        public void Go(double dt) => Step(dt);
        protected override void Mark(BoardDirty what) => w.Take(what);
        public override void Wake() => w.Wake();
        protected override void SlotFilled(string binding) => w.Filled(binding);
        public bool StepBack() => w.TakeBack();
    }
    readonly Table table;
    public BoardWindowState State => table;

    readonly string title;
    readonly PhoneSheet about = new();
    BoardDirty film;

    public PhoneBoardWindow(PhoneKit kit, BoardKind kind) : base(kit)
    {
        table = new Table(this, kind);
        title = kind == BoardKind.LimitBreak ? "$s_inventory_unlimited_enchant" : "$s_ms2godot_enchant_transfer";
    }

    public void Begin()
    {
        SetTitle(T(title), null);
        MarkAll();
    }

    // ---- changes

    public override bool ShowsFilm => table.Phase == BoardPhase.Done;
    protected override (double Width, double Height) FilmSize => (BoardWindow.PanelWidth, BoardWindow.PanelHeight);

    /// <summary>What the film has to draw anew since this was last asked.</summary>
    public BoardDirty TakeFilm()
    {
        var f = film;
        film = BoardDirty.None;
        return f;
    }

    void Take(BoardDirty what)
    {
        const BoardDirty Values = BoardDirty.Info | BoardDirty.Values;
        if (ShowsFilm) film |= what & (BoardDirty.Motion | Values);
        if ((what & Values) != 0) Mark(item);
        if ((what & (BoardDirty.Info | BoardDirty.Items)) != 0) Mark(items);
        if ((what & (Values | BoardDirty.Button)) != 0) Mark(materials);
        Wake();
    }

    void Filled(string binding)
    {
        Fill(binding);
        if (ShowsFilm) film |= BoardDirty.Values;
        Wake();
    }

    public override bool Dirty => base.Dirty || film != BoardDirty.None;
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
            return;
        }
        if (table.Phase == BoardPhase.Empty || table.Shown is not { } s)
        {
            NoList(item);
            about.Clear();
            if (table.Kind == BoardKind.LimitBreak) about.Lines.AddRange(PhoneMarkup.Plain(T("$s_unlimited_enchant_dialog_desc"), PhoneKit.White, PhoneLineKind.Main));
            else
            {
                about.Lines.AddRange(PhoneMarkup.Plain(T("$s_item_enchant_transform_msg"), PhoneKit.White, PhoneLineKind.Main));
                about.Lines.AddRange(PhoneMarkup.Plain(T("$s_item_enchant_transform_selected"), PhoneKit.Gold, PhoneLineKind.Main));
            }
            SheetLines(item, about, Whole(item));
            return;
        }
        var room = Head(s.Name, s.Binding);
        if (table.Kind == BoardKind.LimitBreak) room = Becomes(room, 0, s.ResultName, s.ResultBinding);
        else for (int i = 0; i < Math.Min(s.Lines.Count, BoardWindow.MostOutputs); i++) room = Becomes(room, i, s.Lines[i].Text, s.Lines[i].Binding);
        // the values it will have, or those it has as long as it is not taken apart
        about.Clear();
        if (Tip(table.Kind == BoardKind.LimitBreak ? s.ResultBinding : s.Binding) is { } tip) ItemSheet.Fill(about, tip, "", "");
        SheetLines(item, about, room);
    }

    /// <summary>A row for what comes of the item: its slot and its name under a line; the room below.</summary>
    PhoneRect Becomes(PhoneRect room, int index, string name, string binding)
    {
        int g = M.Gap, size = M.Button;
        item.Parts.Add(Kit.Divider(room.X, room.Y, room.W));
        var box = new PhoneRect(room.X, room.Y + g, size, size);
        var slot = Kit.SlotAt("result " + index, ResultSlot + index, box, null);
        Holds(slot, binding, tapped: true);
        item.Parts.Add(slot);
        var line = PhoneMarkup.Plain(name ?? "", PhoneKit.White);
        uint color = line.Count > 0 && line[0].Runs.Count > 0 ? line[0].Runs[0].Color : PhoneKit.White;
        int x = box.Right + g, wide = room.Right - g - x;
        var (names, letters) = Kit.Fit(PhoneMarkup.Text(name ?? ""), M.Text(44), wide, size, 2);
        for (int i = 0; i < names.Length; i++)
            item.Parts.Add(Kit.Text($"result {index} name {i}", names[i], letters, color, x, box.Y + (int)Math.Round((i + .5) * size / names.Length), width: wide));
        int used = size + 2 * g;
        return new PhoneRect(room.X, room.Y + used, room.W, room.H - used);
    }

    protected override void BuildItems() => Bag(table.Items, uid => table.ChooseItem(uid), uid => table.Marked == uid);

    const int MaterialsInRow = 3;

    protected override void BuildMaterials()
    {
        NoList(materials);
        materials.Parts.Add(Kit.Button("submit", FootOf(materials), T(table.ButtonLabel), () => table.Press(), PhoneLook.Yellow, table.ButtonOn ? null : "", M.Big));
        if (table.Phase != BoardPhase.Chosen || table.Shown is not { } s) return;
        if (table.Kind == BoardKind.LimitBreak)
        {
            var put = new List<(string, int, EnchantSlotLine)>();
            for (int i = 0; i < Math.Min(s.Lines.Count, BoardWindow.MostMaterials); i++)
                put.Add(("material " + i, i, new EnchantSlotLine(s.Lines[i].Binding, s.Lines[i].Text)));
            // more than three would leave their counts too small to read in one row
            MaterialRow(MaterialsInRow, put);
            Fee(s.Fee, MaterialsInRow, Math.Max(1, (put.Count + MaterialsInRow - 1) / MaterialsInRow));
            return;
        }
        // it takes the item and the price; what that means stands with it
        var room = ContentOf(materials);
        int high = M.Text(60);
        materials.Parts.Add(Kit.Text("fee", PhoneMarkup.Text(s.Fee ?? ""), M.Text(38), PhoneKit.White, room.X + room.W / 2, room.Y + high / 2, PhoneAlign.Middle, room.W - 2 * M.Gap));
        about.Clear();
        about.Lines.AddRange(PhoneMarkup.Plain(T("$s_item_enchant_transform_desc"), PhoneKit.White, PhoneLineKind.Main));
        SheetLines(materials, about, new PhoneRect(room.X, room.Y + high + M.Gap, room.W, room.H - high - M.Gap));
    }
}
