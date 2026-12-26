using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>The own pets' window with a pet that is out and one bag full of pets, sweets and lock stones.</summary>
class PetCase : TableCase
{
    protected const long First = 7001, Carrier = 6001;
    public override string MovieField => "petSystemMovie";
    public override string ControllerField => "petSystem";
    public override Type Page => typeof(PhonePetWindow);
    protected GameTables Tables => Model.Tables;
    protected PetSystemDialogController C => (PetSystemDialogController)D.Controller;
    protected readonly Dictionary<long, Item> Bag = new();
    readonly PetInventory own = new();
    protected long Out;
    protected List<ItemData> Kinds;

    protected Item Add(long uid, ItemData d, int rarity, int level, long exp = 0, int amount = 1)
    {
        var item = Item.Create(Tables.Items, d.Id, amount);
        (item.Uid, item.Rarity) = (uid, rarity);
        item.Record = new EquipItem { Id = d.Id, Uid = uid, Rarity = rarity, Amount = amount, PetLevel = level, PetExp = exp, Options = new ItemOptions() };
        return Bag[uid] = item;
    }

    public override void Prepare()
    {
        var items = Tables.Items;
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
        own.ResetSlots((int)carrier.SlotNum);
        int n = 0;
        foreach (int id in items.Ids())
        {
            if (n == own.SlotCount - 3) break;
            if (items.Get(id) is { IsPetItem: false } d && !string.IsNullOrEmpty(Tables.ItemName(id)) && !string.IsNullOrEmpty(d.IconPath)) own.AddItem(new EquipItem { Id = id, Uid = 9000 + n++, Rarity = 1 + n % 5, Amount = n, InventorySlot = -1 });
        }
        Godot.GD.Print($"   pet {Bag[First].Data.Id}, another {carrier.Id}, its bag {own.SlotCount}, sweets and stones {Bag.Count - 34}");
    }

    protected virtual void Give(PetSystemDialogController c)
    {
        c.Info = () => Out == 0 ? null : new PetIdentity(Out == First ? "Momo" : "", Bag[Out].Record.PetExp, 0, (short)Bag[Out].Record.PetLevel, 1, 1);
        c.PetBag = () => own;
        c.TabItems = tab => Bag.Values.Where(i => i.Data.IsPetItem == (tab == PetSlotBag.PetTab));
        c.FindItem = uid => Bag.GetValueOrDefault(uid);
        c.TabSlotCount = _ => 48;
        c.SummonUid = () => Out;
        c.CollectCount = id => id % 3;
        c.Meso = () => 5_000_000_000;
        c.Send = p => { D.Sent.Add(p); return true; };
        c.Unsummon = uid => D.Sent.Add("away " + uid);
        c.Summon = uid => D.Sent.Add("out " + uid);
        c.Notice = t => D.Sent.Add("notice " + t);
        c.NoticeText = t => D.Sent.Add("notice " + t);
    }

    public override void Open()
    {
        var c = new PetSystemDialogController { Pet = () => Bag.GetValueOrDefault(Out) };
        Give(c);
        D.Call("ShowPetSystem", c);
    }

    public override async Task Pictures()
    {
        await D.Look("info", aside: true);
        if (C.Native == null) { Tree(); Godot.GD.Print(new Ms2.Ui.Items.ItemTooltip(C.Model, 0).OptionDescription(Bag[Out]).Replace("\n", "|")); }
        Out = Carrier;
        C.NotifyPage(1);
        await D.Seconds(1);
        await D.Look("carrier", aside: true);
        Out = 0;
        C.NotifyPage(2);
        await D.Seconds(1);
        await D.Look("none", aside: true);
        Out = First;
        C.NotifyPage(1);
        await D.Seconds(1);
        // the remaking last: it lets nothing be pressed until the server has answered
        foreach (int i in new[] { 1, 2, 4, 3 })
        {
            if (C.Native is { Tabs: var tabs } && i >= tabs.Count) return;
            await D.On(72 + 121 * i, 80, true);
            await D.Seconds(1);
            await D.Look("page" + i, aside: true);
            if (C.Native == null && i != 4) await Movie(i);
        }
    }

    /// <summary>What a press does in the original's pages: a card, two of what is used up, one of them again.</summary>
    async Task Movie(int i)
    {
        string Chosen() => C.Current switch
        {
            PetComposePage p => $"{p.UidPet} with {string.Join(' ', p.Selected)}",
            PetEvolutionPage p => $"{p.UidPet} with {string.Join(' ', p.Selected)}",
            PetRemakeOptionPage p => $"{p.UidPet}, state {p.State}",
            _ => "another page",
        };
        double cards = 192, food = i == 3 ? 509.8 : 455;
        async Task Press(double x, double y, string what)
        {
            await D.On(x, y, true);
            await D.Frames(3);
            Godot.GD.Print($"   page {i}, {what}: {Chosen()}, sent {string.Join(", ", D.Sent)}");
            await D.Seconds(0.6);
        }
        if (C.Current is PetRemakeOptionPage r) r.OnPacket(new Ms2.Net.Packets.ChangeAttributesPacket(6), null);
        await Press(566 + 30 + 63, cards, "a card");
        await D.Look("page" + i + "-card", aside: true);
        await Press(566 + 30, food, "food");
        await Press(566 + 30, food, "food again");
        await D.Look("page" + i + "-food", aside: true);
        if (i != 3) await Press(18 + 72 + 30, i == 1 ? 390 : 417, "a chosen one");
        Tree();
    }

    /// <summary>What code has made of the movie: its parts with their classes and places.</summary>
    void Tree()
    {
        void Say(AsDisplayObject o, int depth)
        {
            if (o == null) return;
            string text = o is AsTextField f ? $" \"{f.text}\"" : "";
            Godot.GD.Print(FormattableString.Invariant($"   {new string(' ', 2 * depth)}{o.name} <{o.Class?.Name}> {o.x:0.#},{o.y:0.#} {o.width:0.#}x{o.height:0.#} s{o.scaleX:0.###},{o.scaleY:0.###}{(o.visible ? "" : " hidden")}{text}"));
            if (depth < 6 && o is AsContainer c) for (int i = 0; i < c.numChildren; i++) Say(c.getChildAt(i) as AsDisplayObject, depth + 1);
        }
        Say(D.Movie.Host.Entity as AsDisplayObject, 0);
    }
}

/// <summary>The window of another player's pet.</summary>
sealed class OtherPetCase : PetCase
{
    public override string MovieField => "otherPetMovie";
    public override string ControllerField => "otherPet";
    public override void Open()
    {
        var c = new OtherPetSystemDialogController();
        Give(c);
        c.ShowPet(Bag[First], "Player");
        D.Call("ShowOtherPetWindow", c);
    }
}
