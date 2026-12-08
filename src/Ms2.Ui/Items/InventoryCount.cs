using Ms2.Net.Packets;

namespace Ms2.Ui.Items;

/// <summary>
/// Unk_Inventory's counts for the mastery recipes: FUN_140a5f180 (@0x140a5f180) takes the item's own bag category
/// (CItemData::FUN_14053e530), counts the items of that id there (the rarity too when it is nonzero) and skips every item
/// the character may not use (PC::CanUseItem, :4683). The other bag halves are unreachable for an id: every item of an
/// id is in the one category its data gives.
/// </summary>
public static class InventoryCount
{
    /// <summary>FUN_140a5f180 for a bag of items: 0 for an unknown id; else each matching item the character can use adds
    /// its count. <paramref name="rarity"/> 0 counts every rarity. The item's data picks one bag (FUN_14053fd90 ->
    /// FUN_14053e530, the category by type), so every item of the id is in the bag scanned.</summary>
    public static int ById(IEnumerable<EquipItem> items, ItemDataTable table, int itemId, int rarity, long characterId, long now)
    {
        if (itemId == 0 || items == null) return 0;
        if (table?.Get(itemId) == null) return 0;
        int count = 0;
        foreach (var e in items)
        {
            if (e == null || e.Id != itemId) continue;
            if (rarity != 0 && e.Rarity != rarity) continue;
            if (!CanUse(e, table, characterId, now)) continue;
            count += Math.Max(e.Amount, 0);
        }
        return count;
    }

    /// <summary>
    /// Unk_Inventory::FUN_140a5e2e0 (@0x140a5e2e0, inventory.cpp:650): the first item of the id in its bag that the character can use
    /// (PC::CanUseItem, <see cref="CanUse"/>), in bag order; none for id 0, an id without data or no local player. The uid, 0 for none.
    /// STILL-OPEN: the category bound (FUN_14053fd90 outside 0..14 gives none) is not checked; a bag item of the id is in its one category.
    /// </summary>
    public static long FirstUidById(IEnumerable<EquipItem> items, ItemDataTable table, int itemId, long characterId, long now)
    {
        if (itemId == 0 || items == null || table?.Get(itemId) == null) return 0;
        foreach (var e in items)
            if (e != null && e.Id == itemId && CanUse(e, table, characterId, now)) return e.Uid;
        return 0;
    }

    /// <summary><see cref="ById(IEnumerable{EquipItem}, ItemDataTable, int, int, long, long)"/> over the live item book with its struct
    /// enumerator: 0 B per call (the IEnumerable overload boxes the book's enumerator, 40 B), for the per frame readers.</summary>
    public static int ById(ItemBook book, ItemDataTable table, int itemId, int rarity, long characterId, long now)
    {
        if (itemId == 0 || book == null) return 0;
        if (table?.Get(itemId) == null) return 0;
        int count = 0;
        foreach (var e in book.Values)
        {
            if (e == null || e.Id != itemId) continue;
            if (rarity != 0 && e.Rarity != rarity) continue;
            if (!CanUse(e, table, characterId, now)) continue;
            count += Math.Max(e.Amount, 0);
        }
        return count;
    }

    /// <summary><see cref="ByTag(IEnumerable{EquipItem}, ItemDataTable, int, int, long, long)"/> over the live item book with its struct
    /// enumerator: 0 B per call.</summary>
    public static int ByTag(ItemBook book, ItemDataTable table, int tag, int rarity, long characterId, long now)
    {
        if (tag == 0 || book == null || table == null) return 0;
        int count = 0;
        foreach (var e in book.Values)
        {
            if (e == null || table.Get(e.Id) is not { } data || ItemTags.ByName(data.StringTag) != tag) continue;
            if (!CanUse(e, table, characterId, now)) continue;
            if (rarity != 0 && e.Rarity != rarity) continue;
            count += Math.Max(e.Amount, 0);
        }
        return count;
    }

    /// <summary>Unk_Inventory::FUN_140a5e5c0 (@0x140a5e5c0, inventory.cpp:671, the interact object's and the reactor row's item find):
    /// the first item of the id and exactly the rarity in its bag that the character can use (PC::CanUseItem, <see cref="CanUse"/>),
    /// in bag order; null for id 0, an id without data or none. STILL-OPEN: the category bound (FUN_14053fd90 outside 0..14).</summary>
    public static EquipItem FirstByIdAndRarity(ItemBook book, ItemDataTable table, int itemId, int rarity, long characterId, long now)
    {
        if (itemId == 0 || book == null || table?.Get(itemId) == null) return null;
        foreach (var e in book.Values)
            if (e != null && e.Id == itemId && e.Rarity == rarity && CanUse(e, table, characterId, now)) return e;
        return null;
    }

