using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The window that rolls an item's attributes anew: one scroll for a roll, what is kept of it, and the choice between the two.</summary>
public partial class ItemScrollWindowTests
{
    internal sealed class Rolling : Rig
    {
        internal ItemRemakeScrollDialogController W;
        internal bool Pet;
        /// <summary>How many items that let an attribute be kept there are.</summary>
        internal int Keepers = 1;
        internal const long Keeper = 50;
        /// <summary>PetRemakeBlock01: attributes of a pet can be kept. PetRemakeBlock02: the window asks for the pet that is in already.</summary>
        internal bool PetsKeep = true, AsksAgain;
        const int One = 1, Two = 2;

        internal override void Fill()
        {
            foreach (int feature in new[] { 0x86, 0x87, 0x88, 0x89, 0x8a, 0x8b }) Model.Features.Add(feature);
            if (PetsKeep) Model.Features.Add(0x9b);
            if (AsksAgain) Model.Features.Add(0x9c);
            var tables = Model.Tables;
            var (id, row) = ItemRemakeScrollDialogTests.FindRow(tables, r => r.PetKind != 0 == Pet && r.Items.Length == 0
                && (Pet || r.Slots.Contains(0xdu) && r.Ranks.Contains(4u) && r.LevelMin <= 50 && (r.LevelMax == 0 || r.LevelMax >= 50)));
            Paper("ItemRemakeScroll", id.ToString());
            Func<Item> fresh = () => Item.Create(tables.Items, ItemRemakeScrollDialogTests.ArmourId, 4);
            if (Pet)
            {
                var kind = tables.Pets.Ids.Select(p => (int)tables.Pets.Find(p).GetItemId()).FirstOrDefault(i =>
                {
                    if (Item.Create(tables.Items, i, (int)row.Ranks[0]) is not { Data.IsPetItem: true } made) return false;
                    Roll(made, made.Record = new EquipItem { Id = i }, 10);
                    return made.Record.Options.Stat[2].Count >= 3 && ItemRemakeScroll.Check(made, row, tables.ItemOptions) == ItemRemakeScroll.Ok;
                });
                if (kind == 0) Assert.Ignore("no pet the scroll can be used on");
                fresh = () => Item.Create(tables.Items, kind, (int)row.Ranks[0]);
                var keeper = new ItemData { Id = 20300002, Type = 3, FunctionName = ItemRemakeScrollDialogController.LockPetFunction };
                keeper.FunctionArgs.Add("2");
                Put(Keeper, Item.Create(keeper, 1));
            }
            else if (tables.Items.Get(ItemRemakeScrollDialogTests.ArmourId) == null) Assert.Ignore("the data has no such item");
            for (int i = One; i <= Two + 1; i++)
            {
                var it = fresh();
                it.Rarity = Pet ? (int)row.Ranks[0] : 4;
                Put(i, it);
                Roll(it, it.Record, 10);
            }
            Spoil(Inv[3]);
        }

        void Roll(Item item, EquipItem e, int by)
        {
            if (Pet) { for (int stat = 0; stat < 60 && e.Options.Stat[2].Count < 4; stat++) if (Model.Tables.ItemOptions.RandomHas(item.Data, item.Rarity, stat, 0) == true) e.Options.Stat[2][stat] = by; }
            else foreach (int stat in new[] { 1, 4, 16 }) e.Options.Stat[2][stat] = by;
        }

        internal override ItemScrollController Make(ItemScrollController.Held held)
        {
            C = W = new ItemRemakeScrollDialogController
            {
                TakeOver = held, ScrollUid = held.Scroll, Send = p => Sent.Add(Hex(p)), FindItem = Inv.GetValueOrDefault, CountByTag = (_, _) => Keepers, Store = i => Inv[i.Uid] = i, ShowData = Shown.Add,
            };
            W.NoticeText += Said.Add;
            return W;
        }

