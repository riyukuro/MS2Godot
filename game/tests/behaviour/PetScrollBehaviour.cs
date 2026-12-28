using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The windows of two cards that are used on a pet, the training and the extraction. The pet is put in by the controller, as a
/// click in the bag does it ("server puts 2").</summary>
public abstract class PetScrollBehaviour : PlacedBehaviour
{
    protected const long Scroll = 9001, First = 9100;
    protected readonly Dictionary<long, Item> Bag = new();
    object stage;
    protected ScrollDialogController C;

    protected abstract string StageField { get; }
    protected abstract string Function { get; }
    protected abstract bool Takes(PetData pet);
    protected abstract void Put(long uid);
    protected abstract void Show(ItemScrollController.Held held);

    public override MovieDialog Dialog => stage?.GetType().GetField("Movie")!.GetValue(stage) as MovieDialog;
    public override IEnumerable<object> Askers => new object[] { C };
    public override ICollection<string> Ignored => new[] { "Unloaded", "InventoryButtons" };
    protected override Type Spots => typeof(ItemScrollPart);

    ScrollWindow Window => Dialog?.View?.Native is { } v ? v.GetType().GetField("win", Private)!.GetValue(v) as ScrollWindow : null;
    float high = 400, wide = 400;
    public override Rect2 Area => new(0, 0, wide, high);

    protected override IEnumerable<(string Name, int Index, Rect2 Box)> Shown()
    {
        if (Window is not { } w) yield break;
        (wide, high) = ((float)w.Plan.Width, (float)w.Plan.Height);
        foreach (var part in new[] { ItemScrollPart.Close, ItemScrollPart.Submit, ItemScrollPart.Slot })
            if (w.BoxOf(new ScrollHit(part)) is { Width: > 0 } b)
                yield return (part.ToString().ToLowerInvariant(), 0, new((float)b.X, (float)b.Y, (float)b.Width, (float)b.Height));
        yield return ("title", 0, new(0, 0, wide, (float)ScrollPlan.BarHeight));
    }

    // sparks fly around the end of what is filled of the bar
    protected override IEnumerable<Rect2> Holders() => Shown().Where(p => p.Name == "slot").Select(p => p.Box)
        .Concat(Window?.Board?.Gauge is { } bar ? new[] { new Rect2(46 + 325 * (float)bar.Share, 318, 12, 16) } : Array.Empty<Rect2>());

    public override async Task Prepare()
    {
        await base.Prepare();
        stage = typeof(HudScene).GetField(StageField, Private)!.GetValue(Hud);
        var items = Tables.Items;
        // one version may have no such card: another scroll stands in for it
        var card = Of(Function) ?? Of("ItemExtraction");
        Add(Scroll, card, card.Rank);
        int n = 0;
        foreach (int id in items.Ids())
        {
            if (n == 6) break;
            if (string.IsNullOrEmpty(Tables.ItemName(id)) || items.Get(id) is not { IsPetItem: true } d || Tables.Pets.Find((uint)d.PetId) is not { } pet || !Takes(pet)) continue;
            var item = Add(First + n, d, 4);
            (item.Record.PetLevel, item.Record.PetExp) = (1 + n++, 3);
        }
        ItemData Of(string name) => items.Ids().Select(items.Get).FirstOrDefault(d => d?.FunctionName == name && !string.IsNullOrEmpty(Tables.ItemName(d.Id)));
    }

    Item Add(long uid, ItemData d, int rarity)
    {
        var item = Item.Create(Tables.Items, d.Id, 1);
        (item.Uid, item.Rarity) = (uid, rarity);
        item.Record = new EquipItem { Id = d.Id, Uid = uid, Rarity = rarity, Amount = 9, Options = new ItemOptions() };
        return Bag[uid] = item;
    }

    public override void Fresh() { }
    public override void Open() => Show(new ItemScrollController.Held(Scroll));
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }
    public override void Server(string what)
    {
        if (what.Split(' ') is ["puts", var n]) Put(First + int.Parse(n));
        else base.Server(what);
    }

    public override string[] Script => new[]
    {
        "over close; over slot; over submit; out; click submit; click slot; right slot; reopen; key Escape",
        "server puts 0; over slot; over submit; out; server puts 1; right slot; server puts 2; double slot; out",
        "server puts 0; drag slot -> outside; server puts 1; press submit; out; release; press close; out; release; click close; reopen",
        "pull title by 60,40; pull title by -900,0; server puts 3; pull title by 0,900; out",
    };

    public override string Wander(Random r) => r.Next(7) switch
    {
        0 or 1 => "server puts " + r.Next(6),
        2 => Pick(r, "click", "right", "double") + " slot",
        3 => "over " + Pick(r, "slot", "submit", "close"),
        4 => "out",
        5 => Pick(r, "press submit", "release"),
        _ => Pick(r, "reopen", "click title"),
    };
}

public sealed class PetTrainingBehaviour : PetScrollBehaviour
{
    protected override string StageField => "petTrainingStage";
    protected override string Function => "PetTraining";
    protected override bool Takes(PetData pet) => pet.Type == 1;
    protected override void Put(long uid) => ((ItemPetTrainingDialogController)C).DropPet(uid);

    protected override void Show(ItemScrollController.Held held)
    {
        var c = new ItemPetTrainingDialogController
        {
            TakeOver = held, Find = uid => Bag.GetValueOrDefault(uid), BagItems = () => Bag.Values, Text = key => Tables.Common(key) ?? key,
        };
        c.SetOwner(held.Scroll);
        Call("ShowPetTraining", C = c, (Action<ItemScrollController.Held>)Show);
    }
}

public sealed class PetExtractionBehaviour : PetScrollBehaviour
{
    protected override string StageField => "petExtractionStage";
    protected override string Function => "PetExtraction";
    protected override bool Takes(PetData pet) => pet.EnablePetExtraction;
    protected override void Put(long uid) => ((PetExtractionScrollDialogController)C).DropPet(uid);

    protected override void Show(ItemScrollController.Held held)
    {
        var c = new PetExtractionScrollDialogController
        {
            TakeOver = held, Find = uid => Bag.GetValueOrDefault(uid), BagItems = () => Bag.Values, Text = key => Tables.Common(key) ?? key,
            ItemName = item => ItemTooltip.FormatName(Tables, item),
        };
        c.SetScrollUid(held.Scroll);
        Call("ShowPetExtraction", C = c, (Action<ItemScrollController.Held>)Show);
    }
}
