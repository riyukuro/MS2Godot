using Ms2.Ui.Items;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The gems and sockets window laid out for fingers: its pages as tabs in the title bar, the item with its sockets or what becomes of it,
/// one of the page's two lists at a time, and what the work takes with the button under it. What it shows and what its buttons do are the
/// desktop window's (<see cref="SocketWindowState"/>); the result's film stands over the item's half.
/// </summary>
public sealed class PhoneSocketWindow : PhoneUpgradeWindow
{
    const int HoleSlot = 2;

    /// <summary>The rules of the window, whose changes mark the areas that show them.</summary>
    sealed class Table(PhoneSocketWindow w, ISocketController owner) : SocketWindowState(owner)
    {
        public bool Going => Runs;
        public override bool CoversStage => true;
        public void Go(double dt) => Step(dt);
        protected override void Mark(SocketDirty what) => w.Take(what);
        public override void Wake() => w.Wake();
        protected override void SlotFilled(string binding) => w.Filled(binding);
        protected override void ListsRead(bool page) => w.TurnList(page);
        public override bool StepBack() => w.TakeBack();
    }
    readonly Table table;
    public SocketWindowState State => table;

    readonly PhoneSheet about = new(), notes = new();
    SocketDirty film;

    public PhoneSocketWindow(PhoneKit kit, ISocketController owner) : base(kit)
    {
        table = new Table(this, owner);
        OwnEdges = new PhoneRect(items.Box.X, CloseEdges.Y, CloseEdges.X - M.Gap - items.Box.X, CloseEdges.H);
    }

    public void Begin()
    {
        SetTitle(T("$s_itemsocketsystem_title"), null);
        MarkAll();
    }

    // ---- changes

    public override bool ShowsFilm => table.IsResult;
    /// <summary>The page's half beside its lists.</summary>
    protected override (double Width, double Height) FilmSize => (SocketWindow.ListX - SocketWindow.PageX, SocketWindow.ButtonY - SocketWindow.PageY - 7);

    /// <summary>What the film has to draw anew since this was last asked.</summary>
    public SocketDirty TakeFilm()
    {
        var f = film;
        film = SocketDirty.None;
        return f;
    }

    void Take(SocketDirty what)
    {
        if (ShowsFilm) film |= what & (SocketDirty.Motion | SocketDirty.Info);
        if ((what & SocketDirty.Info) != 0) Mark(item);
        if ((what & (SocketDirty.Info | SocketDirty.Lists)) != 0) Mark(items);
        // the pieces put in are counted there
        if ((what & (SocketDirty.Info | SocketDirty.Lists | SocketDirty.Button)) != 0) Mark(materials);
        if ((what & SocketDirty.Tabs) != 0) Mark(Bar);
        Wake();
    }

    void Filled(string binding)
    {
        Fill(binding);
        if (ShowsFilm) film |= SocketDirty.Info;
        Wake();
    }

    public override bool Dirty => base.Dirty || film != SocketDirty.None;
    public override bool Counting => base.Counting || table.Going;
    public override void Advance(double dt)
    {
        base.Advance(dt);
        table.Go(dt);
    }

    // ---- the lists, of which one shows

    int list;
    long turnedFor;
    readonly double[] offsets = new double[SocketWindowState.MostLists];
    readonly List<string>[] names = { new(), new() };

    /// <summary>The list that shows.</summary>
    public int List => list;

