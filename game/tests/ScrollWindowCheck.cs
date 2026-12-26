using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Quest;
using Ms2.Ui;
using Ms2.Ui.Accessibility;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Display check (res://tests/scroll_window.tscn, phone_scroll.tscn; args after `--`: --size WxH, --window-ui=classic|native, --shot-dir DIR, --phone, --text N,
/// --scale N, --steps FILE): the windows scrolls open, of a HudScene without a session; the server's answers are steps. The same steps run
/// in either look, each leaving a shot. Quits with 0 when every step holds.
/// </summary>
public partial class ScrollWindowCheck : Node
{
    public override void _Ready() => WorkWindowDriver.Start(this, new ScrollWindowDriver());
}

public partial class ScrollWindowDriver : WorkWindowDriver
{
    const long First = 5001, Scroll = 4001;
    readonly Dictionary<long, Item> bag = new();
    ScrollDialogController window;
    object stage;
    int sent;
    bool? own;

    protected override string What => "scroll window";
    protected override MovieDialog Movie => stage?.GetType().GetField("Movie")!.GetValue(stage) as MovieDialog;
    protected override object Shown => window;
    Ms2Godot.Ui.Native.PhoneScrollCanvas Phone => Movie?.View?.Native as Ms2Godot.Ui.Native.PhoneScrollCanvas;
    protected override PhoneUpgradeWindow Page => Phone?.Window;
    private protected override PhoneSet PageSet => Phone?.Set;

    /// <summary>Each kind and how many requests its button sends at once; the others ask first.</summary>
    static readonly (string Name, int Sends)[] All =
        [("takeback", 1), ("repack", 1), ("socket", 1), ("extract", 0), ("pets", 0), ("training", 0), ("enchant2", 1), ("exchange3", 1), ("trading", 1), ("remake", 1), ("remakepet", 1)];

    /// <summary>What is measured of a window: all of a phone's page, and where the word on the button of the take-back window stands.</summary>
    string Seen(string name) => OnPhone ? "measure" : name == "takeback" ? "label 39" : "wait 0";

    protected override string[] Steps =>
    [
        .. All.SelectMany(k => new[]
        {
            "open " + k.Name, "wait 0.6", "away", Seen(k.Name), $"shot {k.Name}0", "put 0", "wait 0.6", Seen(k.Name), $"shot {k.Name}1", k.Name == "takeback" && !OnPhone ? "icons takeback 1" : "wait 0", k.Name is "enchant2" or "exchange3" or "remake" ? "cost rest" : "wait 0",
            OnPhone ? "taptwice materials use" : "press", "wait 0.3", "sent " + (k.Name == "training" && !OnPhone && Settings.OriginalInventory ? 1 : k.Sends), $"shot {k.Name}2", "close", "wait 0.5",
        }),
        // the training's box is answered by its controller, as the box's yes does it
        "open training", "put 0", "wait 0.6", "train", "wait 0.6", "shot training3", "sent 1", "trained", "wait 1.6", "away", OnPhone ? "measure" : "wait 0", "shot training4", OnPhone ? "tap materials use" : "press", "wait 0.6", "gone",
        // another look goes on with the roll that is out and with the choice
        "open remake", "put 0", "wait 0.6", OnPhone ? "tap materials use" : "press", "windows other", "answer 2", "wait 0.6", "shot other", "windows own", "wait 0.6", "away",
        OnPhone ? "measure" : "wait 0", "shot own", "sent 1",
        .. OnPhone ? new[] { "close", "wait 0.5", "bag", "wait 1", "bagpage", "open enchant2", "wait 0.6", "bagpage", "shot overbag", "close", "wait 0.5", "bagpage", "shot bag" }
            // a scroll for every type: the window is as much higher as its list, and the button is reached there
            : ["close", "wait 0.5", "types 25", "open enchant2", "wait 0.6", "away", "grown", "shot long0", "put 0", "wait 0.6", "grown", "shot long1", "press", "wait 0.3", "sent 1", "close", "types 0"],
    ];

    Item Add(long uid, int id, int rarity)
    {
        var item = Item.Create(Tables.Items, id, 1);
        (item.Uid, item.Rarity) = (uid, rarity);
        item.Record = new EquipItem { Id = id, Uid = uid, Rarity = rarity, Options = new ItemOptions() };
        return bag[uid] = item;
    }

    void Sent(IOutPacket p)
    {
        sent++;
        Asked.Add("sent " + p);
    }

    void Show(object c, string method, object held)
    {
        typeof(HudScene).GetMethod(method, Private)!.Invoke(Hud, new[] { c, held });
        window = (ScrollDialogController)c;
    }

    void OpenTakeBack(ItemMergeRevertDialogController.Held held)
    {
        var c = new ItemMergeRevertDialogController
        {
            TakeOver = held, Send = Sent, Find = uid => bag.GetValueOrDefault(uid), BagItems = () => bag.Values,
            Notice = t => Asked.Add($"notice \"{t}\""), DoneNotice = t => Asked.Add($"done \"{t}\""), Text = key => Tables.Common(key) ?? key,
            ItemName = item => ItemTooltip.FormatName(Tables, item), ModelOf = Tables.ItemModels.Get,
        };
        stage = typeof(HudScene).GetField("itemRevertStage", Private)!.GetValue(Hud);
        Show(c, "ShowItemRevert", (Action<ItemMergeRevertDialogController.Held>)OpenTakeBack);
    }

    void FillTakeBack()
    {
        // the data has none of these scrolls: one that has another use takes theirs
        var scroll = Tables.Items.Ids().Select(Tables.Items.Get).FirstOrDefault(d => d?.FunctionName == "ItemMergeRevert" && d.FunctionArgInt(0, 0) != 0);
        GD.Print($"   the data has {(scroll == null ? "no" : "a")} scroll for this");
        int kind = scroll?.FunctionArgInt(0, 0) ?? 1;
        if (scroll == null)
        {
            scroll = Tables.Items.Ids().Select(Tables.Items.Get).First(d => d?.FunctionName == "ItemExtraction");
            scroll.FunctionArgs.Clear();
            scroll.FunctionArgs.Add("1");
        }
        Add(Scroll, scroll.Id, 4);
        int n = 0;
        foreach (int id in Tables.Items.Ids())
        {
            if (n == 24) break;
            if (string.IsNullOrEmpty(Tables.ItemName(id)) || Tables.Items.Get(id) is not { Fusionable: not 0 } d || d.MergeRevertKind(Tables.ItemModels.Get) != kind) continue;
            var item = Add(First + n, id, bag[Scroll].Rarity);
            item.Record.Options.Stat[ItemOptionReader.Merge][4] = 12 + n++;
        }
        GD.Print($"   scroll {scroll.Id} of rarity {bag[Scroll].Rarity} for {n} items");
    }

    // ---- the scrolls that are used on one item

    ItemData ScrollFor(string function, Func<ItemData, bool> has) => Tables.Items.Ids().Select(Tables.Items.Get)
        .FirstOrDefault(d => d?.FunctionName == function && has(d) && !string.IsNullOrEmpty(Tables.ItemName(d.Id)));

    int MostTypes(string function, Func<ItemData, uint[]> of) => Tables.Items.Ids().Select(Tables.Items.Get)
        .Where(d => d?.FunctionName == function && !string.IsNullOrEmpty(Tables.ItemName(d.Id))).Max(d => of(d)?.Length ?? 0);

    /// <summary>The scroll and up to <paramref name="most"/> items it takes.</summary>
    void Fill(ItemData scroll, int rarity, Func<ItemData, bool> kind, Func<Item, bool> made, int most = 24)
    {
        Check(scroll != null, "the data has a scroll for this");
        Add(Scroll, scroll.Id, scroll.Rank).Record.Amount = 9;
        int n = 0;
        foreach (int id in Tables.Items.Ids())
        {
            if (n == most) break;
            if (string.IsNullOrEmpty(Tables.ItemName(id)) || Tables.Items.Get(id) is not { } d || !kind(d)) continue;
            var item = Add(First + n, id, rarity);
            if (made(item)) n++; else bag.Remove(First + n);
        }
        GD.Print($"   scroll {scroll.Id} for {n} items of rarity {rarity}");
    }

    void Store(Item item) { if (item != null) bag[item.Uid] = item; }
    Item Bag(long uid) => bag.GetValueOrDefault(uid);
    void Said(string text) => Asked.Add($"notice \"{text}\"");
    void Use(string field) => stage = typeof(HudScene).GetField(field, Private)!.GetValue(Hud);

    void FillRepack()
    {
        ItemRepackingScrollData RowOf(ItemData d) => Tables.RepackingScroll(d.FunctionArgInt(0, 0));
        var scroll = ScrollFor("ItemRePackingScroll", d => RowOf(d) is { Pet: false });
        var row = scroll == null ? null : RowOf(scroll);
        Fill(scroll, row == null ? 4 : (int)row.Ranks[^1], static _ => true, item =>
        {
            item.Record.Enchant.HistoryEnabled = true;
            return ItemRepackingScroll.Check(item, row, Field<UiModel>("hudModel").IsFeatureEnabled, 0) == ItemRepackingScroll.Ok;
        });
    }

    void OpenRepack(ItemScrollController.Held held)
    {
        var c = new ItemRepackingScrollDialogController
        {
            TakeOver = held, ScrollUid = held.Scroll, Send = Sent, FindItem = Bag, BagItems = () => bag.Values, CountItem = _ => 999, ServerTime = () => 0, Store = Store,
        };
        c.NoticeText += Said;
        Use("itemRepackingScrollStage");
        Show(c, "ShowItemRepackingScroll", (Action<ItemScrollController.Held>)OpenRepack);
    }

    void FillSocket()
    {
        ItemSocketScrollData RowOf(ItemData d) => Tables.SocketScroll(d.FunctionArgInt(0, 0));
        int most = types == 0 ? 0 : MostTypes("ItemSocketScroll", d => RowOf(d)?.Slots);
        var scroll = ScrollFor("ItemSocketScroll", d => RowOf(d) is { } r && r.Slots.Length >= most);
        var row = scroll == null ? null : RowOf(scroll);
        Fill(scroll, row == null ? 4 : (int)row.Ranks[^1], static d => true, item =>
        {
            item.Record.Socket.MaxSlot = 3;
            return ItemSocketScroll.Check(item, row, Field<UiModel>("hudModel").IsFeatureEnabled) == ItemSocketScroll.Ok;
        });
    }

    void OpenSocket(ItemScrollController.Held held)
    {
        var c = new ItemSocketScrollDialogController
        {
            TakeOver = held, ScrollUid = held.Scroll, Count = 3, Prob = 100, Send = Sent, FindItem = Bag, BagItems = () => bag.Values, Store = Store,
        };
        c.NoticeText += Said;
        Use("itemSocketScrollStage");
        Show(c, "ShowItemSocketScroll", (Action<ItemScrollController.Held>)OpenSocket);
    }

    void FillExtract() => Fill(ScrollFor("ItemExtraction", static _ => true), 4, d => Tables.Extraction.ScrollCount(d.Id) != null, static item => (item.Record.GlamorForges = 3) > 0);

    void OpenExtract(ItemScrollController.Held held)
    {
        var c = new ItemExtractionScrollDialogController { TakeOver = held, Send = Sent, FindItem = Bag, BagItems = () => bag.Values, Store = Store };
        c.SetScrollUid(held.Scroll);
        c.NoticeText += (text, _) => Said(text);
        Use("itemExtractionScrollStage");
        Show(c, "ShowItemExtractionScroll", (Action<ItemScrollController.Held>)OpenExtract);
    }

    void FillPets() => Fill(ScrollFor("PetExtraction", static _ => true) ?? ScrollFor("ItemExtraction", static _ => true), 4,
        d => d.IsPetItem && Tables.Pets.Find((uint)d.PetId) is { EnablePetExtraction: true }, static _ => true);

    void OpenPets(ItemScrollController.Held held)
    {
        var c = new PetExtractionScrollDialogController
        {
            TakeOver = held, UseItem = (uid, arg) => { sent++; Asked.Add($"use {uid} {arg}"); }, Find = Bag, BagItems = () => bag.Values, Notice = Said,
            Text = key => Tables.Common(key) ?? key, ItemName = item => ItemTooltip.FormatName(Tables, item),
        };
        c.SetScrollUid(held.Scroll);
        Use("petExtractionStage");
        Show(c, "ShowPetExtraction", (Action<ItemScrollController.Held>)OpenPets);
    }

    void FillTraining()
    {
        Fill(ScrollFor("PetTraining", static d => d.FunctionXmlInt("offsetExp") != 0), 4, d => d.IsPetItem && Tables.Pets.Find((uint)d.PetId) is { Type: 1 }, static _ => true);
        foreach (var item in bag.Values) if (item.Uid != Scroll) (item.Record.PetLevel, item.Record.PetExp) = (1 + (int)(item.Uid - First) % 5, 3);
    }

    void OpenTraining(ItemScrollController.Held held)
    {
        var c = new ItemPetTrainingDialogController
        {
            TakeOver = held, UseItem = (uid, arg) => { sent++; Asked.Add($"use {uid} {arg}"); }, Find = Bag, BagItems = () => bag.Values, Notice = Said, Text = key => Tables.Common(key) ?? key,
        };
        c.SetOwner(held.Scroll);
        Use("petTrainingStage");
        Show(c, "ShowPetTraining", (Action<ItemScrollController.Held>)OpenTraining);
    }

    // ---- the enchant scroll: the server says what it is, and what it makes of an item

    EnchantScrollBook book;
    EnchantScrollResults results;

    void FillEnchant()
    {
        Fill(ScrollFor("EnchantScroll", static _ => true), 4, static d => d.Type == 1 && d.LevelLimit is >= 50 and <= 70 && d.Subtype is 13 or 14 or 20 or 32, static item =>
        {
            item.Record.Enchant.Level = 3;
            item.Record.Options.Stat[ItemOptionReader.Constant][0x1b] = 1000;
            item.Record.Options.Stat[ItemOptionReader.Constant][0x1c] = 1200;
            return true;
        });
        book = new EnchantScrollBook { Find = uid => Bag(uid)?.Record, Send = p => { Sent(p); if (p is EnchantScrollPutRequest put) Previews(put.ItemUid); } };
        results = new EnchantScrollResults(book) { Model = Field<UiModel>("hudModel"), FindItem = Bag, Window = () => window as EnchantScrollDialogController };
        results.NoticeText += Said;
    }

    async void Previews(long uid)
    {
        await Frames(6);
        sent--;
        var low = new[] { new EnchantScrollRow(0x1b, 120, 0), new EnchantScrollRow(0x1c, 120, 0) };
        book.Apply(new EnchantScrollMessage.Preview(uid, book.Type, true, book.Type != 5, low, [new(0x1b, 456, 0), new(0x1c, 456, 0)]));
    }

    /// <summary>How many item types the scroll names, 0 for the usual one; a socket or remake scroll is then the one that names the most.</summary>
    int types;
    static readonly int[] AllTypes = [12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 30, 31, 32, 33, 34, 40, 41, 50, 51, 52, 53, 54, 55, 56];

    void OpenEnchant(int type)
    {
        book.OpenRequested += () => OpenEnchant(new ItemScrollController.Held(Scroll));
        book.Apply(new EnchantScrollMessage.Open(Scroll, type, type == 2, type == 5 ? 3 : 10, type == 1 ? 30u : 100u, 50, 70, types > 0 ? AllTypes[..Math.Min(types, AllTypes.Length)] : [13, 14, 20, 32], [3, 4], 6, 11));
    }

    void OpenEnchant(ItemScrollController.Held held)
    {
        var c = new EnchantScrollDialogController { TakeOver = held, Book = book, FindItem = Bag, BagItems = () => bag.Values };
        Use("enchantScrollStage");
        Show(c, "ShowEnchantScroll", (Action<ItemScrollController.Held>)OpenEnchant);
    }

    // ---- exchange, trading and upgrade: the kind and how many materials its row takes

    readonly Dictionary<int, int> counts = new();
    ItemExchangeScrollDialogController exchange;

    void FillExchange(int type, int needs)
    {
        ItemExchangeScrollData RowOf(ItemData d) => Tables.ExchangeScroll(d.FunctionArgInt(0, 0));
        var scroll = ScrollFor("ItemExchangeScroll", d => RowOf(d) is { } r && r.Type == type && (needs < 0 || r.Require.Count == needs) && Tables.Items.Get(r.Exchange.Id) != null)
            ?? ScrollFor("ItemExchangeScroll", d => RowOf(d)?.Type == type);
        Check(scroll != null, "the data has a scroll for this");
        var row = RowOf(scroll);
        Add(Scroll, scroll.Id, scroll.Rank).Record.Amount = 9;
        counts.Clear();
        counts[row.Receipe.Id] = 123 * Math.Max(1, row.Receipe.Count);
        foreach (var need in row.Require) counts[need.Tag != 0 ? need.Tag : need.ItemId] = 40 * need.Count;
        if (type == ItemExchangeScroll.TypeUpgrade)
            for (int i = 0; i < 6; i++)
            {
                var item = Add(First + i, row.RequireEquip.Id, row.RequireEquip.Rank);
                item.Record.Enchant.Level = i;
                item.EnchantLevel = (byte)i;
            }
        GD.Print($"   scroll {scroll.Id}, row {row.Id} of type {type} with {row.Require.Count} materials and {row.Meso} mesos");
    }

    async void Targets(long scroll, long uid)
    {
        await Frames(6);
        sent--;
        if (exchange?.Row is not { } row) return;              // closed before the answer
        var needs = row.Require.Count > 0 ? row.Require : [new(30000576, 3, 0), new(40100001, 200, 0)];
        exchange.OnPacket(new ItemExchangePacket(0) { ScrollUid = scroll, TargetUid = uid, Ingredients = [.. needs.Select(static i => new ExchangeIngredient(i.ItemId, i.Tag, i.Count))] });
    }

    void OpenExchange(ItemScrollController.Held held)
    {
        var c = exchange = new ItemExchangeScrollDialogController
        {
            TakeOver = held, ScrollUid = held.Scroll, FindItem = Bag, BagItems = () => bag.Values, Rows = Tables.ExchangeScroll, CountById = id => counts.GetValueOrDefault(id), CountByTag = tag => counts.GetValueOrDefault(tag),
            Money = () => 123_456_789, SaleRate = _ => 1250,
            Send = p => { Sent(p); if (p is ItemExchangeTargetRequest t) Targets(t.ScrollUid, t.ItemUid); },
        };
        c.NoticeText += Said;
        Use("itemExchangeScrollStage");
        Show(c, "ShowItemExchangeScroll", (Action<ItemScrollController.Held>)OpenExchange);
    }

    // ---- the attributes rolled anew: the server's answers are steps

    ItemRemakeScrollDialogController remake;
    int keepers;

    void FillRemake(bool pet, bool main)
    {
        ItemRemakeScrollData RowOf(ItemData d) => Tables.RemakeScroll(d.FunctionArgInt(0, 0));
        int most = types == 0 || pet ? 0 : MostTypes("ItemRemakeScroll", d => RowOf(d) is { Items.Length: 0 } r ? r.Slots : null);
        var scroll = ScrollFor("ItemRemakeScroll", d => RowOf(d) is { } r && r.Slots.Length >= most && r.PetKind != 0 == pet && r.Items.Length == 0 && (pet || r.Slots.Contains(main ? 0x20u : 0xdu) && r.LockOption != 0 && r.LevelMin <= 60 && (r.LevelMax == 0 || r.LevelMax >= 50)))
            ?? ScrollFor("ItemRemakeScroll", d => RowOf(d) is { } r && r.Slots.Length >= most && r.PetKind != 0 == pet && (!main || r.Slots.Contains(0x20u)));
        var row = scroll == null ? null : RowOf(scroll);
        foreach (int feature in new[] { 0x86, 0x87, 0x88, 0x89, 0x8a, 0x8b, 0x9b }) Field<UiModel>("hudModel").Features.Add(feature);
        keepers = 1;
        Fill(scroll, row == null ? 4 : (int)row.Ranks[^1], static d => d.IsPetItem || d.Type == 1, item =>
        {
            if (pet || main)
                for (int stat = 0; stat < 60 && item.Record.Options.Stat[2].Count < (main ? 3 : 4); stat++)
                {
                    if (Tables.ItemOptions.RandomHas(item.Data, item.Rarity, stat, 0) == true) item.Record.Options.Stat[2][stat] = 10 + stat;
                    if (Tables.ItemOptions.RandomHas(item.Data, item.Rarity, -1, stat) == true) item.Record.Options.Special[2][stat] = 50;
                }
            else foreach (int stat in new[] { 4, 16, 1 }) item.Record.Options.Stat[2][stat] = 10 + stat;
            if (main) item.Record.Options.Stat[0][0x1b] = item.Record.Options.Stat[0][0x1c] = 1000;
            return ItemRemakeScroll.Check(item, row, Tables.ItemOptions) == ItemRemakeScroll.Ok;
        });
        if (pet && ScrollFor(ItemRemakeScrollDialogController.LockPetFunction, static _ => true) is { } keeper) Add(First + 50, keeper.Id, keeper.Rank);
    }

    void OpenRemake(ItemScrollController.Held held)
    {
        var c = remake = new ItemRemakeScrollDialogController
        {
            TakeOver = held, ScrollUid = held.Scroll, Send = Sent, FindItem = Bag, BagItems = () => bag.Values, CountByTag = (_, _) => keepers, Store = Store,
        };
        c.NoticeText += Said;
        Use("itemRemakeScrollStage");
        Show(c, "ShowItemRemakeScroll", (Action<ItemScrollController.Held>)OpenRemake);
    }

    /// <summary>The server's answer to what is out: 2 a new roll, 3 it is taken, 4 refused.</summary>
    void Answer(int type)
    {
        var item = remake.Target;
        remake.OnPacket(new ChangeAttributesScrollPacket((byte)type) { Uid = item.Uid, HasBody = true, Code = (byte)(type == 4 ? 0xc : 0) }, held =>
        {
            var e = new EquipItem { Id = held.Id, Uid = held.Uid, Rarity = held.Rarity, Options = new ItemOptions() };
            if (item.Data.IsPetItem || !item.Record.Options.Stat[2].ContainsKey(1)) { foreach (var (stat, _) in held.Options.Stat[2]) e.Options.Stat[2][stat] = 40 + stat; foreach (var (kind, _) in held.Options.Special[2]) e.Options.Special[2][kind] = 70; }
            else foreach (int stat in new[] { 4, 16, 0 }) e.Options.Stat[2][stat] = 20 + stat;
            return e;
        });
    }

    async Task Opened(string kind)
    {
        if (window is { IsClosed: false } before) { before.Close(); await Seconds(0.4); }
        sent = 0;
        bag.Clear();
        (Action fill, Action open) = kind switch
        {
            "takeback" => ((Action)FillTakeBack, (Action)(() => OpenTakeBack(new(Scroll, 0, 0)))),
            "repack" => (FillRepack, () => OpenRepack(new(Scroll))),
            "socket" => (FillSocket, () => OpenSocket(new(Scroll))),
            "extract" => (FillExtract, () => OpenExtract(new(Scroll))),
            "pets" => (FillPets, () => OpenPets(new(Scroll))),
            "training" => (FillTraining, () => OpenTraining(new(Scroll))),
            "enchant1" or "enchant2" or "enchant3" or "enchant5" => (FillEnchant, () => OpenEnchant(kind[^1] - '0')),
            "exchange5" or "exchange3" or "exchange1" or "exchange0" => (() => FillExchange(ItemExchangeScroll.TypeExchange, kind[^1] - '0'), () => OpenExchange(new(Scroll))),
            "trading" => (() => FillExchange(ItemExchangeScroll.TypeTrading, -1), () => OpenExchange(new(Scroll))),
            "remake" or "remakepet" or "remakemain" => (() => FillRemake(kind == "remakepet", kind == "remakemain"), () => OpenRemake(new(Scroll))),
            "upgrade" => (() => FillExchange(ItemExchangeScroll.TypeUpgrade, -1), () => OpenExchange(new(Scroll))),
            _ => throw new ArgumentException("no window " + kind),
        };
        fill();
        var (bytes, watch) = (GC.GetAllocatedBytesForCurrentThread(), Stopwatch.StartNew());
        open();
        double ms = watch.Elapsed.TotalMilliseconds;
        await Frames(2);
        Check(window.Native == null == Settings.OriginalInventory, $"opened {(window.Native == null ? "as the movie" : "natively")}");
        GD.Print(FormattableString.Invariant($"   opened in {ms:0.0} ms, {(GC.GetAllocatedBytesForCurrentThread() - bytes) / 1024} KB, {1 + Movie.View.NodeCount()} nodes"));
        await Seconds(0.4);
        var e = (AsDisplayObject)Movie.Host.Entity;
        GD.Print(FormattableString.Invariant($"   stands at {e.x:0.0} {e.y:0.0}, {e.width:0.0} x {e.height:0.0}"));
    }

    /// <summary>What code has made of the movie's clip: its children with their classes and places.</summary>
    static void Tree(AsDisplayObject o, int depth, int most)
    {
        if (o == null) return;
        string text = o is AsTextField f ? $" \"{f.text}\" color {f.textColor:x}" : "";
        GD.Print(FormattableString.Invariant($"   {new string(' ', 2 * depth)}{o.name} <{o.Class?.Name}> {o.x:0.#},{o.y:0.#} {o.width:0.#}x{o.height:0.#} s{o.scaleX:0.###},{o.scaleY:0.###} a{o.alpha:0.##}{(o.visible ? "" : " hidden")}{text}"));
        if (depth < most && o is AsContainer c) for (int i = 0; i < c.numChildren; i++) Tree(c.getChildAt(i) as AsDisplayObject, depth + 1, most);
    }

    /// <summary>The number in the window's field and the price on its button.</summary>
    string CountShown()
    {
        if (window is ScrollDialogController { Native: { } drawn }) return drawn is ScrollWindowState { Board: { } board } ? $"{board.Count} for {board.Price}" : "";
        var host = Movie.Host;
        string TextIn(object clip) => (host.Child("textField", clip) as AsTextField)?.text;
        return TextIn(host.Child("m_inputCount", host.Child("m_scroll"))) + " for " + TextIn(host.Child("m_ok"));
    }

    /// <summary>A key: a digit, &lt; for the one that takes the last sign back, ! for Enter.</summary>
    async Task Hit(char sign)
    {
        var key = sign switch { '<' => Key.Backspace, '!' => Key.Enter, _ => (Key)sign };
        foreach (bool down in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = char.IsDigit(sign) ? sign : 0, Pressed = down });
            await Frames(2);
        }
    }

    /// <summary>How much further down the button stands than in the window without its texts.</summary>
    double Grown => window.Native is ScrollWindowState { } drawn ? (drawn as ScrollWindow)?.Taller ?? 0
        : Movie.Host.Child(window.Plan.Submit) is AsDisplayObject { } button ? button.y - window.Plan.Button.Y : 0;

    /// <summary>The word on the button, seen on the screen: halfway down the button, and with its middle at <paramref name="middle"/>
    /// across (0: anywhere; larger text is free to move). The original movie has a word that fits its field at 39.</summary>
    async Task Label(int middle)
    {
        const double High = 42, Left = 6, Right = 80, Top = 5, Bottom = 37;   // of the button; its price begins right of that
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        var b = window.Plan.Button;
        Vector2I from = (Vector2I)At(b.X + Left, b.Y + Top), to = (Vector2I)At(b.X + Right, b.Y + Bottom);
        float ground = image.GetPixelv(from).Luminance, darkest = 1;
        for (int y = from.Y; y < to.Y; y++)
            for (int x = from.X; x < to.X; x++) darkest = Math.Min(darkest, image.GetPixel(x, y).Luminance);
        int left = to.X, right = from.X, top = to.Y, bottom = from.Y;
        for (int y = from.Y; y < to.Y; y++)
            for (int x = from.X; x < to.X; x++)
                if (image.GetPixel(x, y).Luminance < (ground + darkest) / 2)
                {
                    (left, right) = (Math.Min(left, x), Math.Max(right, x));
                    (top, bottom) = (Math.Min(top, y), Math.Max(bottom, y));
                }
        double across = Left + (Right - Left) * ((left + right + 1) / 2.0 - from.X) / (to.X - from.X);
        double down = Top + (Bottom - Top) * ((top + bottom + 1) / 2.0 - from.Y) / (to.Y - from.Y);
        GD.Print(FormattableString.Invariant($"the word on the button: {across:0.0} across, {down:0.0} down"));
        if (middle > 0 && Settings.TextSize <= TextSizePolicy.DefaultPercent) Check(Math.Abs(across - middle) < 3, FormattableString.Invariant($"the word on the button stands at {across:0.0}, not at {middle}"));
        Check(Math.Abs(down - High / 2) < 3, FormattableString.Invariant($"the word on the button stands at {down:0.0} of {High} down"));
    }

    protected override async Task<bool> Step(string name, string[] a)
    {
        switch (name)
        {
            case "open": await Opened(a[0]); break;
            case "grown":
                Check(Grown > 30, "the window is higher for its long list");
                Check(At(0, window.Plan.Button.Y + window.Plan.Button.Height * 0.7 + Grown).Y <= GetViewport().GetVisibleRect().Size.Y, "its button is on the stage");
                break;
            case "types": types = Int(a, 0, 0); break;
            case "put": window.Pick(First + Int(a, 0, 0)); break;
            case "press": var b = window.Plan.Button; await Click(b.X + b.Width / 2, b.Y + b.Height / 2 + Grown, Int(a, 0)); break;
            case "over": var o = window.Plan.Button; Move(At(o.X + o.Width / 2, o.Y + o.Height / 2)); break;
            case "slot": var s = window.Plan.Slots[Int(a, 0, 0)].Box; Move(At(s.X + 30, s.Y + 30)); break;
            case "windows":
                bool first = own ??= Settings.OriginalInventory;
                Settings.OriginalInventory = first ^ a[0] == "other";
                typeof(HudScene).GetMethod("ShowNativeParts", Private)!.Invoke(Hud, null);
                await Frames(2);
                Check(window.Native == null == Settings.OriginalInventory, "the window is drawn as it is set");
                break;
            case "train": ((ItemPetTrainingDialogController)window).SendTrainingRequest(); break;
            case "trained": ((ItemPetTrainingDialogController)window).OnTrainingComplete(); break;
            case "gone": Check(window.IsClosed, "the window is closed"); break;
            case "sent": Check(sent == Int(a, 0), $"{sent} requests were sent"); break;
            case "answer": Answer(Int(a, 0)); break;
            case "keepers": keepers = Int(a, 0, 0); break;
            case "change":
                bag[First] = bag[First].Clone();
                bag[First].Record = bag[First].Record.Clone();
                foreach (int stat in bag[First].Record.Options.Stat[2].Keys.ToArray()) bag[First].Record.Options.Stat[2][stat] = 3;
                (window as ItemScrollController)?.BagChanged(); break;
            case "used": bag.Remove(Scroll); (window as ItemScrollController)?.BagChanged(); break;
            case "close": window.Close(); break;
            case "bag": typeof(HudScene).GetMethod("OpenInventory", Private)!.Invoke(Hud, null); break;
            case "bagpage": Check(Field<object>("phoneBag") != null, "the bag keeps the phone's form behind the page"); break;
            case "count": GD.Print("   count " + CountShown()); break;
            case "type": foreach (char ch in a[0]) await Hit(ch); break;
            case "label": await Label(Int(a, 0, 0)); break;
            case "tree": Tree(a.Length > 0 ? (AsDisplayObject)Movie.Host.Child(a[0]) : (AsDisplayObject)Movie.Host.Entity, 0, a.Length > 0 ? 6 : 1); break;
            default: return false;
        }
        return true;
    }
}
