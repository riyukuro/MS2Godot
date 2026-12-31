using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Wire;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

// The windows whose lists or fields are held (HeldBehaviour), each with what fills it far enough that its list runs.

/// <summary>A window over a bag of its own; what it sends goes nowhere.</summary>
public abstract class HeldBagBehaviour : HeldBehaviour
{
    protected readonly List<Item> Bag = new();
    protected object Shown;
    protected override object Controller => Shown;
    protected bool Global => Tables.Locale == "NA";
    protected static void Sent(IOutPacket p) { }

    protected Item Make(int id, long uid, int rarity, uint count = 1)
    {
        var item = Item.Create(Tables.Items, id, rarity);
        (item.Uid, item.Rarity, item.Count) = (uid, rarity, count);
        item.Record = new EquipItem { Id = id, Uid = uid, Rarity = rarity, Amount = (int)count };
        return item;
    }

    protected IEnumerable<int> Named(params (int From, int Count)[] ranges) =>
        ranges.SelectMany(r => Enumerable.Range(r.From, r.Count)).Where(i => !string.IsNullOrEmpty(Tables.ItemName(i)) && Tables.Items.Get(i) != null);

    protected static readonly (int, int)[] Gear = { (11300002, 4000), (15000002, 600), (13000002, 600) };

    /// <summary>The pictures of the windows that a workbench opens are drawn by a worker.</summary>
    protected async Task Boards(string look)
    {
        Call("PrepareBoardArts");
        object art = Field<object>(look);
        if (art?.GetType().GetField("Started")?.GetValue(art) is Task started) await started;
    }
}

public sealed class HeldBreakBehaviour : HeldBagBehaviour
{
    protected override string MovieField => "itemBreakMovie";
    protected override Task Art() => Boards("dismantleLook");
    protected override void Fill()
    {
        foreach (int id in Named(Gear).Where(i => Tables.Items.Get(i) is { EnableBreak: not 0, HasSkinType: false }).Take(40)) Bag.Add(Make(id, 5001 + Bag.Count, 1 + Bag.Count % 4));
    }

    protected override void Show() => Show(null);
    void Show(ItemBreakDialogController.Held held)
    {
        var manager = new ItemBreakManager
        {
            Send = Sent, Find = uid => Bag.Find(i => i.Uid == uid), ShowBox = _ => { }, Text = key => Tables.Common(key) ?? key, Common = id => Tables.Common(id) ?? "",
            ItemName = i => ItemTooltip.FormatName(Tables, i), TextColor = Tables.Items.TextColor, NoticeId = (_, _) => { }, NoticeKey = _ => { },
        };
        var c = new ItemBreakDialogController(false) { Mgr = manager, TakeOver = held, ChatLine = (_, _) => { }, ShowData = _ => { } };
        Shown = c;
        Call("ShowItemBreak", c, (Action)(() => { }), (Action<ItemBreakDialogController.Held>)Show);
    }
}

public sealed class HeldMergeBehaviour : HeldBagBehaviour
{
    readonly List<Item> crystals = new();
    protected override string MovieField => "itemMergeMovie";
    protected override Task Art() => Boards("mergeLook");
    protected override void Fill()
    {
        foreach (int id in Tables.Items.Ids().Where(i => Tables.Items.Get(i) is { Type: 0x13, Subtype: 1 or 2 or 21 or 22 }).Take(20))
            crystals.Add(Make(id, 1001 + crystals.Count, Math.Max(1, Tables.Items.Get(id).Rank), 3));
        foreach (int id in Named(Gear).Where(i => Tables.Items.Get(i) is { Fusionable: not 0 }).Take(30))
        {
            var item = Make(id, 1 + Bag.Count, 4 + Bag.Count % 2);
            item.Record.Options = Global ? ItemOptions.ForGms2() : new ItemOptions();
            Bag.Add(item);
        }
    }

