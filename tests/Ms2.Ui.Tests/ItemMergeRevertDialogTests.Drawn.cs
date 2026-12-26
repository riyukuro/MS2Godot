using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The take-back of a merge as the engine draws it and as the phone's page, over the real controller.</summary>
public partial class ItemMergeRevertDialogTests
{
    sealed class Drawn
    {
        public readonly List<IOutPacket> Sent = new();
        public readonly List<string> Said = new(), Done = new();
        public readonly Dictionary<long, Item> Inv = new();
        public readonly UiModel Model;
        public ItemMergeRevertDialogController C;
        public ScrollHand Hand;
        public bool Other;
        /// <summary>How often the open window has closed.</summary>
        public int Closed;
        readonly PhoneScreen? screen;
        readonly double text;
        Action unload;

        /// <summary>Scroll 9 of rank 4; items 1 and 2 with a merged value, 3 without one.</summary>
        public Drawn(BoardLook look, PhoneScreen? on = null, double text = 1)
        {
            Packs();
            (screen, this.text) = (on, text);
            Model = new UiModel(GameTables.Shared(packs, "en")) { HasLocalPlayer = true };
            var ids = new[] { 20000001, 20000002, 30000001, 11300001, 12000001 }.Where(i => !string.IsNullOrEmpty(Model.Tables.ItemName(i))).ToArray();
            if (ids.Length < 3) Assert.Ignore("no three known items");
            Model.Tables.Items.Get(ids[0]).Fusionable = 1;
            Model.Tables.Items.Get(ids[2]).Fusionable = 0;
            for (int i = 1; i <= 3; i++) Add(i, ids[0], i != 3);
            Add(9, ids[2], false);
            Inv[9].Data.FunctionArgs.Clear();
            Inv[9].Data.FunctionArgs.Add(Inv[1].Data.MergeRevertKind(Model.Tables.ItemModels.Get).ToString());
            Open(look, new(9, 0, 0));
        }

        public Item Add(long uid, int id, bool merged)
        {
            var it = Item.Create(Model.Tables.Items, id, 4);
            (it.Uid, it.Rarity) = (uid, 4);
            var e = new EquipItem { Id = id, Uid = uid };
            if (merged) e.Options.Stat[4][4] = 10;
            it.Record = e;
            return Inv[uid] = it;
        }

        void Open(BoardLook look, ItemMergeRevertDialogController.Held held)
        {
            C = new ItemMergeRevertDialogController
            {
                TakeOver = held, Send = Sent.Add, Find = u => Inv.GetValueOrDefault(u), BagItems = () => Inv.Values, Notice = Said.Add, DoneNotice = Done.Add,
                Text = k => k == "s_item_merge_option_consume_meso" ? "{0}<Img src='export_common_icon_meso' vspace='-4'/>" : k, ItemName = i => "item" + i.ItemId, OtherInFlight = () => Other,
            };
            Closed = 0;
            C.Closed += () => Closed++;
            Hand = look == BoardLook.Movie ? null : new ScrollHand(C, look, screen, text);
            var p = Hand?.Player ?? src.Open(C.Movie, r => r.Budget = 20_000_000).Player;
            (p.StageW, p.StageH) = (1280, 720);
            p.Translate = k => k.TrimStart('$');
            var host = new UiHost(p, C, Model);
            Assert.That(host.Load(), Is.True);
            for (int i = 0; i < 5; i++) p.Tick();
            var hand = Hand;
            unload = () => { host.Unload(); hand?.Release(); };
        }

        /// <summary>The open window in another look, as the hud replaces it.</summary>
        public void Switch(BoardLook look)
        {
            var held = C.Unanswered;
            C.Redrawn = true;
            C.Close();
            unload();
            Open(look, held);
        }

        public void Pick(long uid) => Hand.Pick(uid, u => C.UseFromInventory(Inv[u]));
    }

    static readonly BoardLook[] Looks = { BoardLook.Desktop, BoardLook.Phone };
    static readonly string[] Once = { Of(1) };
    static string Of(long uid) => Hex(ItemMergeRequest.Revert(9, uid));