        void Answer(byte type, long uid) => W.OnPacket(new ChangeAttributesScrollPacket(type) { Uid = uid, HasBody = true }, held =>
        {
            var e = new EquipItem { Id = held.Id, Uid = held.Uid, Rarity = held.Rarity };
            Roll(Inv.GetValueOrDefault(uid) ?? Inv[Two], e, 20);
            return e;
        });
        internal override void Done(long uid) => Answer(2, uid);
        internal void Taken(long uid) => Answer(3, uid);
        internal override void Refuse() => W.OnPacket(new ChangeAttributesScrollPacket(4) { Code = 0xc }, null);
        internal override string Request(long uid) => Hex(ChangeAttributesScrollRequest.Remake(Scroll, uid, 0, false));
        internal string Keeps(long beside, params int[] stats) => Hex(ChangeAttributesScrollRequest.Remake(Scroll, 1, beside, false, [.. stats.Select(static s => new RemakeLock(0, (short)s))]));
        internal static readonly string Apply = Hex(ChangeAttributesScrollRequest.Apply(1));
        internal override void Spoil(Item item) { item.Record = item.Record.Clone(); item.Record.Options.Stat[2].Clear(); }

        internal int[] Stats => [.. Inv[1].Record.Options.Stat[2].Keys.Order()];
        internal int[] Kept => [.. Hand.State.Board.Values?.Kept ?? []];
        internal string Old => Hand.State.Board.Choice?.Before;
        internal void Lock(int row)
        {
            if (Hand.Pc != null) Hand.Click(ItemScrollPart.Keep, row); else Hand.Finger.Tap(Hand.Page.Window.Item, "lock " + row);
            Hand.Run(0.5);
        }
        internal void Mark(int set)
        {
            Hand.Run(0.5);
            if (Hand.Pc != null) Hand.Click(ItemScrollPart.Set, set); else Hand.Finger.Tap(Hand.Page.Window.Items, "set " + set);
            Hand.Run(0.5);
        }
        /// <summary>The marked one of the two, where the player sees it.</summary>
        internal int Marked => Hand != null ? Hand.State.Board.Choice.Chosen : Enumerable.Range(0, 2).Single(i =>
            C.Host.Child("__id" + (i + 1) + "_") is { } row && C.Host.Get(row, "selected") is true);
        /// <summary>To the choice between the old attributes and the new ones.</summary>
        internal Rolling ToChoice() { Pick(1); Press(); Done(1); Hand.Run(0.5); return this; }
    }

    static Rolling Rolls(BoardLook look, bool pet = false, int keepers = 1) => (Rolling)new Rolling { Pet = pet, Keepers = keepers }.Start(look);

    /// <summary>Which of the two is marked is the player's word: a change of the look keeps it, the movie's own mark too.</summary>
    [GameData]
    [Test]
    public void AnotherLookKeepsTheMarkedAttributes([ValueSource(nameof(Drawn))] BoardLook look, [Values] BoardLook to, [Values(0, 1)] int set)
    {
        var r = Rolls(look).ToChoice();
        Assert.That(r.Marked, Is.Zero, "the old ones, unless told otherwise");
        if (set == 1) r.Mark(1);
        r.Switch(to);
        Assert.That(r.Marked, Is.EqualTo(set));
        r.Switch(look);
        Assert.That(r.Marked, Is.EqualTo(set));
    }

    /// <summary>On a phone a row has an open lock until it is tapped; then its lock is closed and the row stands out.</summary>
    [GameData]
    [Test]
    public void ARowShowsWhetherItIsLocked([Values(false, true)] bool pet)
    {
        var r = Rolls(BoardLook.Phone, pet);
        r.Pick(1);
        if (pet) r.Pick(Rolling.Keeper);
        r.Hand.Run(0.5);
        (string, uint, PhoneLook) Row(int row)
        {
            var p = r.Hand.Page.Window.Item.List.Parts.Single(p => p.Name == "lock " + row);
            return (p.Icons.Single().Name, p.Icons.Single().Color, p.Look);
        }
        var open = ("unlocked", PhoneKit.Quiet, PhoneLook.Card);
        Assert.That(new[] { Row(0), Row(1), Row(2) }, Is.All.EqualTo(open));
        r.Lock(1);
        Assert.That(new[] { Row(0), Row(1), Row(2) }, Is.EqualTo(new[] { open, ("locked", PhoneKit.Gold, PhoneLook.CardOn), open }));
        r.Lock(1);
        Assert.That(Row(1), Is.EqualTo(open));
    }

