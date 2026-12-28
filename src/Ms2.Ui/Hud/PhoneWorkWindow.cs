using Ms2.Net.Packets;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using Ms2.Ui.Shop;

namespace Ms2.Ui.Hud;

/// <summary>
/// A window for fingers that works on items of the bag: what it works on and what comes of it left, the bag in the middle with its
/// categories beside it, and what the work takes with the large button at the right thumb. A tap on an item of the bag chooses it, holding it
/// shows it.
/// </summary>
public abstract class PhoneWorkWindow : PhoneUpgradeWindow, IPhoneBagPage
{
    /// <summary>The width it needs at the reference height between the safe edges.</summary>
    public new const int LayoutWidth = PhoneUpgradeWindow.LayoutWidth + KindsWidth + 16;
    const int KindsWidth = 248;
    /// <summary>All pictures of the client the window shows, to be made before it opens.</summary>
    public static new readonly string[] Pictures = Enumerable.Range(0, ItemBook.Tabs).Select(PhoneBagWindow.CategoryPicture).Where(static p => p != null).Distinct().ToArray();
    /// <summary>The slot of a bag's item in its details: this and the slot's number.</summary>
    const string BagSlot = "bag ";
    /// <summary>A second tap on the same item this soon belongs to the first.</summary>
    const double DoubleTap = 0.4;

    readonly PhoneArea kinds;
    public PhoneArea Kinds => kinds;
    long tapped;
    double tapLeft;

    /// <summary>Opens the bag inside the window (<see cref="ShowBag"/>), and closes it.</summary>
    public Action OpenBag, ShutBag;
    public PhoneShopBag Bag { get; private set; }
    /// <summary>A text of the client's general table, null for none.</summary>
    public Func<string, string> Common = static _ => null;
    protected string Word(string key, string own) => Common(key) is { Length: > 0 } s ? s : own;

    protected PhoneWorkWindow(PhoneKit kit) : base(kit)
    {
        int wide = Math.Max(M.S(KindsWidth), M.Button);
        kinds = AddArea("categories", items.Box.Right - wide, wide, true);
        items.Box = items.Box with { W = items.Box.W - wide - M.Gap };
    }

    public override void Closed()
    {
        base.Closed();
        ClosePopup();
        ShutBag?.Invoke();
        Bag = null;
    }

    // ---- the bag

    /// <summary>A tap on an item of the bag.</summary>
    protected abstract void ItemTapped(Item item);
    /// <summary>The item is in the window.</summary>
    protected abstract bool Has(long uid);

    public void ShowBag(PhoneShopBag bag)
    {
        Bag = bag;
        bag.Changed = () => { if (Bag == bag) { Mark(kinds); Mark(items); } };
        bag.Turned = () => { if (Bag == bag) items.List.Scroll.Jump(0); };
        bag.SlotChanged = i => { if (Bag == bag) MarkSlot(items, i); };
        Mark(kinds);
        Mark(items);
    }

    /// <summary>The bag was closed by something else: a button brings it back.</summary>
    public void BagGone(PhoneShopBag bag)
    {
        if (Bag != bag) return;
        Bag = null;
        Mark(kinds);
        Mark(items);
    }

    protected override void Build(PhoneArea a)
    {
        if (a != kinds) { base.Build(a); return; }
        kinds.List.Clear();
        Bag?.BuildKinds(Kit, kinds, T, n => { if (Bag != null && n != Bag.Tab) Bag.Pick(n); });
    }

    protected override void BuildItems()
    {
        var room = Whole(items);
        if (Bag == null)
        {
            NoList(items);
            int wide = Math.Min(M.S(500), room.W);
            items.Parts.Add(Kit.Button("open bag", new PhoneRect(room.X + (room.W - wide) / 2, room.Y + (room.H - M.Button) / 2, wide, M.Button), T("$s_ms2godot_trade_open_bag"), () => OpenBag?.Invoke(), PhoneLook.Yellow, size: M.Big));
            return;
        }
        var list = items.List;
        int g = M.Gap, least = Math.Max(M.S(168), M.Tap), columns = Math.Max(1, (room.W + g) / (least + g)), cell = (room.W + g) / columns - g;
        Kit.Slots(list, room with { X = room.X + (room.W - columns * (cell + g) + g) / 2, W = columns * (cell + g) - g }, columns, cell, Bag.Slots, static i => "slot " + i, TapSlot);
        for (int i = 0; i < list.Parts.Count; i++)
        {
            if ((Bag.Controller?.ShownUidAt(i) ?? 0) is not (not 0 and var uid)) continue;
            int n = i;
            list.Parts[i].Chosen = Has(uid);
            list.Parts[i].Hold = () => ShowDetails(BagSlot + n);
        }
        list.Bar = list.Content > list.View.H ? new PhoneRect(items.Box.Right - M.S(11), list.View.Y, M.S(6), list.View.H) : default;
    }