    protected override void Show() => Show(null);
    void Show(ItemMergeOptionDialogController.Held held)
    {
        var all = Bag.Concat(crystals).ToDictionary(i => i.Uid);
        var c = new ItemMergeOptionDialogController
        {
            TakeOver = held, IsGms2 = Global, Send = Sent, Find = uid => all.GetValueOrDefault(uid), BagItems = () => Bag, Meso = () => 100_000_000,
            CountById = _ => 5000, CountByTag = _ => 5000, Notice = _ => { }, MissingBox = _ => { }, Text = key => Tables.Common(key) ?? key,
            ItemName = id => Tables.ItemName(id) ?? "", ShowData = _ => { },
        };
        Shown = c;
        Call("ShowItemMerge", c, (Action<ItemMergeOptionDialogController.Held>)Show);
    }
}

public sealed class HeldRemakeBehaviour : HeldBagBehaviour
{
    static readonly int[] Kinds = { 112, 113, 118, 119, 120, 121, 114, 116, 117 };
    protected override string MovieField => "itemRemakeMovie";
    protected override void Fill()
    {
        var ids = Kinds.SelectMany(kind => Named((kind * 100000, 5000)).Where(i => Tables.Items.Get(i) is { LevelLimit: >= 50 and < 100, RemakeDisable: false }).Take(2)).ToArray();
        for (int i = 0; i < 30; i++)
        {
            var item = Make(ids[i % ids.Length], 1 + i, 4 + i % 3);
            item.Record.RemakeCount = i;
            foreach (int stat in new[] { 1, 3, 26, 27 }) item.Record.Options.Stat[2][stat] = 10 + 3 * stat;
            Bag.Add(item);
        }
    }

    protected override void Show() => Show(null, 0);
    void Show(ItemRemakeOptionDialogController.Paid paid, long chosen)
    {
        var c = new ItemRemakeOptionDialogController
        {
            TakeOver = paid, FirstItem = chosen, Gms2 = Global, Send = Sent, FindItem = uid => Bag.Find(i => i.Uid == uid),
            BagItems = cat => cat == 0 ? Bag.ToArray() : Array.Empty<Item>(), WornItems = () => Array.Empty<Item>(), CountByTag = (_, _) => 5000,
            Meso = () => 9_000_000, Store = _ => { },
        };
        Shown = c;
        Call("ShowItemRemake", c, (Action<ItemRemakeOptionDialogController.Paid, long>)Show);
        c.ShowData = _ => { };
        if (!Global) Later(() => c.OnPacket(new ChangeAttributesPacket(6) { Result = 0 }, null));     // the window takes no mouse before this answer
    }
}

public sealed class HeldLimitBreakBehaviour : HeldBagBehaviour
{
    protected override string MovieField => "unlimitedEnchantMovie";
    protected override Task Art() => Boards("limitBreakLook");
    protected override void Fill()
    {
        var kinds = Tables.Items.Ids().Where(i => Tables.Items.Get(i) is { UnlimitedEnchantMaxGrade: > 0 } d && Tables.ItemOptions.EnchantLimitOf(d) != null).Take(6).ToArray();
        for (int i = 0; i < 40; i++)
        {
            int id = kinds[i % kinds.Length];
            var item = Make(id, 1 + i, 4);
            item.EnchantLevel = item.Record.Enchant.Level = Tables.ItemOptions.EnchantLimitOf(Tables.Items.Get(id))!.Value.MaxGrade;
            foreach (int stat in new[] { 1, 26, 27, 28 }) item.Record.Options.Stat[0][stat] = 200;
            Bag.Add(item);
        }
    }

    protected override void Show() => Show(null, 0);
    void Show(UnlimitedEnchantDialogController.Held held, long first)
    {
        var c = new UnlimitedEnchantDialogController
        {
            FirstItem = first, TakeOver = held, FindItem = uid => Bag.Find(i => i.Uid == uid), BagItems = cat => cat == 0 ? Bag : new List<Item>(),
            WornItems = () => Array.Empty<Item>(), CountByTag = _ => 2500, Send = Sent,
        };
        Shown = c;
        Call("ShowUnlimitedEnchant", c, (Action<UnlimitedEnchantDialogController.Held, long>)Show);
    }
}

