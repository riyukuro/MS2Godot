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

    /// <summary>FUN_140a5f410 (inventory.cpp:824-825): a bag item of the id and rarity counts only when its FUN_140529640 (the gacha
    /// dismantle id) equals the reference's, and each match adds the reference's own count (item.cpp:789), not the bag item's.</summary>
    [Test]
    [GameData]
    public void TheSameRarityCountMatchesTheDismantleIdAndAddsTheReferencesCount()
    {
        Packs();
        var table = NewModel().Tables.Items;
        int id = PlainItemId(table);
        var (v, _) = BagOf(7,
            new EquipItem { Id = id, Uid = 41, InventorySlot = 0, Amount = 5, Rarity = 1, GachaDismantleId = 0 },
            new EquipItem { Id = id, Uid = 42, InventorySlot = 1, Amount = 2, Rarity = 1, GachaDismantleId = 0 },
            new EquipItem { Id = id, Uid = 43, InventorySlot = 2, Amount = 6, Rarity = 1, GachaDismantleId = 3 },
            new EquipItem { Id = id, Uid = 44, InventorySlot = 3, Amount = 9, Rarity = 2, GachaDismantleId = 0 });
        Item Ref(long uid) => InventoryController.FindItem(v, table, uid);
        // reference 41 (count 5, dismantle id 0): matches 41 and 42 only (43 differs in dismantle id, 44 in rarity), 5 each
        Assert.That(InventoryController.BagCountSameRarity(v, table, Ref(41)), Is.EqualTo(10), "two matches of the reference's count 5");
        // reference 42 (count 2): the same two matches, 2 each
        Assert.That(InventoryController.BagCountSameRarity(v, table, Ref(42)), Is.EqualTo(4), "two matches of the reference's count 2");
        // reference 43 (count 6, dismantle id 3): only itself
        Assert.That(InventoryController.BagCountSameRarity(v, table, Ref(43)), Is.EqualTo(6), "one match");
    }
}
