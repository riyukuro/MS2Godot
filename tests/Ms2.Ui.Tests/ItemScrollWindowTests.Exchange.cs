using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The window that makes one thing of others: how many, for how much, and once for a press.</summary>
public partial class ItemScrollWindowTests
{
    const int Gear = 13100195, Leaf = 30000576, Stuff = 30000575;

    /// <summary>What both kinds have: the row, what the bag holds of each material, the mesos and the sale.</summary>
    internal abstract class Exchanging : Rig
    {
        internal ItemExchangeScrollDialogController W;
        internal ItemExchangeScrollData Row;
        internal readonly Dictionary<int, int> Held = new();
        internal long Mesos = 1_000_000_000;
        internal int Sale, Owed;

        internal override ItemScrollController Make(ItemScrollController.Held held)
        {
            C = W = new ItemExchangeScrollDialogController
            {
                TakeOver = held, ScrollUid = held.Scroll, Owed = Owed, FindItem = Inv.GetValueOrDefault, Rows = _ => Row,
                CountById = id => Held.GetValueOrDefault(id), CountByTag = id => Held.GetValueOrDefault(id), Money = () => Mesos, SaleRate = _ => Sale, Send = Ask,
            };
            W.NoticeText += Said.Add;
            return C;
        }

        internal virtual void Ask(Ms2.Net.Wire.IOutPacket p) => Sent.Add(Hex(p));
        internal override void Done(long uid) => Result(0);
        internal override void Refuse() => Result(4);
        internal void Result(int code) => W.OnPacket(new ItemExchangePacket(2) { Result = code });
        internal override bool TellsDone => false;
    }

    internal sealed class Upgrading : Exchanging
    {
        /// <summary>The items given to the server, which says at once what it takes for them, or only when it is told to.</summary>
        internal readonly Queue<long> Given = new();
        internal bool Slow;

        internal override void Fill()
        {
            Row = new(1, ItemExchangeScroll.TypeUpgrade, 5, 0, new(Leaf, 1, 1), new(Gear, 5, 1), new(Gear, 5, 1), 1_234_567, []);
            Held[Leaf] = 1; Held[Stuff] = 50;
            Paper("ItemExchangeScroll", "1");
            for (int i = 1; i <= 3; i++)
            {
                var it = Put(i, Item.Create(new ItemData { Id = Gear, Type = 1, Subtype = 31, LevelLimit = 50 }, 5));
                it.Rarity = it.Record.Rarity = 5;
            }
            Spoil(Inv[3]);
        }
        internal override void Ask(Ms2.Net.Wire.IOutPacket p)
        {
            if (p is not ItemExchangeTargetRequest put) { base.Ask(p); return; }
            Given.Enqueue(put.ItemUid);
            if (!Slow) Tell();
        }
        internal void Tell() => W.OnPacket(new ItemExchangePacket(0) { ScrollUid = Scroll, TargetUid = Given.Dequeue(), Ingredients = [new(Stuff, 0, 7)] });
        internal override string Request(long uid) => Hex(new ItemExchangeScrollRequest(Scroll, uid, 1));
        internal override void Spoil(Item item) => item.Record.Enchant.Level = 6;
    }

    /// <summary>Things that stack are made of two scrolls and of three pieces each, for 1,000 mesos.</summary>
    internal sealed class Making : Exchanging
    {
        internal int Type = ItemExchangeScroll.TypeExchange, Makes = Stuff, Needs = 1;
        internal override void Fill()
        {
            Row = new(1, Type, 0, 0, new(Leaf, 1, 2), new(Makes, 1, 1), default, 1000, [.. Enumerable.Range(0, Needs).Select(static i => new MasteryRecipeTable.Ingredient(40100001 + i, 3, 0))]);
            Held[Leaf] = 40;
            for (int i = 0; i < Needs; i++) Held[40100001 + i] = 60;
            Paper("ItemExchangeScroll", "1");
        }
        internal override string Request(long uid) => Hex(new ItemExchangeScrollRequest(Scroll, 0, (int)uid));
        internal override void Spoil(Item item) { }

        internal ScrollCount Count => Hand.State.Board.Count;
        internal string Price => Hand.State.Board.Price;
        internal void More()
        {
            if (Hand.Pc != null) Hand.Click(ItemScrollPart.CountStep, 1); else Hand.Finger.Tap(Hand.Page.Window.Materials, "one more");
            Hand.Run(0.2);
        }
        internal void Most()
        {
            if (Hand.Pc != null) Hand.Click(ItemScrollPart.CountStep, 4); else Hand.Finger.Tap(Hand.Page.Window.Materials, "most");
            Hand.Run(0.2);
        }
    }

