using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The bag: a first tab with gear, things to use and stacks, a second with more gear than it shows, the others empty.</summary>
public sealed class BagBehaviour : BehaviourWindow
{
    const int Shown = BagWindow.Columns * BagWindow.ShownRows;
    readonly HashSet<int> first = new();
    List<EquipItem> mixed, gear;
    Func<int, int> slots;
    ItemBook book;
    InventoryView view;

    InventoryController Bag => Field<InventoryController>("inventory");
    public override MovieDialog Dialog => Field<MovieDialog>("inventoryMovie");
    public override IEnumerable<object> Askers => new object[] { Bag, view };
    public override ICollection<string> Done => new[] { "ItemDragStarted", "ItemDragEnded", "SetCursor", "RequestMove" };
    public override ICollection<string> Ignored => new[] { "Diag", "Unloaded", "ReleaseAtlases" };

    public override async Task Prepare()
    {
        for (int i = 0; i < 1200 && Field<UiModel>("hudModel")?.ItemSlotSources == null; i++) await Driver.Frames(1);
        await Driver.Seconds(2);
        var model = Field<UiModel>("hudModel");
        var known = model.Tables.Items.Ids().Select(model.Tables.Items.Get).Where(d => d != null).ToList();
        static bool Gear(ItemData d) => d.IsEquip && !d.HasSkinType && !d.IsCashItem && !d.PCBang && !d.Vip && !d.Wedding;
        mixed = new List<EquipItem>();
        void Add(Func<ItemData, bool> kind, int amount = 1, int rarity = 1, Action<EquipItem> change = null)
        {
            if (known.FirstOrDefault(d => kind(d) && !first.Contains(d.Id)) is not { } d) return;
            first.Add(d.Id);
            var e = new EquipItem { Id = d.Id, Uid = 1001 + mixed.Count, InventorySlot = (short)mixed.Count, Amount = amount, Rarity = rarity };
            change?.Invoke(e);
            mixed.Add(e);
        }
        for (int g = 1; g <= 6; g++) Add(Gear, 1, g);
        Add(Gear, 1, 3, e => e.LockState = 1);
        Add(Gear, 1, 4, e => e.Enchant.Level = 15);
        Add(d => d.IsPetItem, 1, 3);
        Add(d => d.IsGemstone, 1, 4);
        Add(d => d.IsLapenshard, 1, 3);
        Add(d => d.IsConsumable && d.IsStackable && d.SkillId == 0, 7);
        Add(d => d.IsStackable && d.SkillId == 0, 9999, 2);
        Add(d => d.SkillId != 0 && d.IsStackable && !d.IsLapenshard, 50);
        gear = known.Where(d => Gear(d) && !first.Contains(d.Id)).Where((_, i) => i % 37 == 0).Take(60)
            .Select((d, i) => new EquipItem { Id = d.Id, Uid = 2001 + i, InventorySlot = (short)i, Amount = 1, Rarity = 1 + i % 6 }).ToList();
        slots = Ms2Godot.Net.BagSlotTable.Load(Field<UiAssets>("assets").Packs);
        // the worker's preparation starts with the first finished field load; without a field it is started here
        if (Field<Task>("bagArtStarted") == null) Call("PrepareBagArt");
        for (int i = 0; i < 1200 && Field<Task>("bagArtStarted") is { IsCompleted: false }; i++) await Driver.Frames(1);
    }

    public override void Fresh()
    {
        book = new ItemBook { TabOf = id => first.Contains(id) ? 0 : 1, BaseSlots = slots };
        book.Apply(new ItemMessage.LoadTab(0, mixed.Select(Copy).ToList()));
        book.Apply(new ItemMessage.ExpandCount(1, 24));
        book.Apply(new ItemMessage.LoadTab(1, gear.Select(Copy).ToList()));
        view = new InventoryView(book);
        Set("offlineBook", book);
        Set("offlineInventory", view);
    }

    static EquipItem Copy(EquipItem e)
    {
        var c = new EquipItem { Id = e.Id, Uid = e.Uid, InventorySlot = e.InventorySlot, Amount = e.Amount, Rarity = e.Rarity, LockState = e.LockState };
        c.Enchant.Level = e.Enchant.Level;
        return c;
    }

    public override void Open()
    {
        Call("OpenInventory");
        view.RequestMove = (uid, to) => _ = Move(uid, to);
    }

