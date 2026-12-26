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

    public override bool ShowsFilm => false;

    void Take(ScrollDirty what)
    {
        if (title != table.Board.Title) SetTitle(PhoneMarkup.Text(T(title = table.Board.Title)), null);
        if ((what & (ScrollDirty.Page | ScrollDirty.Texts | ScrollDirty.Slots)) != 0) { Mark(item); Mark(materials); }
        if ((what & ScrollDirty.Button) != 0) Mark(materials);
        if ((what & ScrollDirty.Choices) != 0) Mark(items);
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
    string SaidIn(string field) => Board.TextOf(field) is { Length: > 0 } text ? T(text) : null;

    void Tell(PhoneSheet sheet, string text, PhoneLineKind kind = PhoneLineKind.Main, uint color = PhoneKit.White)
    {
        if (text != null) sheet.Lines.AddRange(PhoneMarkup.Plain(text, color, kind));
    }

    protected override void BuildItem()
    {
        values.Clear();
        if (Board.Item == 0)
        {
            item.List.Clear();
            Tell(values, SaidIn(plan.EmptyField));
            SheetLines(item, values, Whole(item));
            return;
        }
        var room = Head(Board.ItemName, Board.Slots[0].Binding);
        foreach (string field in plan.ItemFields) Tell(values, SaidIn(field));
        bool first = true;
        foreach (var change in Board.Changes)
        {
            values.Lines.Add(new PhoneLine(PhoneLineKind.Main, PhoneMarkup.Text(change.Name), PhoneKit.White, PhoneMarkup.Text(change.Before) + " > " + PhoneMarkup.Text(change.After), Gain) { Parted = first });
            first = false;
        }
        // what comes of the item stands under it
        for (int i = 1; i < Board.Slots.Count; i++) if (ItemAt(Board.Slots[i].Binding) != 0 || Board.Slots[i].Name.Length > 0) room = Becomes(room, i - 1, Board.Slots[i].Name, Board.Slots[i].Binding);
        SheetLines(item, values, room);
    }

    protected override void BuildItems() => Bag(Board.Choices, table.Pick, uid => Board.Item == uid);

    protected override void BuildMaterials()
    {
        materials.Parts.Add(Kit.Button("use", FootOf(materials), T(Board.Label), table.Press, PhoneLook.Yellow, table.ButtonOn ? null : "", M.Big));
        told.Clear();
        materials.List.Clear();
        foreach (string field in plan.TaskFields) Tell(told, SaidIn(field), color: plan.Warnings.Contains(field) ? PhoneKit.Bad : PhoneKit.White);
        var room = ContentOf(materials);
        if (Board.Fee != null)
        {
            int high = M.Text(56);
            materials.Parts.Add(Price(Board.Fee, room.X + room.W / 2, room.Bottom - high / 2, room.W - 2 * M.Gap));
            room = room with { H = room.H - high - M.Gap };
        }
        SheetLines(materials, told, room);
    }
}
