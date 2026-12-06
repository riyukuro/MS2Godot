using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public partial class InventoryTests
{
    /// <summary>The category read a dialog makes with no inventory window (UISelectSuperWorldChatDialog's list reads the client's
    /// one Unk_Inventory, GetItemsInCategory): every item of the category in slot order, nothing without a bag. Its counts
    /// (FUN_140a5f180) are InventoryCount.ById, covered by the mastery tests.</summary>
    [Test]
    [GameData]
    public void TheBagReadsWorkWithoutTheInventoryWindow()
    {
        Packs();
        var table = NewModel().Tables.Items;
        int id = ItemFunctionSweepTests.ItemIds(packs).First(i => table.Get(i) != null);
        var book = new ItemBook { TabOf = _ => 7, BaseSlots = _ => 48 };
        book.Apply(new ItemMessage.LoadTab(7, new[]
        {
            new EquipItem { Id = id, Uid = 71, InventorySlot = 0, Amount = 3, Rarity = 1 },
            new EquipItem { Id = id, Uid = 72, InventorySlot = 1, Amount = 2, Rarity = 2 },
        }));
        var v = new InventoryView(book);
        Assert.That(InventoryController.CategoryItems(v, table, 7).Select(i => i.Uid), Is.EqualTo(new[] { 71L, 72L }));
        Assert.That(InventoryController.CategoryItems(v, table, 6), Is.Empty);
        Assert.That(InventoryController.CategoryItems(null, table, 7), Is.Empty);
    }

    /// <summary>The by-uid and by-id reads the HUD's dialogs make over the one bag with no inventory window (the pet window, the
    /// treasure map, the billboard and the cube bill find an item by uid; the capsule, select box, repacking and exchange scrolls
    /// and the board game count an id, the capsule finds its first item): FindItemByUid, FUN_140a5f180(id, 0) and FUN_140a5e2e0;
    /// nothing without a bag or an item table.</summary>
    [Test]
    [GameData]
    public void TheUidAndIdReadsWorkWithoutTheInventoryWindow()
    {
        Packs();
        var table = NewModel().Tables.Items;
        int id = ItemFunctionSweepTests.ItemIds(packs).First(i => table.Get(i) != null);
        var book = new ItemBook { TabOf = _ => 7, BaseSlots = _ => 48 };
        book.Apply(new ItemMessage.LoadTab(7, new[]
        {
            new EquipItem { Id = id, Uid = 71, InventorySlot = 0, Amount = 3, Rarity = 1 },
            new EquipItem { Id = id, Uid = 72, InventorySlot = 1, Amount = 2, Rarity = 2 },
        }));
        var v = new InventoryView(book);
        Assert.That(InventoryController.FindItem(v, table, 72) is { } i ? (i.Uid, i.ItemId, i.Rarity) : default, Is.EqualTo((72L, id, 2)));
        Assert.That(InventoryController.FindItem(v, table, 73), Is.Null, "no item of the uid");
        Assert.That(InventoryController.BagCountOf(v, table, id), Is.EqualTo(5));
        Assert.That(InventoryController.FindFirstById(v, table, id)?.Uid, Is.EqualTo(71L));
        Assert.That((InventoryController.BagCountOf(v, table, id + 1), InventoryController.FindFirstById(v, table, id + 1)), Is.EqualTo((0, (Item)null)));
        Assert.That((InventoryController.FindItem(null, table, 71), InventoryController.FindItem(v, null, 71), InventoryController.BagCountOf(null, table, id),
            InventoryController.FindFirstById(null, table, id)), Is.EqualTo(((Item)null, (Item)null, 0, (Item)null)));
    }

    /// <summary>The tag reads the Lullu box, the pet box and the exchange scroll make over the one bag with no inventory window:
    /// FUN_140a5f7b0(tag, 0) counts every bag item of the tag, FindItemByTag finds one; tag 0 or no bag gives nothing.</summary>
    [Test]
    [GameData]
    public void TheTagReadsWorkWithoutTheInventoryWindow()
    {
        Packs();
        var table = NewModel().Tables.Items;
        int tag = ItemTags.ByName("LulluKey");
        int key = table.TagItemId(tag);
        if (tag == 0 || key == 0) Assert.Ignore("no LulluKey item in this data");
        int other = ItemFunctionSweepTests.ItemIds(packs).First(i => i != key && table.Get(i) is { } d && ItemTags.ByName(d.StringTag) != tag);
        var book = new ItemBook { TabOf = i => i / 10000000, BaseSlots = _ => 48 };
        var v = new InventoryView(book);
        Assert.That((InventoryController.BagCountOfTag(v, table, tag), InventoryController.FindFirstByTag(v, table, tag)), Is.EqualTo((0, (Item)null)));
        book.Apply(new ItemMessage.LoadTab(key / 10000000, new[]
        {
            new EquipItem { Id = key, Uid = 61, InventorySlot = 0, Amount = 3, Rarity = 1 },
            new EquipItem { Id = key, Uid = 62, InventorySlot = 1, Amount = 2, Rarity = 1 },
        }));
        if (other / 10000000 != key / 10000000)
            book.Apply(new ItemMessage.LoadTab(other / 10000000, new[] { new EquipItem { Id = other, Uid = 63, InventorySlot = 0, Amount = 7, Rarity = 1 } }));
        Assert.That(InventoryController.BagCountOfTag(v, table, tag), Is.EqualTo(5));
        Assert.That(InventoryController.FindFirstByTag(v, table, tag)?.ItemId, Is.EqualTo(key));
        Assert.That((InventoryController.BagCountOfTag(v, table, 0), InventoryController.BagCountOfTag(null, table, tag),
            InventoryController.FindFirstByTag(null, table, tag)), Is.EqualTo((0, 0, (Item)null)));
    }
}