    [GameData]
    [Test]
    public void ARollAndItsChoiceAreEachAskedForOnce([ValueSource(nameof(Drawn))] BoardLook look)
    {
        var r = Rolls(look).ToChoice();
        Assert.That((r.W.State, r.Hand.State.Board.Choice.Chosen, r.Hand.Lit, r.Old != r.Hand.State.Board.Choice.After), Is.EqualTo((3, 0, true, true)), "the old ones unless told otherwise");
        r.Done(1);
        r.Mark(1);
        Assert.That(r.Hand.State.Board.Choice.Chosen, Is.EqualTo(1));
        r.Press(); r.Press();
        r.Mark(0);
        r.Hand.Run(30);
        r.Press();
        Assert.That((r.Hand.Lit, r.W.State, r.Hand.State.Board.Choice.Chosen, r.Inv[1].Record.Options.Stat[2][r.Stats[0]]), Is.EqualTo((false, 3, 1, 10)), "nothing of it before the answer");
        Assert.That(r.Sent, Is.EqualTo(new[] { r.Request(1), Rolling.Apply }));
        r.Refuse();
        r.Hand.Run(1);
        Assert.That((r.Hand.Lit, r.W.State, r.Said.Count), Is.EqualTo((true, 3, 1)), "refused: the choice is still there");
        r.Press();
        r.Taken(1); r.Taken(1);
        r.Hand.Run(1);
        Assert.That((r.W.State, r.Inv[1].Record.Options.Stat[2][r.Stats[0]], r.Hand.State.Board.Values != null, r.Hand.Lit), Is.EqualTo((4, 20, true, true)));
        r.Press();
        Assert.That((r.W.State, r.Sent.Count, r.In), Is.EqualTo((2, 3, 1L)), "again takes one more press before it costs anything");
        r.Hand.Run(1);
        r.Press(); r.Press();
        Assert.That(r.Sent, Is.EqualTo(new[] { r.Request(1), Rolling.Apply, Rolling.Apply, r.Request(1) }));
    }

    [GameData]
    [Test]
    public void OnlyTheAnswerToWhatWasAskedCounts([ValueSource(nameof(Drawn))] BoardLook look)
    {
        var r = Rolls(look);
        r.Done(1);
        Assert.That(r.W.State, Is.EqualTo(1));
        r.Pick(1);
        r.Done(1); r.Taken(1);
        Assert.That(r.W.State, Is.EqualTo(2), "nothing is out");
        r.Press();
        r.Taken(1); r.Done(2); r.C.Pick(2);
        r.Hand.Run(1);
        Assert.That((r.W.State, r.In, r.Hand.Lit, r.C.InFlight), Is.EqualTo((2, 1L, false, true)));
        r.Done(1);
        r.Mark(1);
        r.Press();
        r.Done(1); r.Taken(2);
        Assert.That((r.W.State, r.C.InFlight), Is.EqualTo((3, true)));
        r.Taken(1);
        Assert.That((r.W.State, r.Shown.Count), Is.EqualTo((4, 0)));
    }

    /// <summary>The global server refuses a scroll's roll with the answer of the other window for this.</summary>
    [GameData]
    [Test]
    public void TheOtherWindowsRefusalEndsOnlyARollThatIsOut([ValueSource(nameof(Drawn))] BoardLook look)
    {
        var r = Rolls(look);
        r.Pick(1);
        Assert.That(r.W.RemakeFailed(), Is.False);
        r.Press();
        Assert.That((r.W.RemakeFailed(), r.C.InFlight, r.Said.Count), Is.EqualTo((true, false, 1)));
        r.Hand.Run(1);
        r.Press();
        r.Done(1);
        r.Mark(1);
        r.Press();
        Assert.That((r.W.RemakeFailed(), r.C.InFlight), Is.EqualTo((false, true)), "the choice is not a roll");
    }

