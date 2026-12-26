using Ms2.Ui.Items;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The lapenshard window laid out for fingers. To equip: the six slots left, the bag in the middle, and what is picked with its buttons
/// right; a lapenshard of the bag lights the slots of its colour, and a tap on one puts it there. To fuse: the lapenshard with what it
/// becomes, one of the two lists at a time, and what the fusion takes. What it shows and what its buttons do are the desktop window's
/// (<see cref="LapenshardWindowState"/>); the result's film stands over the left half.
/// </summary>
public sealed class PhoneLapenshardWindow : PhoneUpgradeWindow
{
    const int WornSlot = 2, MaterialsInRow = 3;
    /// <summary>The colours of the slots, by their kind.</summary>
    static uint ColorOf(int kind) => kind switch { 1 => 0xD9534A, 2 => 0x4A86D9, _ => 0x5DB24A };

    /// <summary>The rules of the window, whose changes mark the areas that show them.</summary>
    sealed class Table(PhoneLapenshardWindow w, ILapenshardController owner) : LapenshardWindowState(owner)
    {
        public bool Going => Runs;
        public int Worn(int index) => Owner.WornItemId(index + 1);
        public int ItemOf(string binding) => binding == null ? 0 : Owner.ItemAt(binding)?.ItemId ?? 0;
        public override bool CoversStage => true;
        public override int LitKind => w.picked > 0 ? Owner.KindOf(w.picked) : 0;
        public void Go(double dt) => Step(dt);
        protected override void Mark(LapenDirty what) => w.Take(what);
        public override void Wake() => w.Wake();
        protected override void SlotFilled(string binding) => w.Filled(binding);
        protected override void ListsRead(bool page) => w.ReadLists(page);
        public override void Point(long uid) { w.picked = 0; w.Pick(uid); }
        public override bool StepBack() => w.TakeBack();
    }
    readonly Table table;
    public LapenshardWindowState State => table;

    readonly PhoneSheet about = new(), notes = new(), chosen = new();
    LapenDirty film;

    public PhoneLapenshardWindow(PhoneKit kit, ILapenshardController owner) : base(kit)
    {
        table = new Table(this, owner);
        OwnEdges = new PhoneRect(items.Box.X, CloseEdges.Y, CloseEdges.X - M.Gap - items.Box.X, CloseEdges.H);
    }

    public void Begin()
    {
        SetTitle(T(LapenshardWindowState.TitleKey), null);
        MarkAll();
    }

    // ---- changes

    public override bool ShowsFilm => table.Tab == LapenshardWindowState.Fusion && table.IsResult;
    /// <summary>The page's half beside its lists.</summary>
    protected override (double Width, double Height) FilmSize => (LapenshardFilmWidth, LapenshardFilmHeight);
    /// <summary>The part of the page the film is played in: the band behind the result, with the lights around it.</summary>
    public const double LapenshardFilmX = 28, LapenshardFilmY = 130, LapenshardFilmWidth = 585, LapenshardFilmHeight = 440;

    /// <summary>How large the letters of the result's name are in the film, before the player's text size, and how wide the name may be
    /// there; both in the film's own units.</summary>
    public (double Letters, double Room) FilmName => (M.Small / FilmPlace.Scale, LapenshardFilmWidth - 2 * M.Gap / FilmPlace.Scale);

    /// <summary>What the film has to draw anew since this was last asked.</summary>
    public LapenDirty TakeFilm()
    {
        var f = film;
        film = LapenDirty.None;
        return f;
    }

    void Take(LapenDirty what)
    {
        if (ShowsFilm) film |= what & (LapenDirty.Motion | LapenDirty.Info);
        if ((what & (LapenDirty.Info | LapenDirty.Worn)) != 0) Mark(item);
        if ((what & (LapenDirty.Info | LapenDirty.Lists | LapenDirty.Worn)) != 0) Mark(items);
        // the pieces put in are counted there, and the buttons of what is picked
        if ((what & (LapenDirty.Info | LapenDirty.Lists | LapenDirty.Button | LapenDirty.Worn)) != 0) Mark(materials);
        if ((what & LapenDirty.Tabs) != 0) Mark(Bar);
        Wake();
    }

    void Filled(string binding)
    {
        Fill(binding);
        if (ShowsFilm) film |= LapenDirty.Info;
        Wake();
    }

    public override bool Dirty => base.Dirty || film != LapenDirty.None;
    public override bool Counting => base.Counting || table.Going;
    public override void Advance(double dt)
    {
        base.Advance(dt);
        table.Go(dt);
    }

    // ---- what is picked on the equip page

    /// <summary>The lapenshard picked: one of the bag by its uid, a worn one by its slot below zero (-1 to -6), 0 for none.</summary>
    long picked;
    public long Picked => picked;

    void Pick(long what)
    {
        picked = what == picked ? 0 : what;
        Take(LapenDirty.Worn);
    }

    void TapSlot(int index)
    {
        if (picked > 0 && table.IsLit(index)) table.PutInto(picked, index);
        else if (table.IsWorn(index)) Pick(-index - 1);
    }

