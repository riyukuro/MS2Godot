using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Ui;

/// <summary>
/// The client's one bag (Unk_Inventory), read by the dialogs whether the inventory window was opened or not: the live session's
/// bag, offline the fixture bag, the same view the inventory window shows (<see cref="OpenInventory"/>). The reads are
/// <see cref="InventoryController"/>'s static forms over that view; what needs the window's controller (item use, the
/// wearer) still goes through it.
/// </summary>
public partial class HudScene
{
    InventoryView BagView => Ms2Godot.Net.LiveSession.Instance is { } live ? live.Inventory : inventory?.View ?? OfflineInventory();
    ItemDataTable BagTable => hudModel?.Tables?.Items;

    /// <summary>FindItemByUid: the bag item of the uid, null for none.</summary>
    Item BagItem(long uid) => InventoryController.FindItem(BagView, BagTable, uid);
    /// <summary>GetItemUidsInCategory then FindItemByUid: the category's items in slot order.</summary>
    IEnumerable<Item> BagCategory(int category) => InventoryController.CategoryItems(BagView, BagTable, category);
    /// <summary>FUN_140a5f180(id, 0): the bag count of the id, the items the character can use (PC::CanUseItem).</summary>
    int BagCountOf(int itemId) => InventoryController.BagCountOf(BagView, BagTable, itemId);
    /// <summary>GetItemCountByFilter(id, 0, 1): <see cref="BagCountOf"/> without the locked items (the exchange scroll's key).</summary>
    int BagCountUnlocked(int itemId) => InventoryCount.ByFilter(BagView, BagTable, itemId, 0, true);
    /// <summary>FUN_140a5e2e0(id): the bag's first item of the id the character can use.</summary>
    Item BagFirstById(int itemId) => InventoryController.FindFirstById(BagView, BagTable, itemId);
    /// <summary>FUN_140a5f7b0(tag, 0): the count of the bag items with the string tag the character can use.</summary>
    int BagCountOfTag(int tag) => InventoryController.BagCountOfTag(BagView, BagTable, tag);
    /// <summary>FindItemByTag: the first bag item with the string tag the character can use, by expiry; null for none.</summary>
    Item BagFirstByTag(int tag) => InventoryController.FindFirstByTag(BagView, BagTable, tag);
}