public sealed class HeldTransferBehaviour : HeldBagBehaviour
{
    protected override string MovieField => "enchantTransformMovie";
    protected override Task Art() => Boards("transferLook");
    protected override void Fill()
    {
        var kinds = new List<(int Id, int Rank, int Enchant)>();
        foreach (int id in Tables.EnchantTransform.ItemIds.OrderBy(i => i))
        {
            if (kinds.Count >= 8) break;
            if (Tables.Items.Get(id) is not { } d) continue;
            foreach (var (rank, level) in Enumerable.Range(1, 6).SelectMany(r => Enumerable.Range(0, 21).Select(e => (r, e))))
                if (Tables.EnchantTransform.Find(id, rank, d.LevelLimit, level, d.EquipSubtype) != null) { kinds.Add((id, rank, level)); break; }
        }
        for (int i = 0; i < 40; i++)
        {
            var (id, rank, level) = kinds[i % kinds.Count];
            var item = Make(id, 1 + i, rank);
            item.EnchantLevel = item.Record.Enchant.Level = level;
            Bag.Add(item);
        }
    }

    protected override void Show() => Show(null, 0);
    void Show(ItemEnchantTransformDialogController.Held held, long first)
    {
        var c = new ItemEnchantTransformDialogController { FirstItem = first, TakeOver = held, GearItems = () => Bag, Now = () => 1_000_000, Money = () => long.MaxValue, Send = Sent, ShowData = _ => { } };
        Shown = c;
        Call("ShowEnchantTransform", c, (Action<ItemEnchantTransformDialogController.Held, long>)Show);
    }
}

public sealed class HeldLapenshardBehaviour : HeldBagBehaviour
{
    protected override string MovieField => "lapenshardMovie";
    protected override Task Art() => Boards("lapenshardLook");
    protected override void Fill()
    {
        (Model.Player.Level, Model.Player.JobGroup) = (99, 10);
        foreach (int id in Tables.Lapenshards.ItemIds().Where(i => Tables.Items.Get(i) is { IsLapenshard: true }).OrderBy(i => i).Take(40))
        {
            var item = Item.Create(Tables.Items, id, 0);
            (item.Uid, item.Count) = (1 + Bag.Count, (uint)(1 + id % 3));
            Bag.Add(item);
        }
    }

    protected override void Show() => Show(null);
    void Show(LapenshardSystemController old)
    {
        var c = new LapenshardSystemController { Send = _ => true, InventoryItems = cat => cat == 0xd ? Bag : new List<Item>(), CanUseItem = _ => true, ShowBox = _ => { }, CloseBox = _ => { } };
        c.AddTab(new LapenshardEquipTabPage());
        c.AddTab(new LapenshardUpgradeTabPage { Mesos = () => 1_000_000_000, CountItems = (_, _) => 46000, CountByTag = _ => 46000 });
        if (old != null) c.TakeOver(old);
        Shown = c;
        Call("ShowLapenshard", c, (Action<LapenshardSystemController>)Show);
    }
}

public sealed class HeldSocketBehaviour : HeldBagBehaviour
{
    readonly List<Item> gems = new();
    protected override string MovieField => "itemSocketSystemMovie";
    protected override Task Art() => Boards("socketLook");
    protected override void Fill()
    {
        var (table, upgrades) = (Tables.Items, Tables.GemstoneUpgrades);
        var ids = upgrades.ItemIds.OrderBy(i => i).Where(i => (upgrades.Find(i).Mask & 4) != 0 && !upgrades.IsLastTier(upgrades.Find(i)) && table.Get(i) != null).Take(9).ToArray();
        foreach (int id in new[] { 112, 119, 120 }.SelectMany(k => Enumerable.Range(k * 100000, 100000).Where(i => table.Get(i) is { IsEquip: true, HasSkinType: false } d && d.SkinType != 99
            && ItemSocketScroll.CanUseSocket(Item.Create(table, i, 4), Model.IsFeatureEnabled)).Take(3)))
            foreach (var (open, filled) in new[] { (1, 1), (1, 0), (1, 0), (3, 3), (0, 0) })
            {
                var item = Make(id, 1 + Bag.Count, 4);
                item.Record.Socket = new ItemSocket { MaxSlot = 3 };
                item.Record.Transfer = new ItemTransfer { SocketTransferEnabled = true };
                for (int i = 0; i < open; i++) item.Record.Socket.Gems.Add(i < filled ? new SocketGem { GemId = ids[i % ids.Length] } : null);
                Bag.Add(item);
            }
        foreach (int id in ids.Concat(ids)) gems.Add(Make(id, 2001 + gems.Count, 4));
    }