    /// <summary>Unk_Inventory::GetItemCountByFilter (@0x140a5eda0, inventory.cpp:743): <see cref="ById"/> with the filter's third
    /// word: <paramref name="skipLocked"/> also skips a locked item (CItem::FUN_140528e20, <see cref="ItemTradeRules.IsLocked"/>:
    /// lock state 1, or 0 with the unlock time still ahead). The exchange scroll's key sets it (uiitemexchangescrolldialog.cpp:266).</summary>
    public static int ByFilter(IEnumerable<EquipItem> items, ItemDataTable table, int itemId, int rarity, bool skipLocked, long characterId, long now)
    {
        if (itemId == 0 || items == null) return 0;
        if (table?.Get(itemId) == null) return 0;
        int count = 0;
        foreach (var e in items)
        {
            if (e == null || e.Id != itemId) continue;
            if (rarity != 0 && e.Rarity != rarity) continue;
            if (skipLocked && (e.LockState == 1 || (e.LockState == 0 && now < e.UnlockTime))) continue;
            if (!CanUse(e, table, characterId, now)) continue;
            count += Math.Max(e.Amount, 0);
        }
        return count;
    }

    /// <summary>Unk_Inventory::FUN_140a5f7b0(tag, rarity) (@0x140a5f7b0, inventory.cpp:835, GetItemCountByTag): 0 for tag 0; else
    /// every bag item whose data has the string tag (CItem::HasStringTag, the data's stringTag through <see cref="ItemTags.ByName"/>)
    /// that the character can use (PC::CanUseItem, <see cref="CanUse"/>) and of the rarity when it is nonzero adds its count.</summary>
    public static int ByTag(IEnumerable<EquipItem> items, ItemDataTable table, int tag, int rarity, long characterId, long now)
    {
        if (tag == 0 || items == null || table == null) return 0;
        int count = 0;
        foreach (var e in items)
        {
            if (e == null || table.Get(e.Id) is not { } data || ItemTags.ByName(data.StringTag) != tag) continue;
            if (!CanUse(e, table, characterId, now)) continue;
            if (rarity != 0 && e.Rarity != rarity) continue;
            count += Math.Max(e.Amount, 0);
        }
        return count;
    }

    /// <summary>Unk_Inventory::FindItemByTag (@0x140a5e040, inventory.cpp:630): the bag items whose data has the string tag and
    /// that the character can use (PC::CanUseItem), sorted by FUN_140a5c650 (@0x140a5c650: an item with an expiry time
    /// (FUN_140525c60) before one without, then the earlier expiry, FUN_140528910), the first; null for tag 0 or none.</summary>
    public static EquipItem FirstByTag(IEnumerable<EquipItem> items, ItemDataTable table, int tag, long characterId, long now)
    {
        if (tag == 0 || items == null || table == null) return null;
        EquipItem best = null;
        foreach (var e in items)
        {
            if (e == null || table.Get(e.Id) is not { } data || ItemTags.ByName(data.StringTag) != tag) continue;
            if (!CanUse(e, table, characterId, now)) continue;
            if (best == null || ExpiresFirst(e, best)) best = e;
        }
        return best;
    }

    /// <summary>FUN_140a5c650's order: <paramref name="a"/> sorts before <paramref name="b"/>.</summary>
    static bool ExpiresFirst(EquipItem a, EquipItem b)
    {
        if (a.ExpiryTime <= 0) return false;
        if (b.ExpiryTime <= 0) return true;
        return a.ExpiryTime < b.ExpiryTime;
    }

    /// <summary>Unk_Inventory::FUN_140a5e2e0 as <see cref="FirstUidById"/>, the item itself.</summary>
    public static EquipItem FirstById(IEnumerable<EquipItem> items, ItemDataTable table, int itemId, long characterId, long now)
    {
        if (itemId == 0 || items == null || table?.Get(itemId) == null) return null;
        foreach (var e in items)
            if (e != null && e.Id == itemId && CanUse(e, table, characterId, now)) return e;
        return null;
    }

    /// <summary>CPetManager::FindItemById (@0x140c892c0, petmanager.cpp:688): the pet bag's first item of the id the character can use
    /// (CPetInventory::FindUsableItemById, :252), else the inventory's (<see cref="FirstById(IEnumerable{EquipItem}, ItemDataTable, int, long, long)"/>).</summary>
    public static EquipItem FirstByIdPetBagFirst(IEnumerable<EquipItem> petBag, IEnumerable<EquipItem> bag, ItemDataTable table, int itemId, long characterId, long now) =>
        FirstById(petBag, table, itemId, characterId, now) ?? FirstById(bag, table, itemId, characterId, now);

    /// <summary>CPetManager::CountItems(id, 0) (@0x140c89440, petmanager.cpp:704): the pet bag's count of the id the character can use
    /// (CPetInventory::GetItemCount, :396) plus the inventory's <see cref="ById(IEnumerable{EquipItem}, ItemDataTable, int, int, long, long)"/>.</summary>
    public static int ByIdWithPetBag(IEnumerable<EquipItem> petBag, IEnumerable<EquipItem> bag, ItemDataTable table, int itemId, long characterId, long now) =>
        ById(petBag, table, itemId, 0, characterId, now) + ById(bag, table, itemId, 0, characterId, now);