    readonly int[] wornIds = new int[LapenshardWindowState.WornSlots];
    /// <summary>What is picked in the bag has come into a slot since this was last asked.</summary>
    bool PutOnNow()
    {
        int id = picked > 0 ? table.ItemOf(PickedBinding()) : 0;
        bool now = false;
        for (int i = 0; i < wornIds.Length; i++)
        {
            int worn = table.Worn(i);
            now |= worn != wornIds[i] && worn != 0 && worn == id;
            wornIds[i] = worn;
        }
        return now;
    }

    string PickedBinding()
    {
        if (picked < 0) return LapenshardWindowState.WornBinding((int)-picked - 1);
        var bag = Names(0);
        for (int i = 0; i < bag.Count; i++) if (ItemAt(bag[i]) == picked) return bag[i];
        return null;
    }

    // ---- the lists, of which one shows

    int list;
    long turnedFor;
    bool moved;
    readonly double[] offsets = new double[LapenshardWindowState.MostLists];
    readonly List<string>[] names = { new(), new() };

    /// <summary>The list that shows.</summary>
    public int List => list;

    /// <summary>The second list comes up once for every lapenshard put in, and leaves with it. What was picked and is gone is picked no more.</summary>
    void ReadLists(bool page)
    {
        if (page)
        {
            (turnedFor, picked, list) = (0, 0, 0);
            Array.Clear(offsets);
            items.List.Scroll.Jump(0);
        }
        bool worn = PutOnNow();
        if (table.Tab != LapenshardWindowState.Fusion)
        {
            // one of a pile was put on: a tap on its slot now shows it, and does not put on the next
            if (worn) picked = 0;
            if (picked > 0 && PickedBinding() == null || picked < 0 && !table.IsWorn((int)-picked - 1)) picked = 0;
            return;
        }
        if (!table.ListShown(1))
        {
            turnedFor = 0;
            ShowList(0);
        }
        else if (table.Board.Key != turnedFor && table.List(1).Count > 0)
        {
            turnedFor = table.Board.Key;
            offsets[1] = 0;
            ShowList(1);
        }
    }

    void ShowList(int which)
    {
        if (which == list) return;
        offsets[list] = items.List.Scroll.Offset;
        list = which;
        moved = true;
        Mark(items);
        Wake();
    }

    IReadOnlyList<string> Names(int which)
    {
        var l = table.List(which);
        var into = names[which];
        if (into.Count > 0 && into[0] != LapenshardWindowState.BindingOf(l, 0)) into.Clear();
        if (into.Count > l.Count) into.RemoveRange(l.Count, into.Count - l.Count);
        for (int i = into.Count; i < l.Count; i++) into.Add(LapenshardWindowState.BindingOf(l, i));
        return into;
    }

    protected override void BuildItems()
    {
        var room = Whole(items);
        int g = M.Gap;
        bool fusion = table.Tab == LapenshardWindowState.Fusion;
        if (fusion && table.ListShown(1))
        {
            Kit.TabRow(items.Parts, "lists", new PhoneRect(room.X, room.Y, room.W, M.Button), new PhoneKit.Cell[]
            {
                new("list 0", T(LapenshardWindowState.TitleKey), () => ShowList(0)),
                new("list 1", T(LapenshardWindowState.GivenTitle), () => ShowList(1)),
            }, list, M.Big);
            room = new PhoneRect(room.X, room.Y + M.Button + g, room.W, room.H - M.Button - g);
        }
        int which = list;
        var bindings = Names(which);
        if (bindings.Count == 0) { NoList(items); return; }
        int rows = Math.Max(1, (int)Math.Floor((room.H + g) / (double)(M.S(188) + g) + 0.02)), cell = (room.H - (rows - 1) * g) / rows;
        Grid(items, room, cell, bindings, key =>
        {
            if (!fusion) Pick(key);
            // the lapenshard that is put in already leads to the second list again
            else if (which == 0 && key == table.Board.Key && table.ListShown(1)) ShowList(1);
            else table.ChooseItem(which, key);
        }, key => !fusion && key == picked);
        if (fusion) for (int i = 0; i < items.List.Parts.Count; i++) items.List.Parts[i].Chosen = table.Marked(which, i);
        if (!moved) return;
        moved = false;
        items.List.Scroll.Jump((int)offsets[which]);
    }

    static void Say(PhoneSheet sheet, string text, uint color)
    {
        if (!string.IsNullOrEmpty(text)) sheet.Lines.AddRange(PhoneMarkup.Plain(text, color, PhoneLineKind.Main));
    }

    // ---- layout

    protected override void BuildOwn(PhoneRect box)
    {
        var cells = new PhoneKit.Cell[LapenshardWindowState.Pages];
        for (int i = 0; i < cells.Length; i++)
        {
            int tab = i;
            cells[i] = new PhoneKit.Cell("page " + i, T(LapenshardWindowState.TabKeys[i]), () => table.ChooseTab(tab));
        }
        Kit.TabRow(Bar.Parts, "title bar", box, cells, table.Tab, M.Big);
    }

