using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public partial class InventoryTests
{
    /// <summary>PC::CanUseItem on a reference item (FUN_140a5f410, inventory.cpp:823): the same-rarity count of an expired or
    /// other-bound reference is 0, so the multi open count box is not offered for it.</summary>
    [Test]
    [GameData]
    public void TheSameRarityCountSkipsAReferenceTheCharacterCannotUse()
    {
        Packs();
        var table = NewModel().Tables.Items;
        int id = PlainItemId(table);
        var (v, _) = BagOf(7,
            new EquipItem { Id = id, Uid = 31, InventorySlot = 0, Amount = 2, Rarity = 1, ExpiryTime = Now - 10 },
            new EquipItem { Id = id, Uid = 32, InventorySlot = 1, Amount = 3, Rarity = 1 },
            new EquipItem { Id = id, Uid = 33, InventorySlot = 2, Amount = 4, Rarity = 1, Transfer = new ItemTransfer { HasBinding = true, BindingId = Other } });
        Item Ref(long uid) => InventoryController.FindItem(v, table, uid);
        Assert.That(InventoryController.BagCountSameRarity(v, table, Ref(32)), Is.EqualTo(9), "a usable reference counts the whole stack set");
        Assert.That(InventoryController.BagCountSameRarity(v, table, Ref(31)), Is.EqualTo(0), "expired reference");
        Assert.That(InventoryController.BagCountSameRarity(v, table, Ref(33)), Is.EqualTo(0), "reference bound to another character");
    }
}