    void TapSlot(int slot)
    {
        if (Bag?.Controller is not { } bag || bag.ShownUidAt(slot) is not (not 0 and var uid) || bag.FindItem(uid) is not { } item) return;
        bool twice = tapped == uid && tapLeft > 0;
        (tapped, tapLeft) = (uid, DoubleTap);
        Wake();
        if (!twice) ItemTapped(item);
    }

    public override bool Counting => base.Counting || tapLeft > 0;
    public override void Advance(double dt)
    {
        base.Advance(dt);
        tapLeft = Math.Max(0, tapLeft - dt);
    }

    /// <summary>The number of the bag's slot a part shows, -1 for a slot of the window's own.</summary>
    int BagSlotOf(PhoneArea area, PhonePart part) =>
        area == items ? part.Slot : part.Binding is { } b && b.StartsWith(BagSlot, StringComparison.Ordinal) ? int.Parse(b.AsSpan(BagSlot.Length), System.Globalization.CultureInfo.InvariantCulture) : -1;

    /// <summary>The members of the bag's item a part shows; null when the part's slot is the window's own.</summary>
    public bool? BagMembers(PhoneArea area, PhonePart part, List<(string Name, object Value)> members) =>
        BagSlotOf(area, part) is >= 0 and var slot ? Bag?.Controller?.BuildSlotMembers(slot, area == items, members) == true : null;

    /// <summary>The members of the window's own slots by their names, for a window whose picture is nothing but its parts.</summary>
    public Func<string, List<(string Name, object Value)>, bool> SlotMembers = static (_, _) => false;
    /// <summary>The members of the item a part shows; false for an empty slot.</summary>
    public bool Members(PhoneArea area, PhonePart part, List<(string Name, object Value)> members) =>
        BagMembers(area, part, members) ?? part.Binding != null && SlotMembers(part.Binding, members);

    /// <summary>What the bag says about the item in one of its slots, null for a slot of the window's own.</summary>
    protected override IReadOnlyDictionary<string, object> TipOf(string binding)
    {
        if (!binding.StartsWith(BagSlot, StringComparison.Ordinal)) return base.TipOf(binding);
        int slot = int.Parse(binding.AsSpan(BagSlot.Length), System.Globalization.CultureInfo.InvariantCulture);
        return PhoneShopBag.Alone(Bag?.Controller?.GetSlotTooltip(InventoryController.SlotName(slot)) as IReadOnlyDictionary<string, object>);
    }

    // ---- rows of items

    /// <summary>Slots under each other with their texts, as a list.</summary>
    protected void Rows(PhoneArea a, PhoneRect room, IReadOnlyList<(string Binding, string Text)> rows, int firstSlot)
    {
        var list = a.List;
        list.Clear();
        int g = M.Gap, cell = Math.Max(Math.Max(M.S(124), M.Tap), M.Text(96)), pitch = cell + g, whole = Math.Max(1, (room.H + g) / pitch);
        list.View = room with { H = Math.Min(room.H, whole * pitch - g) };
        list.Row = pitch;
        for (int i = 0; i < rows.Count; i++)
        {
            var slot = Kit.SlotAt("row " + i, firstSlot + i, new PhoneRect(0, i * pitch, cell, cell), null);
            Holds(slot, rows[i].Binding, tapped: true);
            list.Parts.Add(slot);
            var line = PhoneMarkup.Plain(rows[i].Text ?? "", PhoneKit.White);
            uint color = line.Count > 0 && line[0].Runs.Count > 0 ? line[0].Runs[0].Color : PhoneKit.White;
            int x = cell + g, wide = room.W - x - g;
            var (names, letters) = Kit.Fit(PhoneMarkup.Text(rows[i].Text ?? ""), M.Text(40), wide, cell, 2);
            int step = PhoneKit.LinePitch(letters);
            for (int n = 0; n < names.Length; n++)
                list.Parts.Add(Kit.Text($"row {i} name {n}", names[n], letters, color, x, i * pitch + cell / 2 + (int)Math.Round((n - (names.Length - 1) / 2.0) * step), width: wide));
        }
        list.Content = Math.Max(0, rows.Count * pitch - g);
        list.Sized();
        list.Bar = list.Content > list.View.H ? new PhoneRect(a.Box.Right - M.S(11), list.View.Y, M.S(6), list.View.H) : default;
    }
}