    protected override void BuildItem()
    {
        values.Clear();
        NoList(item);
        about.Clear();
        if (table.Tab == LapenshardWindowState.Equip) { BuildWorn(); return; }
        if (ShowsFilm) return;
        var b = table.Board;
        if (b.Moment == LapenMoment.Start)
        {
            Say(about, T(LapenshardWindowState.StartHelp), PhoneKit.Gold);
            SheetLines(item, about, Whole(item));
            return;
        }
        var room = Head(b.Name, b.Binding);
        if (b.NextBinding.Length > 0) room = Becomes(room, 0, b.NextName, b.NextBinding);
        if (Tip(b.NextBinding.Length > 0 ? b.NextBinding : b.Binding) is { } next) ItemSheet.Fill(about, next, "", "");
        SheetLines(item, about, room);
    }

    /// <summary>The six slots, a column for each colour, over what the page is for.</summary>
    void BuildWorn()
    {
        var room = Whole(item);
        int g = M.Gap, bar = M.S(10), cell = Math.Min((room.W - 4 * g) / 3, (room.H * 2 / 3 - 2 * (bar + 2 * g)) / 2), first = (room.W / 3 - cell) / 2, step = (room.W - cell - 2 * first) / 2;
        int high = cell + bar + 2 * g, bottom = room.Y;
        for (int i = 0; i < LapenshardWindowState.WornSlots; i++)
        {
            int n = i, x = room.X + first + i / 2 * step, y = room.Y + i % 2 * high;
            string binding = LapenshardWindowState.WornBinding(i);
            var box = new PhoneRect(x, y, cell, cell);
            var p = Kit.SlotAt("worn " + i, WornSlot + i, box, () => TapSlot(n));
            if (table.IsWorn(i)) { p.Binding = binding; p.Hold = () => ShowDetails(binding); }
            (p.Chosen, p.Lit) = (picked == -i - 1, table.IsLit(i));
            item.Parts.Add(p);
            var mark = new PhonePart { Name = "color " + i, Kind = PhoneKind.Picture, Box = new PhoneRect(x, y + cell + g, cell, bar) };
            mark.Icons.Add(new PhoneIcon(PhoneIcon.Fill, mark.Box, ColorOf(LapenshardWindowState.KindOfSlot(i))));
            item.Parts.Add(mark);
            bottom = y + high;
        }
        // the rest of the original's text is about the mouse
        Say(about, T(LapenshardWindowState.EquipHelp).Split('\n')[0], PhoneKit.Gold);
        SheetLines(item, about, new PhoneRect(room.X, bottom, room.W, room.Bottom - bottom));
    }

    protected override void BuildMaterials()
    {
        NoList(materials);
        notes.Clear();
        if (table.Tab == LapenshardWindowState.Equip) { BuildPicked(); return; }
        if (table.ButtonShown)
            materials.Parts.Add(Kit.Button("submit", FootOf(materials), T(table.ButtonLabel), table.Press, PhoneLook.Yellow, table.ButtonOn ? null : "", M.Big));
        var b = table.Board;
        if (b.Moment != LapenMoment.Chosen) return;
        var room = ContentOf(materials);
        int put = table.Lines;
        if (put > 0)
        {
            var row = new List<(string, int, EnchantSlotLine)>();
            // the last tiers take crystals by the ten thousand: two in a row then, so that their counts can be read
            int places = put is 2 or 4 || put > 1 && !CountsFit(MaterialsInRow, b.Lines.Take(put).Select(static l => l.Text)) ? 2 : MaterialsInRow;
            for (int i = 0; i < put; i++) row.Add(("material " + i, put == 1 ? 1 : i, new EnchantSlotLine(b.Lines[i].Binding, b.Lines[i].Text)));
            MaterialRow(places, row);
            int below = Fee(b.Fee, places, (put + places - 1) / places) + M.Gap;
            room = new PhoneRect(room.X, below, room.W, room.Bottom - below);
        }
        Say(notes, b.Chance, PhoneKit.Gold);
        SheetLines(materials, notes, room);
    }

    /// <summary>What is picked, with what can be done with it.</summary>
    void BuildPicked()
    {
        chosen.Clear();
        string binding = picked != 0 ? PickedBinding() : null;
        if (binding == null || Tip(binding) is not { } tip) return;
        ItemSheet.Fill(chosen, tip, "", "");
        (chosen.Slot, chosen.Binding) = (ChosenSlot, binding);
        long what = picked;
        string why = table.LooksFree ? null : "", key = "of " + what + " " + ItemAt(binding);
        if (what > 0) chosen.Main = new PhoneKit.Cell("equip", Own("equip"), () => table.PutOn(what), why, Key: key);
        else
        {
            int index = (int)-what - 1;
            chosen.Main = new PhoneKit.Cell("take off", Own("take_off"), () => table.TakeOff(index), why, Key: key);
            if (LapenshardWindowState.KindOfSlot(index) == 1) chosen.Row.Add(new PhoneKit.Cell("quick slot", Own("quick_slot"), () => table.UseWorn(index), Key: key));
        }
        BuildSheet(materials, chosen);
    }

    string Own(string name) => T(InventoryController.OfferKey + name);
}
