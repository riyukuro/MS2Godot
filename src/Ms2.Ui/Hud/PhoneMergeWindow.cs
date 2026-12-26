using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The item merge window laid out for fingers: the item with the values that can come of it, the items that can be merged, and the crystals
/// with what the merge takes and its button under them. The film and its result stand over the item's half; of two values to choose from
/// each is a card in the place of the items. What it shows and what its button does are the desktop window's (<see cref="MergeWindowState"/>).
/// </summary>
public sealed class PhoneMergeWindow : PhoneUpgradeWindow
{
    /// <summary>The rules of the window, whose changes mark the areas that show them.</summary>
    sealed class Table(PhoneMergeWindow w) : MergeWindowState, IMergeWindow
    {
        public bool Going => Runs;
        public bool CoversStage => true;
        public override (double Width, double Height) Size => (StoreWindowHost.StageWidth, StoreWindowHost.StageHeight);
        public void Go(double dt) => Step(dt);
        protected override void Mark(MergeDirty what) => w.Take(what);
        public override void Wake() => w.Wake();
        public bool StepBack() => w.TakeBack();
    }
    readonly Table table;
    public MergeWindowState State => table;

    /// <summary>The slot of the picked item, whose name its owner knows.</summary>
    public string PickedSlot;

    MergeDirty film;
    bool filmShown, valueShown;
    readonly PhoneSheet choice = new();

    public PhoneMergeWindow(PhoneKit kit) : base(kit) => table = new Table(this);

    public void Begin()
    {
        SetTitle(T(MergeWindowState.TitleText), null);
        MarkAll();
    }

    // ---- changes

    public override bool ShowsFilm => table.Phase != MergePhase.Lists;
    protected override (double Width, double Height) FilmSize => (MergeWindow.Scene.Width, MergeWindow.Scene.Height);
    protected override bool CutsFilm => true;

    /// <summary>What the film has to draw anew since this was last asked.</summary>
    public MergeDirty TakeFilm()
    {
        var f = film;
        film = MergeDirty.None;
        return f;
    }

    void Take(MergeDirty what)
    {
        film |= what & (MergeDirty.Motion | MergeDirty.Moulds | MergeDirty.Outcome);
        if (filmShown != ShowsFilm)
        {
            filmShown = ShowsFilm;
            Mark(item);
        }
        // the new value comes when the item has grown out of its mould
        if (valueShown != ShowsValue) { valueShown = ShowsValue; Mark(item); }
        if (!filmShown && (what & (MergeDirty.Moulds | MergeDirty.Preview)) != 0) Mark(item);
        if ((what & (MergeDirty.Items | MergeDirty.Outcome)) != 0) Mark(items);
        if ((what & (MergeDirty.Crystals | MergeDirty.Moulds | MergeDirty.Button)) != 0) Mark(materials);
        Wake();
    }