    [GameData]
    [Test]
    public void WhatIsMadeIsPaidOnceAsOftenAsTheWindowSays([Values(ItemExchangeScroll.TypeExchange, ItemExchangeScroll.TypeTrading)] int type, [ValueSource(nameof(Drawn))] BoardLook look)
    {
        var r = new Making { Type = type };
        r.Start(look);
        Assert.That((r.Count.Value, r.Count.Most, r.Count.Open, r.Price), Is.EqualTo((1, 20, true, "1,000")));
        r.More(); r.More();
        Assert.That((r.Count.Value, r.Price), Is.EqualTo((3, "3,000")));
        r.Press(); r.Press();
        r.More(); r.W.SetCount(9);
        for (int i = 0; i < 5; i++) { r.Hand.Run(20); r.Press(); }
        Assert.That((r.Sent, r.Hand.Lit, r.Count.Value), Is.EqualTo((new[] { r.Request(3) }, false, 3)).Using<(IEnumerable<string>, bool, int)>(static (a, b) => a.Item1.SequenceEqual(b.Item1) && a.Item2 == b.Item2 && a.Item3 == b.Item3));
        r.Refuse();
        r.Hand.Run(1);
        Assert.That((r.Said.Count, r.Leaving, r.Hand.Lit), Is.EqualTo((1, false, true)));
        r.Press();
        Assert.That(r.Sent, Is.EqualTo(new[] { r.Request(3), r.Request(3) }));
        r.Done(0);
        Assert.That((r.Leaving, r.Said.Count), Is.EqualTo((true, 2)));
    }

    [GameData]
    [Test]
    public void TheCountStaysBetweenOneAndWhatCanBeMade([ValueSource(nameof(Drawn))] BoardLook look)
    {
        var r = new Making();
        r.Start(look);
        r.Most(); r.More();
        Assert.That((r.Count.Value, r.Price), Is.EqualTo((20, "20,000")));
        r.Held[40100001] = 20;
        r.C.BagChanged();
        r.Hand.Run(1);
        Assert.That((r.Count.Value, r.Count.Most, r.Price, r.Hand.Lit), Is.EqualTo((6, 6, "6,000", true)), "some were sold");
        r.Mesos = 2500;
        r.C.OnStatus(StatusEvent.Meso);
        r.Hand.Run(1);
        Assert.That((r.Count.Value, r.Price), Is.EqualTo((2, "2,000")));
        r.Held[40100001] = 2;
        r.C.BagChanged();
        r.Hand.Run(1);
        r.Press();
        Assert.That((r.Count.Value, r.Hand.Lit, r.Sent.Count), Is.EqualTo((1, false, 0)));
        Assert.That(r.Hand.State.Board.Slots[2].Name, Does.Contain("2").And.Contain("3"));
    }

    /// <summary>The buttons beside the count say what the game's own text table says for them.</summary>
    [GameData]
    [Test]
    public void TheCountButtonsSpeakThePlayersLanguage()
    {
        var r = new Making();
        r.Start(BoardLook.Phone);
        Assert.That(r.Hand.Finger.Part(r.Hand.Page.Window.Materials, "most").Label, Is.EqualTo("s_msgbox_max"));
        var packs = TestData.Packs(DataSets.Dir());
        foreach (string folder in new[] { "kr", "en", "de", "fr", "es", "pt", "jp", "cn" }.Where(l => packs.Exists("Xml", $"string/{l}/korflash.xml")))
        {
            var keys = Ms2.Formats.World.GameStrings.Parse(packs.Read("Xml", $"string/{folder}/korflash.xml")).Root.Elements("key").Select(static k => (string)k.Attribute("id")).ToHashSet();
            Assert.That(ScrollPlan.StepWords.Where(w => !keys.Contains(w)), Is.Empty, folder);
        }
        Assert.That(ScrollPlan.StepWords, Has.Length.EqualTo(ScrollPlan.CountSteps.Length));
    }

