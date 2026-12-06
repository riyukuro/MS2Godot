using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public partial class InventoryTests
{
    /// <summary>The bag reads a dialog makes with no inventory window (UISelectSuperWorldChatDialog's list and counts read the
    /// client's one Unk_Inventory, GetItemsInCategory / FUN_140a5f180): every item of the category in slot order, the count
    /// of an id per rarity (0 = any), nothing without a bag.</summary>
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
        Assert.That(new[] { 0, 1, 2, 3 }.Select(r => InventoryController.BagCountOf(v, id, r)), Is.EqualTo(new[] { 5, 3, 2, 0 }));
        Assert.That((InventoryController.CategoryItems(null, table, 7).Count(), InventoryController.BagCountOf(null, id, 0)), Is.EqualTo((0, 0)));
    }
}