    /// <summary>What the question names is what is kept, once; what is marked goes to another when only one can be.</summary>
    [GameData]
    [Test]
    public void WhatIsKeptIsWhatTheQuestionSaid([ValueSource(nameof(Drawn))] BoardLook look)
    {
        var r = Rolls(look);
        r.Pick(1);
        r.Hand.Run(0.5);
        r.Lock(0); r.Lock(2);
        Assert.That(r.Kept, Is.EqualTo(new[] { 2 }));
        r.Press();
        Assert.That((r.Sent.Count, r.Shown.Count), Is.EqualTo((0, 1)));
        var ask = r.Shown[0];
        r.Press(); r.W.ToggleLock(1); r.C.Pick(2);
        Assert.That((r.Shown.Count, r.In), Is.EqualTo((1, 1L)));
        r.Answer(1);
        Assert.That((r.Sent.Count, r.Kept), Is.EqualTo((0, new[] { 2 })).Using<(int, int[])>(static (a, b) => a.Item1 == b.Item1 && a.Item2.SequenceEqual(b.Item2)));
        r.Hand.Run(0.5);
        r.Press();
        r.Answer(0);
        ask.Callback(0, ask);
        Assert.That(r.Sent, Is.EqualTo(new[] { r.Keeps(0, r.Stats[2]) }));
        r.Refuse();
        r.Keepers = 0;
        r.C.BagChanged();
        r.Hand.Run(0.5);
        Assert.That(r.Kept, Is.Empty, "the item that keeps it is gone");
        r.Lock(1);
        Assert.That((r.Kept.Length, r.Shown.Count), Is.EqualTo((0, 1)), "it says why");
    }

    /// <summary>The question ends when what it is about has changed.</summary>
    [GameData]
    [Test]
    public void AnOldYesKeepsNothing([ValueSource(nameof(Drawn))] BoardLook look)
    {
        var r = Rolls(look);
        r.Pick(1);
        r.Hand.Run(0.5);
        r.Lock(0);
        r.Press();
        var ask = r.Shown[0];
        r.Inv[1] = r.Inv[1].Clone();
        r.Inv[1].Record = r.Inv[1].Record.Clone();
        r.Inv[1].Record.Options.Stat[2][r.Stats[0]] = 11;
        r.C.BagChanged();
        Assert.That((r.Shown.Count, r.Kept.Length, r.In), Is.EqualTo((0, 0, 1L)));
        ask.Callback(0, ask);
        Assert.That(r.Sent, Is.Empty);
    }

    /// <summary>The scroll is used up by the roll: the choice stays, nothing goes in or out, and leaving asks once.</summary>
    [GameData]
    [Test]
    public void TheChoiceStaysWithoutTheScrollAndLeavingAsks([ValueSource(nameof(Drawn))] BoardLook look)
    {
        var r = Rolls(look).ToChoice();
        r.Inv.Remove(Scroll);
        r.C.BagChanged();
        r.C.Pick(2); r.C.Pick(1); r.C.TakeOut(ItemRemakeScrollDialogController.Slot);
        Assert.That((r.W.State, r.In, r.Leaving), Is.EqualTo((3, 1L, false)));
        r.C.Leave(); r.C.Leave();
        Assert.That((r.Shown.Count, r.Leaving), Is.EqualTo((1, false)));
        r.Press();
        Assert.That(r.Shown, Has.Count.EqualTo(1), "nothing beside the question");
        r.Answer(1);
        r.Hand.Run(0.5);
        Assert.That(r.Leaving, Is.False);
        r.Press();
        r.Hand.Run(0.5);
        Assert.That((r.W.State, r.Sent.Count, r.Inv[1].Record.Options.Stat[2][r.Stats[0]]), Is.EqualTo((4, 1, 10)), "the old ones are free");
        r.C.Leave();
        Assert.That((r.Leaving, r.Shown.Count), Is.EqualTo((true, 0)));

        r = Rolls(look).ToChoice();
        r.C.Leave();
        r.Answer(0);
        Assert.That((r.Leaving, r.Sent.Count), Is.EqualTo((true, 1)));
    }

    [GameData]
    [Test]
    public void AnItemThatIsGoneTakesItsChoiceWithIt([ValueSource(nameof(Drawn))] BoardLook look)
    {
        var r = Rolls(look).ToChoice();
        r.C.Leave();
        var ask = r.Shown[0];
        r.Inv.Remove(1);
        r.C.BagChanged();
        r.Hand.Run(0.5);
        Assert.That((r.W.State, r.In, r.Shown.Count, r.Shown[0] != ask, r.Hand.Lit), Is.EqualTo((1, 0L, 1, true, false)), "only the box that says so");
        ask.Callback(0, ask);
        Assert.That((r.Leaving, r.Sent.Count), Is.EqualTo((false, 1)));
    }