    /// <summary>The second list comes up once for every item chosen for it, and leaves with it.</summary>
    void TurnList(bool page)
    {
        if (page)
        {
            turnedFor = 0;
            Array.Clear(offsets);
            items.List.Scroll.Jump(0);
            list = 0;
        }
        if (!table.ListShown(1))
        {
            turnedFor = 0;
            ShowList(0);
        }
        else if (table.Board.Uid != turnedFor && table.List(1).Count > 0)
        {
            turnedFor = table.Board.Uid;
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
    bool moved;

    IReadOnlyList<string> Names(int which)
    {
        var l = table.List(which);
        var into = names[which];
        if (into.Count > 0 && into[0] != SocketWindowState.BindingOf(l, 0)) into.Clear();
        if (into.Count > l.Count) into.RemoveRange(l.Count, into.Count - l.Count);
        for (int i = into.Count; i < l.Count; i++) into.Add(SocketWindowState.BindingOf(l, i));
        return into;
    }

    protected override void BuildItems()
    {
        var room = Whole(items);
        int g = M.Gap;
        if (table.ListShown(1))
        {
            Kit.TabRow(items.Parts, "lists", new PhoneRect(room.X, room.Y, room.W, M.Button), new PhoneKit.Cell[]
            {
                new("list 0", T(SocketWindowState.TitleKey(table.Tab, 0)), () => ShowList(0)),
                new("list 1", T(SocketWindowState.TitleKey(table.Tab, 1)), () => ShowList(1)),
            }, list, M.Big);
            room = new PhoneRect(room.X, room.Y + M.Button + g, room.W, room.H - M.Button - g);
        }
        int which = list;
        var bindings = Names(which);
        if (bindings.Count == 0)
        {
            NoList(items);
            if (which == 1 && (table.InfoKey(1) ?? SocketWindowState.HelpKey(table.Tab)) is { } key) Text(items, notes, room, key);
            return;
        }
        int rows = Math.Max(1, (int)Math.Floor((room.H + g) / (double)(M.S(188) + g) + 0.02)), cell = (room.H - (rows - 1) * g) / rows;
        Grid(items, room, cell, bindings, uid =>
        {
            // the item that is chosen already leads to the second list again
            if (which == 0 && uid == table.Board.Uid && table.ListShown(1)) ShowList(1);
            else table.ChooseItem(which, uid);
        }, static _ => false);
        for (int i = 0; i < items.List.Parts.Count; i++) items.List.Parts[i].Chosen = table.Marked(which, i);
        if (!moved) return;
        moved = false;
        items.List.Scroll.Jump((int)offsets[which]);
    }

    void Text(PhoneArea a, PhoneSheet sheet, PhoneRect room, string key)
    {
        sheet.Clear();
        Say(sheet, T(key), PhoneKit.White);
        SheetLines(a, sheet, room);
    }

    static void Say(PhoneSheet sheet, string text, uint color)
    {
        if (!string.IsNullOrEmpty(text)) sheet.Lines.AddRange(PhoneMarkup.Plain(text, color, PhoneLineKind.Main));
    }

    // ---- layout

    protected override void BuildOwn(PhoneRect box)
    {
        if (table.Tabs is not { Count: > 0 } tabs) return;
        var cells = new PhoneKit.Cell[tabs.Count];
        int active = -1;
        for (int i = 0; i < cells.Length; i++)
        {
            int tab = tabs[i];
            if (tab == table.Tab) active = i;
            cells[i] = new PhoneKit.Cell("page " + tab, T("$s_itemsocketsystem_tab_" + SocketWindowState.PageNames[tab]), () => table.ChooseTab(tab));
        }
        Kit.TabRow(Bar.Parts, "title bar", box, cells, active, M.Big);
    }

    protected override void BuildItem()
    {
        values.Clear();
        NoList(item);
        if (ShowsFilm) return;
        about.Clear();
        var b = table.Board;
        int tab = table.Tab;
        if (b.Moment == SocketMoment.Start)
        {
            Say(about, T(SocketWindowState.StartKey(tab)), PhoneKit.Gold);
            if (SocketWindowState.HelpKey(tab) is { } help) Say(about, T(help), PhoneKit.White);
            SheetLines(item, about, Whole(item));
            return;
        }
        var side = tab == SocketWindowState.Swap ? b.Source : null;
        var room = Head(side?.Name ?? b.Name, side?.Binding ?? b.Binding);
        switch (tab)
        {
            case SocketWindowState.Upgrade:
                if (b.Notice.Length > 0) Say(about, T(b.Notice), PhoneKit.Gold);
                else room = Becomes(room, 0, b.OtherName, b.OtherBinding);
                if (Tip(b.Notice.Length > 0 ? b.Binding : b.OtherBinding) is { } next) ItemSheet.Fill(about, next, "", "");
                break;
            case SocketWindowState.Equip:
                room = Sockets(room);
                if (b.Hint.Length > 0) Say(about, T(b.Hint), PhoneKit.Quiet);
                break;
            case SocketWindowState.Unlock:
                foreach (var hole in b.Holes) Say(about, hole.Text, PhoneKit.White);
                if (b.Notice.Length > 0) Say(about, T(b.Notice), PhoneKit.Gold);
                else if (table.HelpNow is { } none) Say(about, T(none), PhoneKit.White);
                break;
            case SocketWindowState.Transfer:
                room = Becomes(room, 0, table.Asks ? T(table.AskKey) : b.OtherName, b.OtherBinding);
                if (Tip(table.Asks ? b.Binding : b.OtherBinding) is { } takes) ItemSheet.Fill(about, takes, "", "");
                break;
            case SocketWindowState.Swap:
                room = Gems(room, 0);
                room = Becomes(room, 0, b.Dest?.Name ?? T(SocketWindowState.StartKey(tab)), b.Dest?.Binding);
                if (b.Dest != null) room = Gems(room, SocketWindowState.MostHoles);
                break;
        }
        SheetLines(item, about, room);
    }

    /// <summary>A row for every socket of the equipment: its slot, what is in it, and the button that takes it out.</summary>
    PhoneRect Sockets(PhoneRect room)
    {
        int g = M.Gap, size = M.Button, y = room.Y;
        for (int i = 0; i < table.HoleSlots && table.HoleAt(i) is { } hole; i++, y += size + g)
        {
            int n = i;
            bool filled = table.HasGem(hole);
            var box = new PhoneRect(room.X, y, size, size);
            var slot = SlotRow("socket " + i, HoleSlot + i, box, hole.Locked ? null : hole.Binding, SocketWindowState.TextOf(hole, T), room.Right - (filled ? size + g : g));
            if (hole.Locked) slot.Icons.Add(new PhoneIcon("lock", box.Less(size / 4), PhoneKit.Quiet));
            if (filled)
                item.Parts.Add(Kit.Button("take out " + i, new PhoneRect(room.Right - size, y, size, size), "", () => table.TakeOut(n), icon: "close",
                    why: table.CanChoose ? null : "", iconHeight: size / 3));
        }
        return new PhoneRect(room.X, y, room.W, room.Bottom - y);
    }

    /// <summary>The gemstones of one side of a swap, in a row.</summary>
    PhoneRect Gems(PhoneRect room, int first)
    {
        int g = M.Gap, size = M.Button, used = size + g;
        for (int i = 0; i < SocketWindowState.MostHoles && table.HoleAt(first + i) is { } hole; i++)
        {
            var box = new PhoneRect(room.X + i * (size + g), room.Y, size, size);
            var slot = Kit.SlotAt("gem " + (first + i), HoleSlot + first + i, box, null);
            if (hole.Locked) slot.Icons.Add(new PhoneIcon("lock", box.Less(size / 4), PhoneKit.Quiet));
            else Holds(slot, hole.Binding, tapped: true);
            item.Parts.Add(slot);
        }
        return new PhoneRect(room.X, room.Y + used, room.W, room.H - used);
    }

    const int MaterialsInRow = 3;

    protected override void BuildMaterials()
    {
        NoList(materials);
        notes.Clear();
        bool button = table.ButtonShown;
        if (button)
            materials.Parts.Add(Kit.Button("submit", FootOf(materials), T(table.ButtonLabel), table.Press, PhoneLook.Yellow, table.ButtonOn ? null : "", M.Big));
        var b = table.Board;
        if (b.Moment != SocketMoment.Chosen) return;
        var room = button ? ContentOf(materials) : Whole(materials);
        // the item's own values where nothing is taken for the work
        if (table.Tab is SocketWindowState.Equip or SocketWindowState.Swap)
        {
            if (Tip(b.Source?.Binding ?? b.Binding) is { } tip) ItemSheet.Fill(notes, tip, "", "");
            SheetLines(materials, notes, room);
            return;
        }
        var put = new List<EnchantSlotLine>();
        if (table.EquipShown) put.Add(new EnchantSlotLine(b.EquipBinding ?? "", b.EquipCount));
        for (int i = 0; i < table.Lines; i++) put.Add(new EnchantSlotLine(b.Lines[i].Binding ?? "", b.Lines[i].Text));
        if (put.Count > 0)
        {
            var row = new List<(string, int, EnchantSlotLine)>();
            // one stands in the middle, two at the sides of it
            for (int i = 0; i < put.Count; i++) row.Add(("material " + i, put.Count switch { 1 => 1, 2 => 2 * i, _ => i }, put[i]));
            MaterialRow(MaterialsInRow, row);
            int below = Fee(b.Fee, MaterialsInRow, (put.Count + MaterialsInRow - 1) / MaterialsInRow) + M.Gap;
            room = new PhoneRect(room.X, below, room.W, room.Bottom - below);
        }
        if (table.Tab == SocketWindowState.Unlock && table.Asks) Say(notes, T(table.AskKey), PhoneKit.Gold);
        else Say(notes, b.Chance, PhoneKit.Gold);
        Say(notes, b.Sale, PhoneKit.White);
        if (b.Notice.Length == 0)
        {
            if (table.WarningKey is { } warning) Say(notes, T(warning), PhoneKit.White);
            if (table.InfoKey(1) is { } info) Say(notes, T(info), PhoneKit.White);
        }
        SheetLines(materials, notes, room);
    }
}