    /// <summary>What is typed counts at once and is cut to what can be made; an empty field is not a number.</summary>
    [GameData]
    [Test]
    public void ATypedCountIsTheOneThatIsAskedFor()
    {
        var r = new Making();
        r.Start(BoardLook.Desktop);
        var w = r.Hand.Pc.Window;
        r.Hand.Click(ItemScrollPart.Count);
        Assert.That(w.CountText.Focused, Is.True);
        void Type(string s) { w.CountText.Select(0, w.CountText.Text.Length); if (s.Length > 0) r.Hand.Player.TypeInto(w.CountText.Field, s); else r.Hand.Player.Key(8, 0, true); }
        Type("12");
        Assert.That((r.Count.Value, r.Price), Is.EqualTo((12, "12,000")));
        Type("99999999999999999999999");
        Assert.That((r.Count.Value, w.CountText.Text), Is.EqualTo((20, "20")));
        Type("7"); Type("");
        Assert.That((r.Count.Value, w.CountText.Text), Is.EqualTo((7, "")));
        r.Press();
        Assert.That((r.Sent.Single(), w.CountText.Text, w.CountText.Focused), Is.EqualTo((r.Request(7), "7", false)));
        r.Hand.Click(ItemScrollPart.Count);
        Assert.That(w.CountText.Focused, Is.False, "it is asked for");
    }

    [GameData]
    [Test]
    public void TheCountIsATextFieldForTheMouse()
    {
        var r = new Making();
        r.Start(BoardLook.Desktop);
        var pc = r.Hand.Pc;
        var place = PressGestures.Places(pc.Window.HitTest, 0, 0, pc.Window.Plan.Width, pc.Window.Plan.Height).First(p => p.Hit.Part == ItemScrollPart.Count);
        Assert.That(HostCursor.Over(pc, place.X, place.Y), Is.EqualTo(CursorDelegate.Text));
        r.Press();
        Assert.That(HostCursor.Over(pc, place.X, place.Y), Is.EqualTo(CursorDelegate.Hand), "it is asked for: nothing can be typed");
    }

    [GameData]
    [Test]
    public void APriceThatChangedUnderTheWindowIsShownBeforeItIsPaid([Values] bool upgrade, [ValueSource(nameof(Drawn))] BoardLook look)
    {
        Exchanging r = upgrade ? new Upgrading() : new Making();
        r.Start(look);
        if (upgrade) r.Pick(1);
        r.Hand.Run(1);
        r.Sale = 5000;
        r.Press();
        r.Hand.Run(1);
        Assert.That((r.Sent.Count, r.Hand.State.Board.Price), Is.EqualTo((0, upgrade ? "617,283" : "500")));
        r.Sale = 0;
        r.Press();
        r.Hand.Run(1);
        Assert.That(r.Sent, Is.Empty, "nor the dearer one");
        r.Press();
        Assert.That(r.Sent, Has.Count.EqualTo(1));
    }

    [GameData]
    [Test]
    public void AnotherLookTakesOverTheCount([ValueSource(nameof(Drawn))] BoardLook from, [Values] BoardLook to)
    {
        var r = new Making();
        r.Start(from);
        r.More(); r.More(); r.More();
        r.Switch(to);
        if (to == BoardLook.Movie) Assert.That(r.W.MakeCount(), Is.EqualTo(4));
        r.Switch(from);
        Assert.That(r.Count.Value, Is.EqualTo(4));
        r.Press();
        r.Switch(to);
        r.W.SendExchange(4);
        r.Switch(from);
        r.Press();
        Assert.That(r.Sent, Is.EqualTo(new[] { r.Request(4) }));
        r.Done(0);
        Assert.That(r.Leaving, Is.True);
    }

    /// <summary>What does not stack is made one at a time, and the window says so.</summary>
    [GameData]
    [Test]
    public void WhatDoesNotStackIsMadeOneAtATime([ValueSource(nameof(Drawn))] BoardLook look)
    {
        var r = new Making { Makes = Gear };
        r.Start(look);
        r.W.SetCount(5);
        r.Hand.State.SetCount(5);
        r.Hand.Run(1);
        Assert.That((r.Count.Value, r.Count.Open, r.Hand.State.Board.TextOf("m_tfCountNotice")), Is.EqualTo((1, false, "$s_item_exchange_exchange_count_notice")));
        r.Press();
        Assert.That(r.Sent, Is.EqualTo(new[] { r.Request(1) }));
    }