    [GameData]
    [Test]
    public void AnotherLookGoesOnWhereTheRollStood([ValueSource(nameof(Drawn))] BoardLook from, [Values] BoardLook to)
    {
        var r = Rolls(from);
        r.Pick(1);
        r.Hand.Run(0.5);
        r.Lock(1);
        r.Switch(to); r.Switch(from);
        r.Hand.Run(0.5);
        Assert.That((r.In, string.Join(",", r.Kept), r.Sent.Count), Is.EqualTo((1L, "1", 0)));
        r.Press(); r.Answer(0);
        r.Switch(to);
        r.C.Press();
        r.Done(2);
        Assert.That((r.C.InFlight, r.Sent.Count), Is.EqualTo((true, 1)));
        r.Done(1);
        Assert.That(r.W.State, Is.EqualTo(3));
        r.Switch(from);
        r.Hand.Run(0.5);
        string old = r.Old;
        r.Mark(1);
        r.Switch(to); r.Switch(from);
        r.Hand.Run(0.5);
        Assert.That((r.W.State, r.Old, r.Hand.State.Board.Choice.Chosen), Is.EqualTo((3, old, 1)));
        r.Press();
        r.Switch(to);
        r.C.Press();
        r.Taken(1);
        Assert.That((r.W.State, r.Inv[1].Record.Options.Stat[2][r.Stats[0]]), Is.EqualTo((4, 20)));
        r.Switch(from);
        r.Hand.Run(0.5);
        Assert.That((r.W.State, r.In, r.Hand.State.Board.Values != null), Is.EqualTo((4, 1L, true)));
        Assert.That(r.Sent, Is.EqualTo(new[] { r.Keeps(0, r.Stats[1]), Rolling.Apply }));
    }

    /// <summary>A pet's attributes are kept by an item put beside it, which says how many.</summary>
    [GameData("kms")]
    [Test]
    public void APetKeepsAsManyAsTheItemBesideItSays([ValueSource(nameof(Drawn))] BoardLook look)
    {
        var r = Rolls(look, pet: true);
        if (look == BoardLook.Phone) Assert.That(r.C.ItemAt(r.Hand.State.Board.Choices[0]), Is.EqualTo(Rolling.Keeper), "it stands first");
        r.Pick(1);
        r.Hand.Run(0.5);
        r.Lock(0);
        Assert.That((r.Kept.Length, r.Shown.Count + r.Said.Count), Is.EqualTo((0, 1)), "nothing beside it: it says why");
        r.Shown.Clear();
        r.Hand.Run(0.5);
        r.Pick(Rolling.Keeper);
        r.Hand.Run(0.5);
        if (look == BoardLook.Phone) Assert.That(r.Hand.Finger.Part(r.Hand.Page.Window.Items, "items 0").Chosen && r.Hand.Finger.Part(r.Hand.Page.Window.Items, "items 1").Chosen, Is.True, "both are marked in the list");
        r.Lock(0); r.Lock(1); r.Lock(2);
        Assert.That(r.Kept, Is.EqualTo(new[] { 0, 1 }));
        r.Shown.Clear();
        r.Hand.Run(0.5);
        r.Press();
        var ask = r.Shown[^1];
        r.Inv.Remove(Rolling.Keeper, out var keeper);
        r.C.BagChanged();
        ask.Callback(0, ask);
        Assert.That((r.Sent.Count, r.Kept.Length, r.C.ItemAt(ItemRemakeScrollDialogController.IngredientSlot)), Is.EqualTo((0, 0, 0L)), "it is gone, and what it was to keep");
        r.Inv[Rolling.Keeper] = keeper;
        r.C.BagChanged();
        r.Hand.Run(0.5);
        r.Pick(Rolling.Keeper);
        r.Hand.Run(0.5);
        r.Lock(1); r.Lock(2);
        r.Press(); r.Answer(0);
        Assert.That(r.Sent, Is.EqualTo(new[] { r.Keeps(Rolling.Keeper, [.. new[] { 1, 2 }.Select(row => new ItemTooltip(r.Model, 0).RemakeOptionLock(r.Inv[1], 2, row, out _, out int stat) ? stat : -1)]) }));
    }