    // The same reads over the bag view the inventory window shows (Unk_Inventory's slots[category] in slot order; the tag reads
    // walk every category), with the view's server time and the local player's character id.

    /// <summary>The items of a category's cells in slot order (Unk_Inventory slots[category]).</summary>
    public static IEnumerable<EquipItem> Slots(InventoryView view, int category)
    {
        if (view == null) yield break;
        foreach (var c in view.Cells(category))
            if (!c.Empty && view.FindByUid(c.Uid) is { } e) yield return e;
    }

    /// <summary>Every bag item, category by category in slot order.</summary>
    public static IEnumerable<EquipItem> AllSlots(InventoryView view)
    {
        if (view == null) yield break;
        for (int t = 0; t < ItemBook.Tabs; t++)
            foreach (var e in Slots(view, t)) yield return e;
    }

    /// <summary><see cref="ById(IEnumerable{EquipItem}, ItemDataTable, int, int, long, long)"/> over a bag view's category of the id; 0 without one.</summary>
    public static int ById(InventoryView view, ItemDataTable table, int itemId, int rarity) =>
        view == null ? 0 : ById(Slots(view, view.TabOfItem(itemId)), table, itemId, rarity, view.CharacterId(), view.ServerTime());

    /// <summary><see cref="ByFilter(IEnumerable{EquipItem}, ItemDataTable, int, int, bool, long, long)"/> over a bag view.</summary>
    public static int ByFilter(InventoryView view, ItemDataTable table, int itemId, int rarity, bool skipLocked) =>
        view == null ? 0 : ByFilter(Slots(view, view.TabOfItem(itemId)), table, itemId, rarity, skipLocked, view.CharacterId(), view.ServerTime());

    /// <summary><see cref="FirstById(IEnumerable{EquipItem}, ItemDataTable, int, long, long)"/> over a bag view.</summary>
    public static EquipItem FirstById(InventoryView view, ItemDataTable table, int itemId) =>
        view == null ? null : FirstById(Slots(view, view.TabOfItem(itemId)), table, itemId, view.CharacterId(), view.ServerTime());

    /// <summary><see cref="ByTag(IEnumerable{EquipItem}, ItemDataTable, int, int, long, long)"/> over a bag view.</summary>
    public static int ByTag(InventoryView view, ItemDataTable table, int tag, int rarity) =>
        view == null ? 0 : ByTag(AllSlots(view), table, tag, rarity, view.CharacterId(), view.ServerTime());

    /// <summary><see cref="FirstByTag(IEnumerable{EquipItem}, ItemDataTable, int, long, long)"/> over a bag view.</summary>
    public static EquipItem FirstByTag(InventoryView view, ItemDataTable table, int tag) =>
        view == null ? null : FirstByTag(AllSlots(view), table, tag, view.CharacterId(), view.ServerTime());

    /// <summary>Unk_Inventory::FindItemByTag (@0x140a5e040, inventory.cpp:630) found an item: <paramref name="tag"/> is not 0
    /// and a bag item's data has that string tag (CItem::HasStringTag, the data's stringTag through
    /// <see cref="ItemTags.ByName"/>) and passes <paramref name="canUse"/> (PC::CanUseItem). Which of them the sort
    /// (FUN_140a5c650) puts first is not needed for whether one is found.</summary>
    public static bool HasItemWithTag(IEnumerable<EquipItem> items, ItemDataTable table, int tag, Func<EquipItem, ItemData, bool> canUse)
    {
        if (tag == 0 || items == null || table == null) return false;
        foreach (var e in items)
        {
            if (e == null || table.Get(e.Id) is not { } data) continue;
            if (ItemTags.ByName(data.StringTag) != tag) continue;
            if (canUse(e, data)) return true;
        }
        return false;
    }

    /// <summary>
    /// PC::CanUseItem (@0x14165c720): the part this port can decide — CItem::FUN_140528980 (an expired item is unusable
    /// unless it is a pet or its data HasMaidId) and an item bound to another character (CItemTransfer's binding and the
    /// socket gems' bindings, FUN_1406343b0) are unusable.
    /// STILL-OPEN: the PCBang and VIP gates, the wedding limit, the skin-layer gate, the score item's state and the
    /// CItemLockManager's lock are not ported, so those items count.
    /// </summary>
    public static bool CanUse(EquipItem e, ItemDataTable table, long characterId, long now)
    {
        if (e == null) return false;
        var data = table?.Get(e.Id);
        bool pet = data?.IsPetItem == true;
        if (!pet && data?.HasMaidId != true && e.ExpiryTime > 0 && e.ExpiryTime <= now) return false;   // CItem::IsExpired (item.cpp:1306)
        if (e.Transfer.HasBinding && e.Transfer.BindingId != 0 && e.Transfer.BindingId != characterId)
            return false;                                                                   // FUN_1406343b0
        if (e.Socket != null)
            foreach (var g in e.Socket.Gems)
                if (g != null && g.HasBind && g.BindCharacterId != 0 && g.BindCharacterId != characterId)
                    return false;                                                           // AllGemsUsableByCharacter
        return true;
    }
}