    // the film rests while it is not shown: what it missed is drawn when it comes
    public override bool Dirty => base.Dirty || ShowsFilm && film != MergeDirty.None;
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
            if (ShowsValue) BuildMade();
            return;
        }
        var board = table.Board;
        if (board.Item == 0)
        {
            item.List.Clear();
            values.Lines.AddRange(PhoneMarkup.Plain(T(MergeWindowState.ItemsTip), PhoneKit.White, PhoneLineKind.Main));
            SheetLines(item, values, Whole(item));
            return;
        }
        var room = Head(board.ItemName, PickedSlot);
        if (board.Priced)
        {
            values.Lines.AddRange(PhoneMarkup.Plain(board.Title, PhoneKit.White, PhoneLineKind.Head));
            values.Lines.AddRange(PhoneMarkup.Plain(board.Options, PhoneKit.White, PhoneLineKind.Main));
        }
        else values.Lines.AddRange(PhoneMarkup.Plain(T(MergeWindowState.CrystalsTip), PhoneKit.White, PhoneLineKind.Main));
        SheetLines(item, values, room);
    }

    bool ShowsValue => table.Phase == MergePhase.Outcome && !table.Outcome.Choice && table.Grown;

    /// <summary>The item's new values, on the film under its name.</summary>
    void BuildMade()
    {
        int g = M.Gap;
        var (box, _, top, scale) = FilmPlace;
        int y = (int)Math.Round(top + scale * (MergeWindow.ResultY - MergeWindow.Scene.Y)), size = M.Text(44), pitch = PhoneKit.LinePitch(size);
        var lines = new List<PhoneRun[]>();
        foreach (var made in table.Outcome.Lines)
            foreach (var line in PhoneMarkup.Plain(made, PhoneKit.Gold, PhoneLineKind.Main)) lines.AddRange(Kit.Wrap(line.Runs, size, box.W - 4 * g));
        if (lines.Count == 0) return;
        var p = new PhonePart { Name = "made", Kind = PhoneKind.Slot, Look = PhoneLook.Card, Box = new PhoneRect(box.X + g, y, box.W - 2 * g, Math.Min(box.Bottom - g - y, lines.Count * pitch + 2 * g)) };
        Write(p, lines, size);
        item.Parts.Add(p);
    }

    /// <summary>Lines of text in the middle of a card's height.</summary>
    void Write(PhonePart card, List<PhoneRun[]> lines, int size)
    {
        int pitch = PhoneKit.LinePitch(size), y = card.Box.Y + (card.Box.H - lines.Count * pitch) / 2;
        foreach (var runs in lines) { card.Texts.AddRange(Kit.Line(card.Name, runs, size, card.Box.X + 2 * M.Gap, y, pitch).Texts); y += pitch; }
    }

    /// <summary>What a list is for, over it; the room below.</summary>
    PhoneRect Heading(PhoneArea a, string key, PhoneRect room)
    {
        int high = M.Text(64), under = high + M.Gap;
        a.Parts.Add(Kit.Text(a.Name + " heading", PhoneMarkup.Text(T(key)), M.Text(40), PhoneKit.Gold, room.X + room.W / 2, room.Y + high / 2, PhoneAlign.Middle, room.W - 2 * M.Gap));
        return new PhoneRect(room.X, room.Y + under, room.W, room.H - under);
    }

    protected override void BuildItems()
    {
        if (table.Phase == MergePhase.Outcome && table.Outcome.Choice)
        {
            BuildValues();
            return;
        }
        Bag(Heading(items, MergeWindowState.ItemsText, Whole(items)), table.Board.Items, uid => table.ItemPicked?.Invoke(uid), uid => !ShowsFilm && table.Board.Item == uid);
    }

    /// <summary>The old value and the new one, the lists' place being free until one of them is kept.</summary>
    void BuildValues()
    {
        NoList(items);
        int g = M.Gap;
        var room = Whole(items);
        int high = (room.H - g) / 2;
        for (int i = 0; i < 2; i++)
        {
            bool newer = i == 1, on = table.KeepNew == newer;
            var box = new PhoneRect(room.X, newer ? room.Bottom - high : room.Y, room.W, high);
            var p = new PhonePart
            {
                Name = "value " + i, Kind = PhoneKind.Slot, Look = on ? PhoneLook.CardOn : PhoneLook.Card, Box = box, Row = "values", Chosen = on,
                Tap = () => table.PickValue(newer), Why = table.CanDecide ? null : "",
            };
            var text = PhoneMarkup.Plain(newer ? table.Outcome.New : table.Outcome.Old, PhoneKit.White, PhoneLineKind.Main);
            var lines = new List<PhoneRun[]>();
            int size = M.Text(44);
            for (; ; size -= 2)
            {
                lines.Clear();
                foreach (var line in text) lines.AddRange(Kit.Wrap(line.Runs, size, box.W - 4 * g));
                if (lines.Count * PhoneKit.LinePitch(size) <= box.H - 2 * g || size <= M.S(30)) break;
            }
            Write(p, lines, size);
            items.Parts.Add(p);
        }
    }

    protected override void BuildMaterials()
    {
        var board = table.Board;
        string label = ShowsFilm && table.Phase == MergePhase.Outcome ? table.ButtonLabel : MergeWindowState.MergeText;
        materials.Parts.Add(Kit.Button("merge", FootOf(materials), T(label), table.Press, PhoneLook.Yellow, table.ButtonOn ? null : "", M.Big));
        if (ShowsFilm)
        {
            NoList(materials);
            if (table.Phase != MergePhase.Outcome || !table.Outcome.Choice) return;
            // what the button does now costs nothing: in the place of the price stands what is to be done
            choice.Clear();
            choice.Lines.AddRange(PhoneMarkup.Plain(T(MergeWindowState.ChooseText), PhoneKit.White, PhoneLineKind.Main));
            choice.Lines.AddRange(PhoneMarkup.Plain(T(MergeWindowState.UnchosenText), PhoneKit.White, PhoneLineKind.Small));
            SheetLines(materials, choice, ContentOf(materials));
            return;
        }
        int g = M.Gap, cost = CostHeight(MergeWindowState.MostNeeds);
        var room = Heading(materials, MergeWindowState.CrystalsText, ContentOf(materials));
        room = room with { H = room.H - cost - g };
        if (board.Crystals.Count == 0) NoList(materials);
        else
        {
            int least = Math.Max(M.S(156), M.Tap), rows = Math.Max(1, (room.H + g) / (least + g)), columns = Math.Max(1, (room.W + g) / (least + g));
            int cell = Math.Min((room.H - (rows - 1) * g) / rows, (room.W - (columns - 1) * g) / columns);
            Grid(materials, room with { H = rows * (cell + g) - g }, cell, board.Crystals, uid => table.CrystalPicked?.Invoke(uid), uid => board.Crystal == uid);
        }
        if (!board.Priced) return;
        int down = ContentHeight - cost;
        var needs = new List<(string, int, EnchantSlotLine)>();
        for (int i = 0; i < Math.Min(board.Needs.Count, MergeWindowState.MostNeeds); i++) needs.Add(("need " + i, i, new EnchantSlotLine(board.Needs[i].Binding, board.Needs[i].Count)));
        MaterialRow(MergeWindowState.MostNeeds, needs, down);
        Fee(board.Price, MergeWindowState.MostNeeds, down: down);
    }
}
