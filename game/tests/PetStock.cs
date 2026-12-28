using System;
using System.Collections.Generic;
using System.Linq;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Tests;

/// <summary>A pet that is out, its bag, and a bag full of pets, sweets and lock stones for the checks of the pets' windows.</summary>
sealed class PetStock
{
    public const long First = 7001, Carrier = 6001;
    readonly GameTables Tables;
    public readonly Dictionary<long, Item> Bag = new();
    public readonly PetInventory Own = new();
    public long Out;
    public readonly List<ItemData> Kinds;

    Item Add(long uid, ItemData d, int rarity, int level, long exp = 0, int amount = 1)
    {
        var item = Item.Create(Tables.Items, d.Id, amount);
        (item.Uid, item.Rarity) = (uid, rarity);
        item.Record = new EquipItem { Id = d.Id, Uid = uid, Rarity = rarity, Amount = amount, PetLevel = level, PetExp = exp, Options = new ItemOptions() };
        return Bag[uid] = item;
    }

    public PetStock(GameTables tables)
    {
        Tables = tables;
        var items = Tables.Items;
        Tables.ReadItemTooltip();   // in the game a field load has read them
        Kinds = [.. Tables.Pets.Ids.Select(Tables.Pets.Find).Where(p => p.Type == 1 && items.Get((int)p.GetItemId()) is { IsPetItem: true } d && d.PetId == p.Id && !string.IsNullOrEmpty(Tables.ItemName(d.Id)))
            .OrderByDescending(p => p.PassiveSkill != null).ThenByDescending(p => p.SlotNum).Take(20).Select(p => items.Get((int)p.GetItemId()))];
        long uid = First;
        for (int i = 0; i < 34; i++) Add(uid++, Kinds[i % 3 == 0 ? 0 : i % Kinds.Count], 1 + i % 4, i % 3 == 0 ? (int)Tables.PetMaxLevel : 1 + i, 40 * i);
        var carrier = Tables.Pets.Ids.Select(Tables.Pets.Find).Where(p => p.Type == 0 && p.SlotNum >= 16 && items.Get((int)p.GetItemId()) is { IsPetItem: true } d && d.PetId == p.Id && !string.IsNullOrEmpty(Tables.ItemName(d.Id)))
            .OrderByDescending(p => p.SlotNum).First();
        Add(Carrier, items.Get((int)carrier.GetItemId()), 4, 1);
        for (int i = 0; i < 34; i++)
            for (int k = 0; k < 2 + i % 3; k++) (Bag[First + i].Record.Options.Stat[0][3 + k], Bag[First + i].Record.Options.Stat[2][8 + 3 * k]) = (10 + i + k, 5 + k);
        Bag[First].Record.PetLevel = 12;
        Bag[First].Rarity = Bag[First].Record.Rarity = 3;
        Out = First;
        int sweets = 0;
        foreach (int id in items.Ids())
        {
            if (items.Get(id) is not { } d || string.IsNullOrEmpty(Tables.ItemName(id))) continue;
            if (d.IsPetExp && sweets++ < 3 || d.FunctionName == PetRemakeOptionPage.LockFunction && d.FunctionArgInt(0, 0) > 0) Add(uid++, d, Math.Max(1, d.Rank), 0, 0, 30);
        }
        Own.ResetSlots((int)carrier.SlotNum);
        int n = 0;
        foreach (int id in items.Ids())
        {
            if (n == Own.SlotCount - 3) break;
            if (items.Get(id) is { IsPetItem: false } d && !string.IsNullOrEmpty(Tables.ItemName(id)) && !string.IsNullOrEmpty(d.IconPath)) Own.AddItem(new EquipItem { Id = id, Uid = 9000 + n++, Rarity = 1 + n % 5, Amount = n, InventorySlot = -1 });
        }
        Godot.GD.Print($"   pet {Bag[First].Data.Id}, another {carrier.Id}, its bag {Own.SlotCount}, sweets and stones {Bag.Count - 34}");
    }

    /// <summary>What a window of the pets asks, answered from here; what it sends goes to <paramref name="sent"/>.</summary>
    public void Give(PetSystemDialogController c, Action<object> sent)
    {
        c.Gms2 = Tables.Locale == "NA";
        c.Info = () => Out == 0 ? null : new PetIdentity(Out == First ? "Momo" : "", Bag[Out].Record.PetExp, 0, (short)Bag[Out].Record.PetLevel, 1, 1);
        c.PetBag = () => Own;
        c.TabItems = tab => Bag.Values.Where(i => i.Data.IsPetItem == (tab == PetSlotBag.PetTab));
        c.FindItem = uid => Bag.GetValueOrDefault(uid);
        c.TabSlotCount = _ => 48;
        c.SummonUid = () => Out;
        c.CollectCount = id => id % 3;
        c.Meso = () => 5_000_000_000;
        c.CountByTag = (_, _) => 500;
        c.Send = p => { sent(p); return true; };
        c.Unsummon = uid => sent("away " + uid);
        c.Summon = uid => sent("out " + uid);
        c.Notice = t => sent("notice " + t);
        c.NoticeText = t => sent("notice " + t);
    }
}