    /// <summary>A result names no item: the answers the window before still waited for are not taken for the ones of this one.</summary>
    [GameData]
    [Test]
    public void TheAnswerOfTheWindowBeforeIsNotForTheNextScroll([ValueSource(nameof(Drawn))] BoardLook look)
    {
        var first = new Making();
        first.Start(look);
        first.Press();
        first.C.Close();
        Assert.That(first.W.Owed, Is.EqualTo(1));
        var next = new Making { Owed = first.W.Owed };
        next.Start(look);
        next.Press();
        next.Done(0);
        next.Hand.Run(1);
        Assert.That((next.Leaving, next.Hand.Lit, next.Said.Count), Is.EqualTo((false, false, 1)), "said, but this window waits for its own");
        next.Done(0);
        Assert.That(next.Leaving, Is.True);

        var given = new Upgrading { Slow = true };
        given.Start(look);
        given.C.Pick(1); given.C.Pick(2);
        given.C.Close();
        Assert.That(given.W.Owed, Is.EqualTo(2));
    }

    /// <summary>Only what the server says of the item given last is shown, and nothing can be asked for before that.</summary>
    [GameData]
    [Test]
    public void OnlyTheUpgradesLastItemComesIn([ValueSource(nameof(Drawn))] BoardLook look)
    {
        var r = new Upgrading { Slow = true };
        r.Start(look);
        r.Pick(1);
        r.Hand.Run(1); r.Press();
        Assert.That((r.In, r.Hand.Lit, r.Sent.Count), Is.EqualTo((0L, false, 0)));
        r.C.Pick(2);
        r.Tell();
        Assert.That(r.In, Is.Zero, "the answer about the one before");
        r.Tell();
        Assert.That(r.In, Is.EqualTo(2));
        r.C.TakeOut(r.Hand.State.Board.Slots[0].Binding);
        r.C.Pick(1);
        r.Given.Dequeue(); r.Refuse();
        r.Hand.Run(1);
        Assert.That((r.Said.Count, r.In, r.Leaving), Is.EqualTo((1, 0L, false)));
        r.C.Pick(1);
        r.Given.Dequeue(); r.Inv.Remove(1);
        r.C.BagChanged();
        r.C.Pick(2);
        r.Tell();
        r.Hand.Run(1);
        Assert.That((r.In, r.Hand.Lit), Is.EqualTo((2L, true)), "the server says nothing of an item that is gone");
        r.Held[Stuff] = 6;
        r.C.BagChanged();
        r.Hand.Run(1); r.Press();
        Assert.That((r.Hand.Lit, r.Sent.Count), Is.EqualTo((false, 0)), "a material was sold");
    }

    [GameData]
    [Test]
    public void ThePadCountsAndAsksForWhatItCounted()
    {
        var r = new Making();
        r.Start(BoardLook.Desktop);
        var f = PadWalk.On(r.Hand.Pc);
        PadWalk.ReachesAll(f);
        PadWalk.CostsNothing(f);
        Assert.That(r.Sent, Is.Empty);
        r.W.SetCount(1);
        Assert.That(f.StandOn((int)ItemScrollPart.Count, 0), Is.True);
        f.Move(1, 0); f.Move(1, 0); f.Move(-1, 0);
        Assert.That(r.Count.Value, Is.EqualTo(2));
        Assert.That(f.StandOn((int)ItemScrollPart.Submit, 0), Is.True);
        f.Act(PadAct.Confirm);
        Assert.That((f.Menu.Open, f.Menu.At), Is.EqualTo((true, 0)));
        r.Sale = 5000;
        r.C.BagChanged();
        f.Move(0, 1); f.Act(PadAct.Confirm);
        Assert.That(r.Sent, Is.Empty, "it was asked for another price");
        f.Act(PadAct.Confirm); f.Move(0, 1); f.Act(PadAct.Confirm); f.Act(PadAct.Confirm);
        Assert.That(r.Sent, Is.EqualTo(new[] { r.Request(2) }));
    }

    [GameData]
    [Test]
    public void ThePhonesPageOfWhatIsMadeFits([Values(0, 1, 5)] int needs, [Values] bool stacks, [Values(0, 1, 2)] int screen, [Values(1, 1.5)] double text)
    {
        var r = new Making { Needs = needs, Makes = stacks ? Stuff : Gear };
        r.Start(BoardLook.Phone, BoardHand.Screens[screen], text);
        foreach (string when in new[] { "open", "waiting" })
        {
            if (when == "waiting") r.Press();
            r.Hand.Run(2);
            r.Hand.Finger.PartsFit(when);
            Assert.That(r.Hand.Counting, Is.False, when);
        }
    }
}
