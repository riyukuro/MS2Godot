using System;
using System.Linq;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Tests;

/// <summary>Items that can be locked, the last four of them locked already, and a server that answers a choice at once and the lock itself
/// when it is told to.</summary>
sealed class LockStock
{
    public readonly ItemLockBook Book = new();
    /// <summary>What the server has listed.</summary>
    public readonly long[] Listed = new long[ItemLockBook.Slots];
    public readonly int Count;
    readonly ItemBook bag;
    readonly GameTables tables;

    public LockStock(ItemBook bag, GameTables tables, long first, int many, Action<object> sent)
    {
        (this.bag, this.tables) = (bag, tables);
        var items = tables.Items;
        var ids = Enumerable.Range(11300002, 4000).Concat(Enumerable.Range(15000002, 600))
            .Where(i => !string.IsNullOrEmpty(tables.ItemName(i)) && items.Get(i) is { } d && Can(new EquipItem { Id = i, Rarity = 4, Amount = 1 }, d)).Take(many).ToArray();
        Count = ids.Length;
        for (int i = 0; i < ids.Length; i++)
        {
            var item = new EquipItem { Id = ids[i], Uid = first + i, Rarity = 1 + i % 4, Amount = 1, LockState = i >= many - 4 ? (byte)1 : (byte)0 };
            for (int free = 0; free < 200 && bag.Get(item.Uid) == null; free++) { item.InventorySlot = (short)free; bag.Apply(new ItemMessage.Add(item)); }
        }
        Book.Send = p =>
        {
            sent(p);
            int at;
            if (p is ItemLockResetRequest) Array.Clear(Listed);
            else if (p is ItemLockSelectRequest s && (at = Array.IndexOf(Listed, 0)) >= 0) Book.Apply(new ItemLockMessage.Locked(Listed[at] = s.Uid, at));
            else if (p is ItemLockRemoveRequest r && (at = Array.IndexOf(Listed, r.Uid)) >= 0) { Listed[at] = 0; Book.Apply(new ItemLockMessage.Removed(r.Uid)); }
        };
        Book.Find = bag.Get;
        Book.CanBeLocked = r => Can(r, items.Get(r.Id));
    }

    static bool Can(EquipItem r, ItemData d) => ItemLockDialogController.CanBeItemLocked(r, d);

    public ItemLockDialogController Window() => new()
    {
        Book = Book, Now = () => 0, FindItem = uid => bag.Get(uid) is { } e ? InventoryController.ToItem(e, tables.Items) : null,
        ShiftHeld = () => false, ActionKeyDown = static _ => false, IsPreviewHudOn = static () => false,
    };
}