    // the server's answer to a move, a tenth of a second later: what lay there takes the item's old slot
    async Task Move(long uid, short to)
    {
        var (book, view) = (this.book, this.view);
        await Driver.Frames(6);
        if (book.Get(uid) is not { } item || item.InventorySlot == to) return;
        long other = view.ItemAt(view.Tab, to)?.Uid ?? 0;
        book.Apply(new ItemMessage.Move(other, item.InventorySlot, uid, to));
    }

    static readonly string[] Buttons = { "m_itemEnchant", "m_itemRemakeOption", "m_itemSocketAndGem", "m_itemMerge", "m_itemBreak", "m_itemLock",
        "m_openBank", "m_itemEnchantTransform", "m_slotExpand", "m_range", "m_itemOption", "m_unlimitedEnchant" };

    // A button's place in the form that is open: which ones a client shows, and where, differs. One that is not shown: a place
    // under the last row.
    Vector2 Button(int i)
    {
        if (Bag.Native is BagWindow w)
            return w.Buttons.First(b => b.Name == Buttons[i]) is { Hidden: false } b && w.ButtonPlace(b) is var (x, y) ? At(x, y) : At(400, 822);
        return Dialog?.Host.Child(Buttons[i]) is Ms2.Avm2.Flash.AsDisplayObject { visible: true } o ? At(o.x, o.y) : At(400, 822);
    }

    public override void CloseAtOnce() { if (Dialog != null) Bag.CloseAtOnce(); }

    public override Rect2 Area => new(0, 0, (float)BagWindow.Width, (float)BagWindow.Height);

    static Rect2 Box(double x, double y, double w, double h) => new((float)x, (float)y, (float)w, (float)h);

    public override IEnumerable<WindowPart> Parts
    {
        get
        {
            yield return new("close", -1, Box(BagWindow.CloseX, BagWindow.CloseY, BagWindow.CloseWidth, BagWindow.CloseHeight));
            yield return new("title", -1, Box(0, 0, BagWindow.BarWidth, BagWindow.BarHeight + 8), Runs: true);  // a light runs along it, and a little below
            yield return new("search", -1, Box(BagWindow.SearchX, BagWindow.SearchY, BagWindow.SearchWidth, BagWindow.SearchHeight), Lit: true);   // its text cursor blinks
            for (int i = 0; i < 15; i++) yield return new("tab", i, Box(BagWindow.TabX, BagWindow.TabY + i * BagWindow.TabStep, BagWindow.TabWidth, BagWindow.TabStep));
            for (int i = 0; i < Shown; i++)
                yield return new("slot", i, Box(BagWindow.SlotX + i % BagWindow.Columns * BagWindow.SlotStep, BagWindow.SlotY + i / BagWindow.Columns * BagWindow.SlotStep, BagWindow.SlotStep, BagWindow.SlotStep));
            yield return new("scroll bar", -1, Box(BagWindow.ScrollX, BagWindow.ScrollY, BagWindow.ScrollWidth, BagWindow.ScrollHeight));
            yield return new("count", -1, Box(BagWindow.CountX, BagWindow.CountY, BagWindow.CountWidth, BagWindow.CountHeight));
            for (int i = 0; i < Buttons.Length; i++)
                if (Button(i) is { Y: < 822 } b) yield return new("button", i, Box(b.X - 9, b.Y - 5, 186, BagWindow.ButtonStep));
        }
    }

    static Vector2 At(double x, double y) => new((float)x, (float)y);

    public override Vector2 Place(string kind, int i) => kind switch
    {
        "tab" => At(BagWindow.TabX + 40, BagWindow.TabY + i * BagWindow.TabStep + 14),
        "slot" => At(BagWindow.SlotX + i % 6 * BagWindow.SlotStep + 30, BagWindow.SlotY + i / 6 * BagWindow.SlotStep + 30),
        "button" => Button(i) + At(80, 14),
        "close" => At(BagWindow.CloseX + 8, BagWindow.CloseY + 8),
        "up arrow" => At(BagWindow.ScrollX + 12, BagWindow.ScrollY + 12),
        "down arrow" => At(BagWindow.ScrollX + 12, BagWindow.ScrollY + BagWindow.ScrollHeight - 12),
        "track" => At(BagWindow.ScrollX + 12, BagWindow.ScrollY + BagWindow.ScrollHeight - 60),
        "scroll bar" => At(BagWindow.ScrollX + 12, BagWindow.ScrollY + BagWindow.ScrollHeight / 2),
        "thumb" => At(BagWindow.ScrollX + 12, BagWindow.ScrollY + 60),          // where it is while the first row is shown
        "search" => At(BagWindow.SearchX + 60, BagWindow.SearchY + 14),
        "go" => At(BagWindow.GoX + 12, BagWindow.GoY + 12),
        "found" => At(BagWindow.SearchX + 60, BagWindow.CandidateY + i * BagWindow.CandidateHeight + 13),
        "title" => At(250, 20),
        "count" => At(BagWindow.CountX + 40, BagWindow.CountY + 12),
        _ => throw new ArgumentException("no part " + kind),
    };