    protected override void Show() => Show(null);
    void Show(ItemSocketSystemDialogController old)
    {
        int gemCategory = Model.IsFeatureEnabled(46) ? 6 : 7;
        var c = new ItemSocketSystemDialogController
        {
            Send = _ => true, InventoryItems = cat => cat == 0 ? Bag : cat == gemCategory ? gems : new List<Item>(),
            FindItem = uid => Bag.Concat(gems).FirstOrDefault(i => i.Uid == uid), InInventory = uid => Bag.Concat(gems).Any(i => i.Uid == uid),
            CountByTag = _ => 2500, Meso = () => 100_000_000, ShowBox = _ => { },
        };
        if (old != null) c.TakeOver(old); else c.SelectTab(0);
        Shown = c;
        Call("ShowItemSocketSystem", c, (Action<ItemSocketSystemDialogController>)Show);
    }
}

public sealed class HeldStoreBehaviour : HeldBagBehaviour
{
    static readonly int[] Kinds = { 11400003, 20000004, 15000001, 11300009, 20000013, 11500006, 30000001, 15300005, 11700027, 13000003, 11600002, 15500003 };
    protected override string MovieField => "storeMovie";
    protected override string[] Fields => new[] { "search" };
    protected override void Show()
    {
        var book = new StorageBook { MaxExtended = () => Tables.StoreExpandMaxSlotCount, MaxStackOf = _ => 1000 };
        book.Apply(new StorageMessage.Begin(0, 0));
        book.Apply(new StorageMessage.Currency(1234567));
        book.Extend(60);
        for (int i = 0; i < 40; i++)
            if (Tables.Items.Get(Kinds[i % Kinds.Length]) != null && i < book.SlotCount)
                book.Apply(new StorageMessage.Add(0, new EquipItem { Id = Kinds[i % Kinds.Length], Uid = 5001 + i, InventorySlot = (short)i, Amount = 1, Rarity = 1 + i % 5 }));
        var c = new StoreDialogController { Book = book, InventoryBag = () => null, ShowData = _ => { }, ShowBox = (_, _) => { } };
        c.Sender = new StorageSender(book)
        {
            Send = Sent, Notify = _ => { }, InventoryMeso = () => 5000, CanMove = _ => true, FindInventoryItem = _ => null,
            DepositMax = () => Tables.StoreDepositMax, WithdrawMax = () => Tables.StoreWithdrawMax,
        };
        Shown = c;
        typeof(HudScene).GetMethod("ShowStoreWindow", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, new[] { typeof(StoreDialogController) })!
            .Invoke(Hud, new object[] { c });
    }
}

public sealed class HeldRewardBehaviour : HeldBagBehaviour
{
    protected override string MovieField => "selectItemBoxMovie";
    protected override object Controller => Field<object>("selectItemBox");
    protected override void Fill()
    {
        int box = Tables.Items.Ids().FirstOrDefault(i => Tables.Items.Get(i) is { FunctionName: "SelectItemBox" } d
            && SelectItemBoxController.BoxRewards(Tables, d.SelectItemBoxDropBoxId, 0, 2).Count is >= 20 and < 60);
        if (box == 0) throw new InvalidOperationException("the data has no box with a long list");
        Bag.Add(Make(box, 1, 1));
    }

    protected override void Show() => Call("OpenSelectItemBox", Bag[0]);
}

