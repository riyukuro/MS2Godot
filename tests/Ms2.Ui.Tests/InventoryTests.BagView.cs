using Ms2.Net.Packets;
using Ms2.Ui.Hud;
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
}