    public override IEnumerable<(string, string)> State()
    {
        yield return ("tab", view.Tab.ToString());
    }

    public override void Server(string what)
    {
        switch (what)
        {
            case "takes slot 0": book.Apply(new ItemMessage.Remove(1001)); break;
            case "new item": ((IInventoryBinding)Bag).setNew(2, true); break;
            default: base.Server(what); break;
        }
    }

    public override string[] Script => new[]
    {
        "over slot 0; over slot 1; over slot 40; over tab 3; over tab 0; over close; over count; over search; over go; out",
        "over button 0; over button 1; over button 2; over button 3; over button 4; over button 5; over button 6; over button 8; over button 9; over button 10; out",
        "click tab 1; wheel slot 9 1; wheel slot 9 3; wheel slot 9 -2; wheel slot 9 9; click tab 0; click tab 1; out; reopen",
        "click tab 1; click down arrow; click down arrow; click up arrow; click track; out; pull thumb by 0,120; pull thumb by 0,-300; wheel tab 3 1; wheel title 1; wheel button 0 1; wheel scroll bar 1",
        "click slot 0; double slot 0; right slot 1; shift-click slot 2; double slot 11; right slot 11; right slot 13; right slot 40; click slot 40",
        "drag slot 0 -> slot 38; drag slot 1 -> slot 2; drag slot 3 -> slot 3; drag slot 4 -> tab 1; drag slot 5 -> title; drag slot 6 -> outside; drag slot 40 -> slot 1; drag slot 12 -> outside",
        "press slot 0; over slot 1; release; press tab 2; over tab 3; release; press tab 2; over tab 3; over tab 2; release; press button 0; out; release; press close; out; release",
        "click search; type a; over found 1; wheel found 1 2; wheel found 1 -1; click found 0; out",
        "click search; type a; key Down; key Down; key Up; key Enter; out",
        "click search; type ring; key Backspace; click title; click search; key Escape; key Escape",
        "click search; type a; click go; click tab 1; click search; click slot 3; out",
        "click button 0; click button 1; click button 2; click button 3; click button 4; click button 5; click button 6; click button 7; click button 8; click button 9; click button 10; click button 11",
        "pull title by 60,40; pull title by -900,0; pull title by 0,900; click tab 1; right title; reopen",
        "server new item; click tab 2; click tab 0; server takes slot 0; over slot 1; server takes slot 0; click close; reopen; key Escape",
    };

    public override string Wander(Random r)
    {
        string slot = "slot " + r.Next(Shown), full = "slot " + r.Next(14), tab = "tab " + r.Next(8), button = "button " + r.Next(12);
        return r.Next(26) switch
        {
            0 or 1 or 2 => "click " + (r.Next(3) == 0 ? tab : "tab 1"),
            3 or 4 => $"wheel {slot} {r.Next(1, 5) * (r.Next(3) == 0 ? -1 : 1)}",
            5 => "over " + slot,
            6 => "over " + Pick(r, tab, button, "close", "search", "count"),
            7 => "click " + full,
            8 => "double " + full,
            9 => "right " + full,
            10 => "shift-click " + full,
            11 or 12 => $"drag {full} -> {slot}",
            13 => $"drag {full} -> {Pick(r, "outside", "title", tab, button)}",
            14 => "click " + Pick(r, "down arrow", "up arrow", "track"),
            15 => $"pull thumb by 0,{r.Next(-200, 300)}",
            16 => "click " + button,
            17 => "click search",
            18 => "type " + Pick(r, "a", "e", "ring", "x"),
            19 => "key " + Pick(r, "Down", "Up", "Enter", "Backspace"),
            20 => Pick(r, "over", "click") + " found " + r.Next(5),
            21 => $"wheel found 1 {Pick(r, "1", "2", "-1")}",
            22 => "press " + Pick(r, full, tab, button),
            23 => "release",
            24 => Pick(r, "out", "click title", "right " + tab),
            _ => Pick(r, "reopen", "server new item"),
        };
    }
}