    [GameData]
    [Test]
    public void ADoublePressTakesBackOnceAndNoTimeGivesTheButtonBack([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Drawn(look);
        r.Hand.Press();
        r.Hand.Run(1);
        Assert.That((r.Sent.Count, r.Hand.Lit), Is.EqualTo((0, false)), "nothing is in");
        r.Pick(1);
        r.Hand.Press(); r.Hand.Press();
        for (int i = 0; i < 5; i++) { r.Hand.Run(20); r.Hand.Press(); }
        Assert.That((r.Sent.Select(Hex).ToArray(), r.Hand.Lit), Is.EqualTo((Once, false)));
        r.Pick(2);
        r.C.ShowReverted(r.Inv[2]);
        Assert.That((r.Closed, r.C.Picked.Uid, r.Done.Count), Is.EqualTo((0, 1L, 0)), "another item, and an answer about it");
        r.C.ShowReverted(r.Inv[1]);
        Assert.That((r.Closed, r.Done.Count), Is.EqualTo((1, 1)));
        r.C.ShowReverted(r.Inv[1]);
        r.C.ShowRefused(2);
        Assert.That((r.Done.Count, r.Said.Count), Is.EqualTo((1, 0)), "a second answer");
    }

    [GameData]
    [Test]
    public void ARefusalSaysWhyAndGivesTheButtonBack([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Drawn(look);
        r.C.ShowRefused(2);
        Assert.That(r.Said, Is.Empty, "nothing was asked for here");
        r.Pick(1);
        r.Hand.Press();
        r.C.ShowRefused(2);
        r.Hand.Run(1);
        Assert.That((r.Said.Count, r.Hand.Lit, r.C.Picked.Uid), Is.EqualTo((1, true, 1L)));
        r.Hand.Press();
        Assert.That(r.Sent, Has.Count.EqualTo(2), "once for each press");
    }

    /// <summary>A merge and a take-back are refused by the same answer: they never wait beside each other.</summary>
    [GameData]
    [Test]
    public void NothingIsTakenBackWhileAMergeWaits([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Drawn(look);
        r.Pick(1);
        r.Other = true;
        r.Hand.Press();
        r.Hand.Run(1);
        Assert.That(r.Sent, Is.Empty);
        r.Other = false;
        r.C.BagChanged();
        r.Hand.Press();
        Assert.That(r.Sent.Select(Hex), Is.EqualTo(Once));
    }

    /// <summary>A bag change during a merge darkens the button; the end of the merge lights it with no other bag change.</summary>
    [GameData]
    [Test]
    public void TheEndOfAMergeGivesTheButtonBack([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = new Drawn(look);
        r.Pick(1);
        r.Other = true;
        r.C.OtherEnded();
        r.Hand.Run(1);
        Assert.That(r.Hand.Lit, Is.False, "a merge is out");
        r.Other = false;
        r.C.OtherEnded();
        r.Hand.Run(1);
        Assert.That(r.Hand.Lit, Is.True);
        r.Hand.Press();
        r.C.OtherEnded();
        r.Hand.Run(1);
        Assert.That((r.Sent.Count, r.Hand.Lit), Is.EqualTo((1, false)), "its own request still waits");
    }

    /// <summary>The answer for an item that has left the bag closes the window, and only the answer that is waited for.</summary>
    [GameData]
    [Test]
    public void AnAnswerForAnItemThatIsGoneEndsTheWait([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = new Drawn(look);
        r.Pick(1);
        r.C.RevertedGone(1);
        r.Hand.Press();
        r.Inv.Remove(1);
        r.C.RevertedGone(2);
        Assert.That((r.Closed, r.C.InFlight), Is.EqualTo((0, true)));
        r.C.RevertedGone(1);
        Assert.That((r.Closed, r.Done.Count), Is.EqualTo((1, 0)));
    }

    /// <summary>The price on the button is the server's for the item that is in, with its thousands apart, and what is shown to be lost is what
    /// the item has.</summary>
    [GameData]
    [Test]
    public void ThePriceAndTheValueAreTheItems([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Drawn(look);
        r.Pick(1);
        long price = ItemMergeRevertDialogController.CalcRevertMeso(4, r.Inv[1].Data.EquipSubtype);
        string says = price.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
        Assert.That((price, says), Is.AnyOf((250_000L, "250,000"), (500_000L, "500,000")));
        var board = r.Hand.State.Board;
        Assert.That((board.Price, board.TextOf("m_optionBefore")), Is.EqualTo((says, r.C.OptionText)));
        Assert.That(r.C.OptionText, Does.Contain("10"));
        if (r.Hand.Finger == null) return;
        Assert.That(r.Hand.Finger.Says(r.Hand.Page.Window.Materials), Does.Contain(says));
        Assert.That(r.Hand.Finger.Part(r.Hand.Page.Window.Materials, "fee").Icons, Is.Not.Empty, "with its coin");
        Assert.That(r.Hand.State.Board.Choices.Select(r.C.ItemAt), Is.EquivalentTo(new[] { 1L, 2L }), "the items it can be used on");
    }

    [GameData]
    [Test]
    public void WhatIsGoneLeavesTheWindow([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Drawn(look);
        r.Pick(1);
        r.Inv.Remove(1);
        r.C.BagChanged();
        r.Hand.Run(1);
        Assert.That((r.C.Picked, r.Hand.Lit, r.Hand.State.Board.Page), Is.EqualTo(((Item)null, false, 0)), "sold");
        r.Hand.Press();
        r.Pick(2);
        ((EquipItem)r.Inv[2].Record).Options.Stat[4].Clear();
        r.C.BagChanged();
        r.Hand.Run(1);
        Assert.That((r.C.Picked, r.Hand.Lit), Is.EqualTo(((Item)null, false)), "without its value");
        r.Hand.Press();
        Assert.That(r.Sent, Is.Empty);
        r.Inv.Remove(9);
        r.C.BagChanged();
        Assert.That(r.Closed, Is.EqualTo(1), "the scroll is gone");
    }

    /// <summary>The scroll is used up before the answer comes: the window waits for it all the same.</summary>
    [GameData]
    [Test]
    public void TheUsedScrollLeavesTheWindowOpenUntilTheAnswer([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Drawn(look);
        r.Pick(1);
        r.Hand.Press();
        r.Inv.Remove(9);
        r.C.BagChanged();
        Assert.That(r.Closed, Is.Zero);
        r.C.ShowReverted(r.Inv[1]);
        Assert.That((r.Closed, r.Done.Count), Is.EqualTo((1, 1)));
    }

    [GameData]
    [Test]
    public void AnotherLookTakesOverTheItemAndTheAnswer([ValueSource(nameof(Looks))] BoardLook from, [Values] BoardLook to)
    {
        var r = new Drawn(from);
        r.Pick(1);
        r.Switch(to);
        Assert.That((r.C.Picked?.Uid, r.C.ScrollUid, r.Sent.Count), Is.EqualTo((1L, 9L, 0)));
        if (r.Hand != null) r.Hand.Press(); else r.C.OnCallback("onOk", new object[] { "1" });
        r.Switch(from);
        r.Hand.Run(3);
        r.Hand.Press();
        Assert.That((r.Sent.Select(Hex).ToArray(), r.Hand.Lit), Is.EqualTo((Once, false)), "it waits for the first one's answer");
        r.C.ShowReverted(r.Inv[1]);
        Assert.That((r.Closed, r.Done.Count), Is.EqualTo((1, 1)));
    }

    /// <summary>Whatever presses beside the button, one take-back goes out until its answer is there.</summary>
    [GameData]
    [Test]
    public void ASecondYesBeforeTheAnswerSendsNothing([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Drawn(look);
        r.Pick(1);
        if (r.Hand != null) r.Hand.Press(); else r.C.OnCallback("onOk", new object[] { "1" });
        r.C.OnCallback("onOk", new object[] { "1" });
        Assert.That(r.Sent.Select(Hex).ToArray(), Is.EqualTo(Once));
    }

    /// <summary>A click with the right button on the slot takes the item out again; not while its answer is out.</summary>
    [GameData]
    [Test]
    public void TheItemComesOutAgain([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Drawn(look);
        void Out() { if (look == BoardLook.Phone) r.Pick(1); else r.Hand.Click(ItemScrollPart.Slot, right: true); }
        r.Pick(1);
        r.Hand.Run(1);
        Out();
        Assert.That(r.C.Picked, Is.Null);
        r.Hand.Run(1);
        r.Pick(1);
        r.Hand.Press();
        r.Hand.Run(1);
        Out();
        Assert.That(r.C.Picked?.Uid, Is.EqualTo(1));
    }

    [GameData]
    [Test]
    public void ThePadAsksBeforeItTakesBack()
    {
        var r = new Drawn(BoardLook.Desktop);
        r.Pick(1);
        r.Hand.PadAsksOnce(() => r.Sent.Count);
        Assert.That(r.Sent.Select(Hex), Is.EqualTo(Once));
    }

    [GameData]
    [Test]
    public void EveryPartOfThePhonesPageFitsAndARestingWindowIsNotRun([Values(0, 1, 2)] int screen, [Values(1, 1.5)] double text)
    {
        var r = new Drawn(BoardLook.Phone, BoardHand.Screens[screen], text);
        foreach (string when in new[] { "empty", "item", "waiting" })
        {
            if (when == "item") r.Pick(1);
            if (when == "waiting") r.Hand.Press();
            r.Hand.Run(2);
            r.Hand.Finger.PartsFit(when);
            Assert.That(r.Hand.Counting, Is.False, when);
        }
    }
}