public sealed class HeldBlackMarketBehaviour : HeldBehaviour
{
    MarketFixture market;
    protected override string MovieField => "blackMarketMovie";
    protected override object Controller => Field<object>("blackMarket");
    protected override string[] Fields => new[] { "field" };
    protected override void Fill() => Model.Player.Mesos = 5_000_000_000;
    protected override void Show()
    {
        market = new MarketFixture(Tables.Items, 24, 5);
        Call("UseOfflineMarket", market.Book, market.Mesos);
        Call("OpenBlackMarket");
        market.Answer();
    }
    public override async Task Settle()
    {
        await Driver.Frames(2);
        market.Answer();
    }
}

public sealed class HeldGuildBehaviour : HeldBehaviour
{
    protected override string MovieField => "guildMovie";
    protected override object Controller => Field<object>("guild");
    protected override string[] Fields => new[] { "search", "field" };
    protected override void Show()
    {
        GuildFixture.Fill((GuildBook)Call("GuildState"), Model.Player.Name, true, -1, true);
        Call("OpenGuild");
        var guild = Field<GuildDialogController>("guild");
        guild.PlayerCharId = () => 12;
        guild.ShowBox = _ => { };
    }
}

public sealed class HeldGuildHouseBehaviour : HeldBehaviour
{
    protected override string MovieField => "guildHouseUpgradeMovie";
    protected override object Controller => Field<object>("guildHouseUpgrade");
    protected override object Native => (Dialog?.PadWindow as GuildHouseWindowHost)?.Window;
    protected override void Show()
    {
        GuildFixture.Fill((GuildBook)Call("GuildState"), Model.Player.Name, true, -1, true);
        Call("ToggleGuildHouseUpgrade");
    }
}

public sealed class HeldPartySearchBehaviour : HeldBehaviour
{
    protected override string MovieField => "partySearchMovie";
    protected override object Controller => Field<object>("partySearch");
    protected override string[] Fields => new[] { "search" };
    protected override void Show()
    {
        Set("partyBook", new PartyBook());      // a book that has a page takes the same one as its second
        Call("OpenPartySearch");
        Later(() => Call("OpenPartySearchShot"));       // the answer comes once there is a window that shows it
    }
}

public sealed class HeldPartyRegisterBehaviour : HeldBehaviour
{
    protected override string MovieField => "partySearchRegisterMovie";
    protected override object Controller => Field<object>("partySearchRegister");
    protected override string[] Fields => new[] { "title" };
    protected override void Fill() => Set("partyBook", new PartyBook());
    protected override void Show() => Call("OpenPartySearchRegister");
}

public sealed class HeldMailSendBehaviour : HeldBehaviour
{
    protected override string MovieField => "mailSendMovie";
    protected override object Controller => Field<object>("mailSend");
    protected override string[] Fields => new[] { "receiver", "title", "content" };
    protected override void Show() => Call("OpenMailSend", new MailInfo
    {
        Kind = 1, Id = 1, Sender = "Mapler", Title = "Hello", Content = string.Join("\n", Enumerable.Range(1, 40).Select(i => "Line " + i)), SentTime = 1_700_000_000,
    });
}

public sealed class HeldQuestPostBehaviour : HeldBehaviour
{
    protected override string MovieField => "questPostBoxMovie";
    protected override object Controller => Field<object>("questPostBox");
    protected override void Show()
    {
        Call("ToggleQuestPostBox");
        var c = Field<QuestPostBoxDialogController>("questPostBox");
        c.PostboxQuests = () => [.. Enumerable.Range(1, 24)];
        c.QuestType = static q => (q % 3) switch { 0 => 0, 1 => 2, _ => 11 };
        c.QuestTitle = static q => "The quest with the number " + q;
        c.QuestLevel = static q => q * 7;
        Later(c.RefreshQuestList);
    }
}

public sealed class HeldSystemMenuBehaviour : HeldBehaviour
{
    protected override string MovieField => "systemMenuMovie";
    protected override object Controller => Field<object>("systemMenu");
    protected override void Show()
    {
        Call("OpenSystemMenu");
        SystemMenuDriver.Fill(Field<SystemMenuController>("systemMenu"), new List<string>(), 14);
    }
}
