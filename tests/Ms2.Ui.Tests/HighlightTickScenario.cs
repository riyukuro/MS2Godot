using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2.Ui.Tests;

/// <summary>A full bag and worn set for the highlight menu's tick: 150 old equip items and 20 rarity 3 items at their
/// scroll's grade in tab 0, an enchant scroll in tab 2, 40 items that are no gem and one usable gem last in tab 6, and ten
/// worn items with an empty open socket. Every check walks its whole list each tick and nothing changes between ticks.</summary>
sealed class HighlightTickScenario
{
    public ItemBook Book;
    public InventoryView View;
    public readonly List<EquipItem> Worn = new();
    public int Bag0, Tab6;
    readonly Dictionary<int, int> tabOf = new();
    readonly int[] next = new int[ItemBook.Tabs];
    long uid = 1000;

    void Put(int tab, ItemData d, long created, int rarity = 1, int enchant = 0)
    {
        var e = new EquipItem { Id = d.Id, Uid = ++uid, Rarity = rarity, Amount = 1, CreationTime = created, InventorySlot = (short)next[tab]++ };
        e.Enchant.Level = enchant;
        tabOf[d.Id] = tab;
        Book.Apply(new ItemMessage.Add(e));
    }

    /// <summary>The first uid of an item id in tab order (Unk_Inventory's first item of the id).</summary>
    public long FirstUid(int id)
    {
        for (int t = 0; t < ItemBook.Tabs; t++)
            for (int i = 0; i < View.Cells(t).Count; i++)
                if (View.ItemAt(t, i) is { } e && e.Id == id) return e.Uid;
        return 0;
    }

    public static HighlightTickScenario Build(GameTables tables, List<ItemData> all, long now)
    {
        var s = new HighlightTickScenario();
        s.Book = new ItemBook { TabOf = id => s.tabOf.TryGetValue(id, out var t) ? t : 7, BaseSlots = _ => 300 };
        s.View = new InventoryView(s.Book);
        long old = now - 100000;
        var scroll = HighlightGameMenuController.ScrollIds.Select(tables.Items.Get)
            .FirstOrDefault(x => x is { FunctionName: "EnchantScroll" } && tables.EnchantScrolls.Find(x.FunctionArgInt(0, 0)) != null);
        var gem = all.FirstOrDefault(x => x.IsGemstone && tables.GemstoneUpgrades.Find(x.Id) is { } r && (r.Mask & 7) != 0);
        if (scroll == null || gem == null) return null;
        var ench = tables.EnchantScrolls.Find(scroll.FunctionArgInt(0, 0));
        var used = new HashSet<int> { scroll.Id, gem.Id };
        var wornSlots = new HashSet<int>();
        foreach (var d in all)
        {
            if (s.Worn.Count >= 10) break;
            if (d is not { Type: 1, HasSkinType: false } || tables.ItemModels.Get(d.ItemPreset) is not { SlotTypes.Count: > 0, FirstSlotType: > 0 } m) continue;
            if (!wornSlots.Add(m.FirstSlotType) || !used.Add(d.Id)) continue;
            var socket = new ItemSocket { MaxSlot = 1 };
            socket.Gems.Add(new SocketGem());
            s.Worn.Add(new EquipItem { Id = d.Id, Uid = ++s.uid, Slot = (EquipSlot)m.FirstSlotType, Amount = 1, Rarity = 1, Socket = socket });
        }
        foreach (var d in all)
        {
            if (s.Bag0 >= 150) break;
            if (d.Type != 1 || !used.Add(d.Id)) continue;
            s.Put(0, d, old);
            s.Bag0++;
        }
        int targets = 0;
        foreach (var d in all)
        {
            if (targets >= 20) break;
            if (d.Type != 1 || (ushort)d.LevelLimit < 50 || !ench.Slots.Contains((uint)d.EquipSubtype) || !used.Add(d.Id)) continue;
            s.Put(0, d, old, 3, ench.Grade);
            s.Bag0++; targets++;
        }
        s.Put(2, scroll, old);
        foreach (var d in all)
        {
            if (s.Tab6 >= 40) break;
            if (d.IsGemstone || !used.Add(d.Id)) continue;
            s.Put(6, d, old);
            s.Tab6++;
        }
        s.Put(6, gem, old);
        s.Tab6++;
        return s;
    }
}
