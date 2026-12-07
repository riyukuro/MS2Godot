using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public partial class InventoryTests
{
    // The bag's by-id and by-tag reads skip an item the character cannot use: FUN_140a5f180 (inventory.cpp:782),
    // FUN_140a5e2e0 (:650), FUN_140a5f7b0 (:835), FindItemByTag (:630) and GetItemCountByFilter (:743) each skip
    // `player->CanUseItem(item) == 0` (PC::CanUseItem, pc.cpp:4683). Every test keeps a usable item beside the skipped
    // ones, so the usable rule is checked in each.

    const long Now = 1_000_000, Me = 5, Other = 9;

    static int PlainItemId(ItemDataTable table) =>
        ItemFunctionSweepTests.ItemIds(packs).First(i => table.Get(i) is { } d && !d.IsPetItem && !d.HasMaidId);

    static (InventoryView view, ItemBook book) BagOf(int tab, params EquipItem[] items)
    {
        var book = new ItemBook { TabOf = i => tab, BaseSlots = _ => 48 };
        book.Apply(new ItemMessage.LoadTab(tab, items));
        return (new InventoryView(book) { ServerTime = () => Now, CharacterId = () => Me }, book);
    }

    static ItemDataTable TagTable(out int tag, out int key)
    {
        var table = NewModel().Tables.Items;
        tag = ItemTags.ByName("LulluKey");
        key = table.TagItemId(tag);
        if (tag == 0 || key == 0 || table.Get(key) is not { } d || d.IsPetItem || d.HasMaidId) Assert.Ignore("no plain LulluKey item in this data");
        return table;
    }

    /// <summary>CItem::FUN_140528980: an item whose expiry time has passed is not counted or found by id or by tag; an item
    /// with no expiry or a later one is.</summary>
    [Test]
    [GameData]
    public void TheBagReadsSkipAnExpiredItem()
    {
        Packs();
        var table = NewModel().Tables.Items;
        int id = PlainItemId(table);
        var (v, _) = BagOf(7,
            new EquipItem { Id = id, Uid = 72, InventorySlot = 0, Amount = 2, Rarity = 1, ExpiryTime = Now - 10 },
            new EquipItem { Id = id, Uid = 71, InventorySlot = 1, Amount = 3, Rarity = 1 },
            new EquipItem { Id = id, Uid = 73, InventorySlot = 2, Amount = 4, Rarity = 1, ExpiryTime = Now + 10 });
        Assert.That(InventoryController.BagCountOf(v, table, id), Is.EqualTo(7), "FUN_140a5f180");
        Assert.That(InventoryController.FindFirstById(v, table, id)?.Uid, Is.EqualTo(71L), "FUN_140a5e2e0");
        Assert.That(InventoryCount.ByFilter(v, table, id, 0, true), Is.EqualTo(7), "GetItemCountByFilter");

        var tags = TagTable(out int tag, out int key);
        var (t, _) = BagOf(key / 10000000,
            new EquipItem { Id = key, Uid = 62, InventorySlot = 0, Amount = 2, Rarity = 1, ExpiryTime = Now - 10 },
            new EquipItem { Id = key, Uid = 61, InventorySlot = 1, Amount = 3, Rarity = 1 });
        Assert.That(InventoryController.BagCountOfTag(t, tags, tag), Is.EqualTo(3), "FUN_140a5f7b0");
        Assert.That(InventoryController.FindFirstByTag(t, tags, tag)?.Uid, Is.EqualTo(61L), "FindItemByTag: the expired item sorts first but is skipped");
    }

    /// <summary>FUN_1406343b0: an item bound to another character (its transfer binding or a socket gem's bind) is not counted
    /// or found; one bound to this character is.</summary>
    [Test]
    [GameData]
    public void TheBagReadsSkipAnItemBoundToAnotherCharacter()
    {
        Packs();
        var table = NewModel().Tables.Items;
        int id = PlainItemId(table);
        var gemBound = new ItemSocket();
        gemBound.Gems.Add(new SocketGem { GemId = 1, HasBind = true, BindCharacterId = Other });
        var (v, _) = BagOf(7,
            new EquipItem { Id = id, Uid = 81, InventorySlot = 0, Amount = 2, Rarity = 1, Transfer = new ItemTransfer { HasBinding = true, BindingId = Other } },
            new EquipItem { Id = id, Uid = 82, InventorySlot = 1, Amount = 4, Rarity = 1, Socket = gemBound },
            new EquipItem { Id = id, Uid = 83, InventorySlot = 2, Amount = 3, Rarity = 1, Transfer = new ItemTransfer { HasBinding = true, BindingId = Me } });
        Assert.That(InventoryController.BagCountOf(v, table, id), Is.EqualTo(3), "FUN_140a5f180");
        Assert.That(InventoryController.FindFirstById(v, table, id)?.Uid, Is.EqualTo(83L), "FUN_140a5e2e0");

        var tags = TagTable(out int tag, out int key);
        var (t, _) = BagOf(key / 10000000,
            new EquipItem { Id = key, Uid = 91, InventorySlot = 0, Amount = 2, Rarity = 1, ExpiryTime = Now + 10, Transfer = new ItemTransfer { HasBinding = true, BindingId = Other } },
            new EquipItem { Id = key, Uid = 92, InventorySlot = 1, Amount = 3, Rarity = 1, Transfer = new ItemTransfer { HasBinding = true, BindingId = Me } });
        Assert.That(InventoryController.BagCountOfTag(t, tags, tag), Is.EqualTo(3), "FUN_140a5f7b0");
        Assert.That(InventoryController.FindFirstByTag(t, tags, tag)?.Uid, Is.EqualTo(92L), "FindItemByTag");
    }

    /// <summary>GetItemCountByFilter's third word (CItem::FUN_140528e20): the exchange scroll's key count skips a locked item
    /// (lock state 1, or 0 with the unlock time ahead); the plain count FUN_140a5f180 does not.</summary>
    [Test]
    [GameData]
    public void TheExchangeScrollCountSkipsALockedItem()
    {
        Packs();
        var table = NewModel().Tables.Items;
        int id = PlainItemId(table);
        var (v, _) = BagOf(7,
            new EquipItem { Id = id, Uid = 75, InventorySlot = 0, Amount = 2, Rarity = 1, LockState = 1 },
            new EquipItem { Id = id, Uid = 76, InventorySlot = 1, Amount = 4, Rarity = 1, LockState = 0, UnlockTime = Now + 10 },
            new EquipItem { Id = id, Uid = 77, InventorySlot = 2, Amount = 3, Rarity = 1, LockState = 0, UnlockTime = Now - 10 });
        Assert.That(InventoryCount.ByFilter(v, table, id, 0, true), Is.EqualTo(3), "GetItemCountByFilter(id, 0, 1)");
        Assert.That(InventoryCount.ByFilter(v, table, id, 0, false), Is.EqualTo(9), "GetItemCountByFilter(id, 0, 0)");
        Assert.That(InventoryController.BagCountOf(v, table, id), Is.EqualTo(9), "FUN_140a5f180");
    }

    /// <summary>CPetManager::FindItemById / CountItems (petmanager.cpp:688, :704): the pet bag and the inventory each skip an expired
    /// item and one bound to another character; an expired pet bag potion falls through to the inventory's usable one.</summary>
    [Test]
    [GameData]
    public void ThePetBagReadsSkipItemsTheCharacterCannotUse()
    {
        Packs();
        var table = NewModel().Tables.Items;
        int id = PlainItemId(table);
        var pet = new[]
        {
            new EquipItem { Id = id, Uid = 11, Amount = 2, Rarity = 1, ExpiryTime = Now - 10 },
            new EquipItem { Id = id, Uid = 12, Amount = 5, Rarity = 1, Transfer = new ItemTransfer { HasBinding = true, BindingId = Other } },
        };
        var bag = new[]
        {
            new EquipItem { Id = id, Uid = 21, Amount = 3, Rarity = 1, Transfer = new ItemTransfer { HasBinding = true, BindingId = Other } },
            new EquipItem { Id = id, Uid = 22, Amount = 4, Rarity = 1 },
        };
        Assert.That(InventoryCount.FirstByIdPetBagFirst(pet, bag, table, id, Me, Now)?.Uid, Is.EqualTo(22L), "FindItemById");
        Assert.That(InventoryCount.ByIdWithPetBag(pet, bag, table, id, Me, Now), Is.EqualTo(4), "CountItems");
        Assert.That(InventoryCount.ByIdWithPetBag(null, bag, table, id, Me, Now), Is.EqualTo(4), "no pet bag");
    }
}