    /// <summary>Where a pet's attributes can not be kept, its page has no slot for what keeps them and nothing makes room for one.</summary>
    [GameData]
    [Test]
    public void APetsPageHasTheSecondSlotOnlyWhereItsAttributesCanBeKept([ValueSource(nameof(Drawn))] BoardLook look, [Values(false, true)] bool keep)
    {
        var r = (Rolling)new Rolling { Pet = true, PetsKeep = keep }.Start(look);
        r.Pick(1);
        r.Hand.Run(0.5);
        var board = r.Hand.State.Board;
        Assert.That((board.Page, board.Slots.Count, board.Values.Open), Is.EqualTo((keep ? ScrollPlan.PetPage : 1, keep ? 2 : 1, keep)));
        r.C.Pick(Rolling.Keeper);
        Assert.That(r.C.ItemAt(ItemRemakeScrollDialogController.IngredientSlot), Is.EqualTo(keep ? Rolling.Keeper : 0L), "it goes in only where there is a slot");
        Assert.That(r.Shown.Count + r.Said.Count, Is.EqualTo(keep ? 0 : 1), "else it says why");
    }

    /// <summary>The window asks for a pet above the one that is in only with the game's second step of keeping a pet's attributes, in that step's own words.</summary>
    [GameData]
    [Test]
    public void APetsPageAsksForAPetOnlyWithTheSecondStep([Values(false, true)] bool asks)
    {
        var r = (Rolling)new Rolling { Pet = true, AsksAgain = asks }.Start(BoardLook.Desktop);
        r.Pick(1);
        r.Hand.Run(0.5);
        Assert.That(r.Hand.State.Board.TextOf("m_topNotice"), Is.EqualTo(asks ? "$s_itemremake_scroll_notice_pet_ingredient_item" : ""));
    }

    [GameData]
    [Test]
    public void ThePadAsksBeforeTheChoiceIsTaken()
    {
        var r = Rolls(BoardLook.Desktop).ToChoice();
        r.Mark(1);
        r.Hand.PadAsksOnce(() => r.Sent.Count);
        Assert.That(r.Sent, Is.EqualTo(new[] { r.Request(1), Rolling.Apply }));
    }

    /// <summary>A pet's talents, before something to keep them is in: "( 1 - 5" with the bracket's other half alone in the next line reads badly.</summary>
    [GameData]
    [Test]
    public void TheRangeOfAnAttributeStaysInOneLine([Values(0, 1, 2)] int screen, [Values("item", "pet", "a pet of a game without the lock")] string of)
    {
        // some size has a range at the end of the line, whatever the language; above 1.9 one can be wider than the row beside its padlock
        for (double text = 1; text < 1.92; text += 0.05)
        {
            var r = new Rolling { Pet = of != "item", PetsKeep = of == "pet" };
            r.Start(BoardLook.Phone, BoardHand.Screens[screen], text);
            r.Pick(1);
            r.Hand.Run(0.5);
            var lines = r.Hand.Page.Window.Item.List.Parts.SelectMany(static p => p.Texts.GroupBy(static t => t.Y).Select(static g => string.Concat(g.Select(static t => t.Text)))).ToList();
            Assert.That(lines.Count(static l => l.Contains('(')), Is.GreaterThanOrEqualTo(3));
            Assert.That(lines.Where(static l => l.Contains('(') != l.Contains(')')), Is.Empty, $"{text:0.00}");
        }
    }

    [GameData]
    [Test]
    public void ThePagesOfARollFitThePhoneAndRest([Values(0, 1, 2)] int screen, [Values(1, 1.5)] double text, [Values] bool pet)
    {
        var r = new Rolling { Pet = pet };
        r.Start(BoardLook.Phone, BoardHand.Screens[screen], text);
        foreach (string when in new[] { "empty", "item", "beside", "choice", "taken" })
        {
            if (when == "item") r.Pick(1);
            if (when == "beside" && pet) r.C.Pick(Rolling.Keeper);
            if (when == "choice") { r.Press(); r.Done(1); }
            if (when == "taken") { r.Mark(1); r.Press(); r.Taken(1); }
            r.Hand.Run(2);
            r.Hand.Finger.PartsFit(when);
            Assert.That(r.Hand.Counting, Is.False, when);
        }
    }
}
