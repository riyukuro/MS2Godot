using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The drawn socket window, on the desktop and on a phone: what is paid for is paid once, the answer belongs to what was
/// asked, and nothing shows before it.</summary>
public partial class ItemSocketSystemDialogTests
{
    const int Upgrade = 0, Equips = 1, Unlock = 2, Moves = 3, Swap = 4;

    /// <summary>What a page works on: item 41 first, 42 with it, 43 and 44 beside them.</summary>
    static void Fill(Rig r, int tab)
    {
        switch (tab)
        {
            case Upgrade: r.Gem(41); r.Gem(43); break;
            case Equips: r.Equip(41, gems: 1); r.Equip(43); r.Gem(42); r.Gem(44); break;
            case Unlock: foreach (long uid in new[] { 41, 42, 43, 44 }) r.Equip(uid, max: 2, open: 0); break;
            case Moves: Skin(r, 41, 1); Skin(r, 42, 0); Skin(r, 43, 1); Skin(r, 44, 0); break;
            case Swap: r.Equip(41, max: 2, open: 2, gems: 2); r.Equip(42, max: 2, open: 2); r.Equip(43, max: 2, open: 2, gems: 1); break;
        }
    }

    static Item Skin(Rig r, long uid, int open)
    {
        var it = r.Equip(uid, max: 2, open: open);
        it.Data.SkinType = 1;
        it.Record.Transfer.SocketTransferEnabled = true;
        it.Record.Transfer.HasBinding = true;
        r.Bags[0].Remove(it);                                                // skins have their own category
        r.Bags.TryAdd(1, new());
        r.Bags[1].Add(it);
        return it;
    }

    static Rig Drawn(int tab, BoardLook look, PhoneScreen? on = null, double text = 1) => new(tab, look, r => Fill(r, tab), null, on, text);

    /// <summary>Puts in what the page needs, up to the button that pays.</summary>
    static void Ready(Rig r, int tab)
    {
        var h = r.Hand;
        h.Pick(0, 41);
        Stage(r, tab, 41);
        if (tab is Unlock or Moves or Swap) h.Pick(1, 42);
        h.Run(2);                                                            // a press counts once the page stands still
        r.Sent.Clear();
    }

    /// <summary>The server's answer to a choice: the chance.</summary>
    static void Stage(Rig r, int tab, long uid)
    {
        if (tab == Upgrade) r.C.OnPacket(new ItemSocketSystemPacket(ItemSocketSystemOp.StageGemUpgradeResult) { Slot = 0xff, ItemUid = uid, Rate = 30 });
        if (tab == Unlock) r.C.OnPacket(new ItemSocketSystemPacket(ItemSocketSystemOp.StageUnlockResult) { ItemUid = uid, Rate = 45.5f });
    }

    static void Press(Rig r, int tab)
    {
        r.Hand.Press();
        if (tab == Swap && r.Boxes.Count > 0) r.Answer(0);
    }

    /// <summary>What the page's button sends: one request, for the swap one per gem.</summary>
    static IOutPacket[] Paid(int tab) => tab switch
    {
        Upgrade => new IOutPacket[] { new ItemSocketGemUpgradeRequest(false, 0, 0xff, 41) },
        Unlock => new IOutPacket[] { new ItemSocketUnlockRequest(41, new long[] { 42 }) },
        Moves => new IOutPacket[] { new ItemSocketTransferRequest(41, 42) },
        _ => new IOutPacket[] { new ItemSocketUnequipGemRequest(41, 0, 0), new ItemSocketUnequipGemRequest(41, 1, 0) },
    };

    static ItemSocket Sockets(int open) { var s = new ItemSocket { MaxSlot = 2 }; for (int i = 0; i < open; i++) s.Gems.Add(null); return s; }

    static ItemSocketSystemPacket Done(Rig r, int tab, long uid = 41) => tab switch
    {
        Upgrade => new(ItemSocketSystemOp.GemUpgradeResult) { Slot = 0xff, ItemUid = uid, Success = true },
        Unlock => new(ItemSocketSystemOp.UnlockResult) { Uid = uid, Valid = true, Slot = 0, Socket = Sockets(1) },
        Moves => new(ItemSocketSystemOp.TransferResult) { Uid = uid, Socket = Sockets(0), TargetUid = uid + 1, TargetSocket = Sockets(1), Transfer = new ItemTransfer { SocketTransferEnabled = true, HasBinding = true } },
        _ => throw new System.ArgumentOutOfRangeException(nameof(tab)),
    };

    /// <summary>The server gives the gem of a socket back to the bag, as the live session applies it.</summary>
    static void GemBack(Rig r, long from, int slot, long gem, bool named = true)
    {
        r.Items[from].Record.Socket.RemoveGem(slot);
        r.Gem(gem);
        r.C.ItemAdded(r.Items[gem]);
        r.C.OnPacket(new ItemSocketSystemPacket(ItemSocketSystemOp.UnequipGemResult) { Uid = from, Slot = (byte)slot, ItemUid = named ? gem : 0 });
    }

    static void GemIn(Rig r, long to, int slot, long gem)
    {
        var info = new SocketGem { GemId = r.GemId };
        r.Items[to].Record.Socket.SetGemInfo(slot, info);
        var it = r.Items[gem];
        r.C.OnPacket(new ItemSocketSystemPacket(ItemSocketSystemOp.EquipGemResult) { Uid = to, Slot = (byte)slot, ItemUid = gem, Gem = info });
        r.Drop(it);
    }

    static bool Filled(Rig r, int socket) => r.Hand.State.HasGem(r.Hand.State.Board.Holes[socket]);

    static ItemSocketSystemPacket Refused(byte op) => new(ItemSocketSystemOp.Error) { ErrorOp = op, Result = 1 };

    [GameData]
    [Test]
    public void ADoubleClickOnTheDrawnButtonPaysOnce(
        [Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look, [Values(Upgrade, Unlock, Moves, Swap)] int tab)
    {
        var r = Drawn(tab, look);
        Ready(r, tab);
        Assert.That(r.Hand.Lit, Is.True, "the button is lit");
        Press(r, tab); Press(r, tab);
        r.C.Clock = () => 3_600_000;                                         // no time that passes lets it go
        r.Hand.Run(2);
        Press(r, tab);
        Assert.That(Hexes(r.Sent), Is.EqualTo(Hexes(Paid(tab))));
        Assert.That((r.C.Waits, r.Hand.Lit, r.Hand.State.IsResult), Is.EqualTo((BoardWait.Pay, false, false)), "it waits, and shows no result");
    }

    [GameData]
    [Test]
    public void TheAnswerShowsOnceAndAgainPaysNothing(
        [Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look, [Values(Upgrade, Unlock, Moves)] int tab)
    {
        var r = Drawn(tab, look);
        Ready(r, tab);
        Press(r, tab);
        r.C.OnPacket(Done(r, tab, 43));
        Assert.That((r.C.Waits, r.Hand.State.IsResult), Is.EqualTo((BoardWait.Pay, false)), "an answer about another item");
        r.C.OnPacket(Done(r, tab));
        r.Hand.Run(.1);
        Assert.That((r.C.Waits, r.Hand.State.IsResult, r.Hand.State.Board.Moment), Is.EqualTo((BoardWait.None, true, SocketMoment.Success)));
        r.Hand.Run(3);
        r.Sent.Clear();
        for (int i = 0; i < 3; i++) if (r.Hand.HasButton) r.Hand.Press();    // again only leads back to the choice
        Assert.That(r.Sent.Any(p => Hex(p) == Hex(Paid(tab)[0])), Is.False, "again pays nothing");
        Stage(r, tab, 41);
        r.Hand.Run(1);
        Assert.That((r.C.Waits, r.Hand.State.IsResult), Is.EqualTo((BoardWait.None, false)));
    }

    [GameData]
    [Test]
    public void ARefusalGivesTheDrawnButtonBack(
        [Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look, [Values(Upgrade, Unlock, Moves, Swap)] int tab)
    {
        var r = Drawn(tab, look);
        Ready(r, tab);
        Press(r, tab);
        foreach (var _ in Paid(tab)) r.C.OnPacket(Refused(0));
        r.Hand.Run(1);
        Assert.That((r.C.Waits, r.Hand.State.IsResult), Is.EqualTo((BoardWait.None, false)));
        Assert.That(r.Hand.Lit, Is.True);
        r.Sent.Clear();
        Press(r, tab);
        Assert.That(Hexes(r.Sent), Is.EqualTo(Hexes(Paid(tab))));
    }

    [GameData]
    [Test]
    public void AnItemThatIsGoneLeavesTheDrawnPage(
        [Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look, [Values(Upgrade, Equips, Unlock, Moves, Swap)] int tab)
    {
        var r = Drawn(tab, look);
        r.Hand.Pick(0, 41);
        Stage(r, tab, 41);
        r.Sent.Clear();
        r.Drop(r.Items[41]);
        r.Hand.Run(.1);
        Assert.That((r.Hand.State.Board.Uid, r.Hand.State.Board.Moment), Is.EqualTo((0L, SocketMoment.Start)));
        Assert.That(r.Hand.Shown(0), Has.No.Member(41L));
        r.Hand.Run(2);
        if (r.Hand.HasButton) r.Hand.Press();
        Assert.That((r.Sent.Count, r.Boxes.Count), Is.EqualTo((0, 0)));
    }

    [GameData]
    [Test]
    public void ThePieceThatIsGoneIsNotPaidWith([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look, [Values(Unlock, Moves, Swap)] int tab)
    {
        var r = Drawn(tab, look);
        Ready(r, tab);
        r.Drop(r.Items[42]);
        r.Hand.Run(2);
        Press(r, tab);
        Assert.That(r.Sent, Is.Empty);
    }

    /// <summary>A question answered after its item is gone sends nothing, and yes given twice sends once.</summary>
    [GameData]
    [Test]
    public void AGemGoesInAndOutOnceForOneYes([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = Drawn(Equips, look);
        r.Hand.Pick(0, 41);
        Assert.That(r.Hand.Shown(1), Is.EquivalentTo(new long[] { 42, 44 }), "the gems that fit");
        r.Hand.Pick(1, 42);
        Assert.That((r.Boxes.Count, r.Sent.Count), Is.EqualTo((1, 0)), "it asks");
        foreach (int no in new[] { 1, 2 })
        {
            r.Answer(no);
            Assert.That(r.Sent, Is.Empty, "no, and closed without an answer");
            r.Hand.Run(1);
            r.Hand.Pick(1, 42);
        }
        var box = r.Boxes[^1];
        r.Answer(0); box.Callback(0, box);
        r.Hand.TakeOut(0);
        foreach (var b in r.Boxes.ToArray()) b.Callback(0, b);
        Assert.That(Hexes(r.Sent), Is.EqualTo(Hexes(new[] { new ItemSocketEquipGemRequest(41, 42, 1) })));
        Assert.That(r.Hand.State.Board.Holes[1].Binding, Is.Empty.Or.Not.EqualTo(r.Hand.State.Board.Holes[0].Binding));
        GemIn(r, 41, 1, 42);
        r.Hand.Run(.1);
        Assert.That((r.C.Waits, Filled(r, 1)), Is.EqualTo((BoardWait.None, true)));
        Assert.That(r.Hand.Shown(1), Is.EqualTo(new long[] { 44 }));

        r.Sent.Clear(); r.Boxes.Clear();
        r.Hand.Run(3);
        r.Hand.TakeOut(1);
        Assert.That((r.Boxes.Count, r.Sent.Count), Is.EqualTo((1, 0)), "it asks for the fee");
        r.Drop(r.Items[41]);
        r.Answer(0);
        Assert.That(r.Sent, Is.Empty, "the item is gone");
    }

    [GameData]
    [Test]
    public void ATakenOffGemComesBackOnlyWithTheAnswer([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look, [Values] bool named)
    {
        var r = Drawn(Equips, look);
        r.Hand.Pick(0, 41);
        r.Hand.Run(2);
        r.Hand.TakeOut(0);
        r.Answer(0);
        Assert.That(Hexes(r.Sent), Is.EqualTo(Hexes(new[] { new ItemSocketUnequipGemRequest(41, 0, 0) })));
        Assert.That(Filled(r, 0), Is.True, "not before the answer");
        GemBack(r, 41, 0, 77, named);
        r.Hand.Run(.1);
        Assert.That((r.C.Waits, Filled(r, 0)), Is.EqualTo((BoardWait.None, false)));
        Assert.That(r.Hand.Shown(1), Is.EquivalentTo(new long[] { 42, 44, 77 }));
    }

    /// <summary>All gems of the source go over, whether the server names the returned gem or not, and the window shows it once at the end.</summary>
    [GameData]
    [Test]
    public void ASwapMovesEveryGemAndShowsOneResult([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look, [Values] bool named)
    {
        var r = Drawn(Swap, look);
        Ready(r, Swap);
        Press(r, Swap);
        for (int next = 0; next < r.Sent.Count; next++)
        {
            Assert.That((r.C.Waits, r.Hand.State.IsResult), Is.EqualTo((BoardWait.Pay, false)), "no result before the last answer");
            int before = r.Sent.Count;
            r.Hand.Run(1);
            Press(r, Swap);
            Assert.That(r.Sent.Count, Is.EqualTo(before), "the button is held");
            if (r.Sent[next] is ItemSocketUnequipGemRequest off) GemBack(r, 41, off.Slot, 70 + off.Slot, named);
            else if (r.Sent[next] is ItemSocketEquipGemRequest on) GemIn(r, 42, on.Slot, on.GemUid);
        }
        r.Hand.Run(.1);
        Assert.That(r.Items[42].Record.Socket.Gems.Count(g => g?.GemId == r.GemId), Is.EqualTo(2));
        Assert.That((r.C.Waits, r.Hand.State.Board.Moment), Is.EqualTo((BoardWait.None, SocketMoment.Success)));
        Assert.That((r.Sent.OfType<ItemSocketUnequipGemRequest>().Count(), r.Sent.OfType<ItemSocketEquipGemRequest>().Count()), Is.EqualTo((2, 2)));
    }

    /// <summary>With a full bag the server gives no gem out and answers with the bag's own message alone.</summary>
    [GameData]
    [Test]
    public void AFullBagGivesTheWindowBack([Values] BoardLook look, [Values(Equips, Swap)] int tab)
    {
        var r = new Rig(tab, look, x => Fill(x, tab));
        if (!r.C.Page.HasRoot) return;                                       // a movie without the swap page
        r.Call(ItemSocketSystemPage.Slot0Call, 0);
        if (tab == Swap) { r.Call(ItemSocketSystemPage.Slot1Call, 0); r.Call(ItemSocketSystemPage.SwapCall); }
        else r.Call(ItemSocketSystemPage.SocketDelCall, 0);
        r.Answer(0);
        int asked = r.Sent.OfType<ItemSocketUnequipGemRequest>().Count();
        Assert.That((asked, r.C.Waits), Is.EqualTo((tab == Swap ? 2 : 1, BoardWait.Pay)));
        for (int i = 0; i < asked; i++) r.C.BagFull();
        r.Hand?.Run(.1);
        Assert.That((r.C.Waits, r.C.Board.Moment, r.Notices.Count), Is.EqualTo((BoardWait.None, SocketMoment.Chosen, 0)), "the bag's message is shown by the bag");
        r.Boxes.Clear();
        r.Call(tab == Swap ? ItemSocketSystemPage.SwapCall : ItemSocketSystemPage.SocketDelCall, 0);
        r.Answer(0);
        Assert.That(r.Sent.OfType<ItemSocketUnequipGemRequest>().Count(), Is.EqualTo(2 * asked));
        r.C.OnPacket(Refused(ItemSocketSystemOp.UnequipGem));
        r.C.OnPacket(Refused(ItemSocketSystemOp.UnequipGem));
        r.Call(ItemSocketSystemPage.Slot1Call, 0);
        r.C.BagFull();
        Assert.That(r.C.Waits, Is.EqualTo(BoardWait.None), "the bag fills up for other reasons too");
    }

    /// <summary>A question does not outlive its window or its page, but it goes over into the next look.</summary>
    [GameData]
    [Test]
    public void AQuestionGoesWithItsWindow([Values] BoardLook look, [Values("close", "turn", "look")] string how)
    {
        var r = new Rig(Equips, look, x => Fill(x, Equips));
        var gone = new System.Collections.Generic.List<MessageBoxData>();
        r.C.CloseBox = gone.Add;
        r.Call(ItemSocketSystemPage.Slot0Call, 0);
        r.Call(ItemSocketSystemPage.SocketDelCall, 0);
        var box = r.Boxes.Single();
        if (how == "turn") { r.C.SelectTab(Upgrade); for (int i = 0; i < 10; i++) r.Player.Tick(); }
        else if (how == "close") r.C.Close();
        else
        {
            var next = new Rig(Equips, look, null, r);
            next.C.CloseBox = gone.Add;
            r.C.Close();
            Assert.That(gone, Is.Empty);
            next.Answer(0);
            Assert.That(next.Sent.OfType<ItemSocketUnequipGemRequest>().Count(), Is.EqualTo(1));
            return;
        }
        Assert.That(gone, Is.EqualTo(new[] { box }));
    }

    /// <summary>The fee items went while the question stood: it asks again with what it costs now.</summary>
    [GameData]
    [Test]
    public void ATakeOffNeverCostsMoreThanItsQuestionSaid([Values] BoardLook look)
    {
        var r = new Rig(Equips, look, x => Fill(x, Equips));
        r.Call(ItemSocketSystemPage.Slot0Call, 0);
        r.Call(ItemSocketSystemPage.SocketDelCall, 0);
        string first = r.Boxes.Single().Msg;
        r.TagCount = 0;
        r.Answer(0);
        Assert.That((r.Sent.OfType<ItemSocketUnequipGemRequest>().Count(), r.Boxes.Count), Is.EqualTo((0, 1)));
        Assert.That(r.Boxes[0].Msg, Is.Not.EqualTo(first));
        r.Answer(0);
        Assert.That((r.Sent.OfType<ItemSocketUnequipGemRequest>().Count(), r.Boxes.Count), Is.EqualTo((1, 0)));
    }

    /// <summary>A scroll opens a socket of the item that is put in: the page shows it, and a gem can go in.</summary>
    [GameData]
    [Test]
    public void ASocketOpenedElsewhereIsShown([Values] BoardLook look)
    {
        var r = new Rig(Equips, look, x => { x.Equip(41, open: 0); x.Gem(42); });
        r.Call(ItemSocketSystemPage.Slot0Call, 0);
        var page = (GemStoneManagePage)r.C.Page;
        Assert.That((page.Sockets.Count(s => !s.Locked), page.Gems.Count), Is.EqualTo((0, 0)));
        r.Items[41].Record.Socket.Gems.Add(null);
        r.C.ItemUpdated(r.Items[41]);
        Assert.That((page.Sockets.Count(s => !s.Locked), page.Sockets.Count, page.Gems.Count, r.C.Board.Hint), Is.EqualTo((1, 3, 1, "")));
        r.Call(ItemSocketSystemPage.Slot1Call, 0);
        r.Answer(0);
        Assert.That(Hexes(r.Sent), Is.EqualTo(Hexes(new[] { new ItemSocketEquipGemRequest(41, 42, 0) })));
    }

    /// <summary>A turned phone or the original look goes on with what is chosen and with a payment that is out, and the look before
    /// hears nothing more.</summary>
    [GameData]
    [Test]
    public void APaymentGoesOverIntoTheNextLook([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook from,
        [Values] BoardLook to, [Values(Upgrade, Unlock, Moves)] int tab, [Values] bool paid)
    {
        var r = Drawn(tab, from);
        Ready(r, tab);
        if (paid) Press(r, tab);
        r.Sent.Clear();
        var next = new Rig(tab, to, null, r);
        r.C.Close();
        next.Hand?.Run(2);
        Assert.That((next.C.Waits, next.Sent.Count, next.C.Board.Uid), Is.EqualTo((paid ? BoardWait.Pay : BoardWait.None, 0, 41L)));
        r.C.OnPacket(Done(r, tab));
        Assert.That(next.C.Waits, Is.EqualTo(paid ? BoardWait.Pay : BoardWait.None), "the closed look takes nothing");
        if (next.Hand is not { } h)
        {
            next.C.OnPacket(Done(next, tab));
            Assert.That(next.C.Waits, Is.EqualTo(BoardWait.None));
            return;
        }
        Assert.That((h.State.Board.Uid, h.State.IsResult, h.Lit), Is.EqualTo((41L, false, !paid)));
        h.Press();
        Assert.That(Hexes(next.Sent), Is.EqualTo(paid ? System.Array.Empty<string>() : Hexes(Paid(tab))));
        next.C.OnPacket(Done(next, tab));
        h.Run(.1);
        Assert.That((next.C.Waits, h.State.Board.Moment), Is.EqualTo((BoardWait.None, SocketMoment.Success)));
    }

    /// <summary>The page turned while a payment is out: the answer still belongs to the page that asked, and no page pays meanwhile.</summary>
    [GameData]
    [Test]
    public void TurningThePageKeepsThePaymentLocked([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = new Rig(Upgrade, look, x => { x.Gem(41); x.Equip(51, gems: 1); });
        r.Hand.Pick(0, 41);
        Stage(r, Upgrade, 41);
        r.Hand.Run(2);
        r.Hand.Press();
        Assert.That(r.C.Waits, Is.EqualTo(BoardWait.Pay));
        r.Sent.Clear();
        r.Hand.Turn(Equips);
        r.Hand.Run(1);
        r.Hand.Pick(0, 51);
        r.Hand.Run(2);
        if (r.Hand.State.Board.Uid == 51) r.Hand.TakeOut(0);
        foreach (var b in r.Boxes.ToArray()) b.Callback(0, b);
        Assert.That(r.Sent, Is.Empty);
        r.C.OnPacket(Done(r, Upgrade));
        r.Hand.Run(.1);
        Assert.That((r.C.Waits, r.Hand.State.IsResult, r.Hand.State.Tab), Is.EqualTo((BoardWait.None, false, Equips)), "the other page shows no result");
    }

    /// <summary>Equipment that comes into the bags brings the gems in its sockets into the upgrade page's list.</summary>
    [GameData]
    [Test]
    public void EquipmentThatComesInBringsItsGems([Values] BoardLook look)
    {
        var r = Drawn(Upgrade, look);
        var page = (GemStoneUpgradePage)r.C.Page;
        int had = page.Gems.Count(g => g != null);
        var it = r.Equip(61, gems: 2);
        r.C.ItemAdded(it);
        r.C.ItemAdded(it);
        Assert.That(page.Gems.Count(g => g != null), Is.EqualTo(had + 2));
        r.Drop(it);
        Assert.That(page.Gems.Count(g => g != null), Is.EqualTo(had));
    }

    [GameData]
    [Test]
    public void TheFeeHasThousandsSeparators([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = new Rig(Equips, look, x => x.Equip(41, gems: 1));
        r.Hand.Pick(0, 41);
        r.Hand.Run(2);
        r.Hand.TakeOut(0);
        var box = r.Boxes[^1];
        if (box.Type != 0x1a) Assert.Ignore("this gem comes off for nothing");
        var digits = System.Text.RegularExpressions.Regex.Matches(box.Msg, @"\d{4,}");
        Assert.That(digits, Is.Empty, box.Msg);
    }

    /// <summary>One gem of a swap refused: the swap ends there without a result, and the gem already out stays in the bag.</summary>
    [GameData]
    [Test]
    public void ASwapWithARefusalEndsWithoutAResult([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = Drawn(Swap, look);
        Ready(r, Swap);
        Press(r, Swap);
        GemBack(r, 41, 0, 70);
        for (int i = 0; i < 4 && r.C.Waits == BoardWait.Pay; i++) r.C.OnPacket(Refused(ItemSocketSystemOp.UnequipGem));
        r.Hand.Run(1);
        Assert.That((r.C.Waits, r.Hand.State.IsResult), Is.EqualTo((BoardWait.None, false)));
        int sent = r.Sent.Count;
        r.Hand.Run(2);
        Assert.That(r.Sent.Count, Is.EqualTo(sent), "nothing follows by itself");
    }

    /// <summary>A gem in the second socket is improved there: the request and the answer name the socket, the first one stays.</summary>
    [GameData]
    [Test]
    public void AGemInTheSecondSocketIsImprovedThere([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = new Rig(Upgrade, look, x => x.Equip(41, max: 3, open: 3, gems: 2));
        var page = (GemStoneUpgradePage)r.C.Page;
        long uid = page.Equipped.First(e => e.Value.Slot == 1).Key;
        r.Hand.Pick(0, uid);
        Assert.That(Hexes(r.Sent), Is.EqualTo(Hexes(new[] { new ItemSocketGemUpgradeRequest(true, 41, 1, uid) })));
        r.C.OnPacket(new ItemSocketSystemPacket(ItemSocketSystemOp.StageGemUpgradeResult) { Uid = 41, Slot = 1, ItemUid = uid, Rate = 30 });
        r.Hand.Run(2);
        r.Sent.Clear();
        r.Hand.Press();
        Assert.That(Hexes(r.Sent), Is.EqualTo(Hexes(new[] { new ItemSocketGemUpgradeRequest(false, 41, 1, uid) })));
        var gems = r.Items[41].Record.Socket.Gems;
        var first = gems[0];
        var better = new SocketGem { GemId = r.Model.Tables.GemstoneUpgrades.Find(r.GemId).NextItemId };
        r.C.OnPacket(new ItemSocketSystemPacket(ItemSocketSystemOp.GemUpgradeResult) { Uid = 41, Slot = 1, ItemUid = uid, Success = true, Gem = better });
        r.Hand.Run(1);
        Assert.That((gems[0], gems[1]?.GemId), Is.EqualTo((first, (int?)better.GemId)));
        Assert.That((r.C.Waits, r.Hand.State.Board.Moment), Is.EqualTo((BoardWait.None, SocketMoment.Success)));
    }

    /// <summary>The second list fills with the first choice and empties with it.</summary>
    [GameData]
    [Test]
    public void TheSecondListFollowsTheFirstChoice([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look, [Values(Equips, Unlock, Moves, Swap)] int tab)
    {
        var r = Drawn(tab, look);
        Assert.That(r.Hand.Shown(1), Is.Empty, "nothing chosen");
        r.Hand.Pick(0, 41);
        Stage(r, tab, 41);
        r.Hand.Run(1);
        Assert.That(r.Hand.Shown(1), Does.Contain(42L).And.No.Member(41L).And.No.Member(0L));
        r.Drop(r.Items[42]);
        Assert.That(r.Hand.Shown(1), Has.No.Member(42L));
        r.Drop(r.Items[41]);
        Assert.That(r.Hand.Shown(1), Is.Empty, "the first is gone");
    }

    [GameData]
    [Test]
    public void ThePadAsksBeforeItPays([Values(Upgrade, Unlock, Moves)] int tab)
    {
        var r = Drawn(tab, BoardLook.Desktop);
        Ready(r, tab);
        r.Hand.PadAsksOnce(() => r.Sent.Count);
        Assert.That(Hexes(r.Sent), Is.EqualTo(Hexes(Paid(tab))));
    }

    [GameData]
    [Test]
    public void EveryPartOfThePhonePagesFits([Values(0, 1, 2)] int screen, [Values(1, 1.5)] double text, [Values(Upgrade, Equips, Unlock, Moves, Swap)] int tab)
    {
        var r = Drawn(tab, BoardLook.Phone, BoardHand.Screens[screen], text);
        var h = r.Hand;
        h.PartsFit("empty");
        h.Pick(0, 41);
        Stage(r, tab, 41);
        h.PartsFit("chosen");
        if (tab is Unlock or Moves or Swap) h.Pick(1, 42);
        h.PartsFit("both");
        if (tab is Equips or Swap) return;
        h.Run(2);
        h.Press();
        h.PartsFit("waiting");
        r.C.OnPacket(Done(r, tab));
        h.Run(3);
        h.PartsFit("done");
    }

    /// <summary>The first piece put in brings the chance in place of the request, also while another one is missing; taken out again,
    /// the page asks again.</summary>
    [GameData]
    [Test]
    public void TheChanceComesWithTheFirstPiece([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = new Rig(Unlock, look, r => { r.Model.Features.Add(0xfd); Fill(r, Unlock); });
        r.Hand.Pick(0, 41);
        Stage(r, Unlock, 41);
        r.Hand.Run(2);
        Assert.That((r.C.Board.EquipNeed, r.Hand.State.Asks), Is.EqualTo((2, true)), "none put in");
        r.Hand.Pick(1, 42);
        Assert.That(r.Hand.State.Asks, Is.False, "one of two");
        r.Hand.Pick(1, 43);
        Assert.That(r.Hand.State.Asks, Is.False, "both");
        r.Hand.Pick(1, 42);
        r.Hand.Pick(1, 43);
        Assert.That(r.Hand.State.Asks, Is.True, "both out again");
    }

    /// <summary>An item that takes no second piece, and one with every socket open, has no empty list of pieces: the page says why.</summary>
    [GameData]
    [Test]
    public void AnUnlockWithoutPiecesHasNoListOfThem([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = new Rig(Unlock, look, r =>
        {
            r.Equip(41, max: 2, open: 2);
            r.Equip(42, max: 2, open: 0).Data.SkinType = 1;
            foreach (long uid in new[] { 43, 44 }) r.Equip(uid, max: 2, open: 0);
        });
        const string help = "$s_itemsocketsystem_socketunlock_msg_ingredient_slots";
        var state = r.Hand.State;
        Assert.That((state.ListShown(1), state.HelpNow), Is.EqualTo((false, help)), "nothing chosen");
        r.Hand.Pick(0, 41);
        r.Hand.Run(2);
        Assert.That((r.C.Board.Notice.Length > 0, state.ListShown(1), state.HelpNow), Is.EqualTo((true, false, help)), "every socket open");
        r.Hand.Pick(0, 42);
        Stage(r, Unlock, 42);
        r.Hand.Run(2);
        Assert.That((state.ListShown(1), state.HelpNow, state.Asks), Is.EqualTo((false, help + "_no", false)), "materials alone");
        var texts = Ms2.Formats.World.GameStrings.FlashTable(packs, "en", LobbyFeatures.LocaleOf(packs));
        Assert.That(texts, Does.ContainKey(help + "_no"), "the data knows the key; its text is empty, so the place stays empty");
        r.Hand.Pick(0, 43);
        Stage(r, Unlock, 43);
        r.Hand.Run(2);
        Assert.That((state.ListShown(1), state.HelpNow), Is.EqualTo((true, (string)null)), "a piece is needed");
    }

    /// <summary>With two pieces to an unlock, the next one starts with none put in and takes two again, of the items that have
    /// as many open sockets as the item has now.</summary>
    [GameData]
    [Test]
    public void TheNextUnlockTakesItsPiecesAnew([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = new Rig(Unlock, look, r => { r.Model.Features.Add(0xfd); foreach (long uid in new[] { 41, 42, 43, 44, 45, 46 }) r.Equip(uid, max: 2, open: uid is 44 or 45 ? 1 : 0); });
        void Round(long a, long b)
        {
            Stage(r, Unlock, 41);
            r.Hand.Run(2);
            r.Hand.Pick(1, a);
            r.Hand.Pick(1, b);
            r.Hand.Run(2);
            r.Sent.Clear();
            r.Hand.Press();
            Assert.That(Hexes(r.Sent), Is.EqualTo(Hexes(new IOutPacket[] { new ItemSocketUnlockRequest(41, new[] { a, b }) })));
        }
        r.Hand.Pick(0, 41);
        Round(42, 43);
        r.Drop(r.Items[42]);
        r.Drop(r.Items[43]);
        r.C.OnPacket(Done(r, Unlock));
        r.Hand.Run(3);
        r.Hand.Press();                                                      // again
        Round(44, 45);
    }

    /// <summary>A piece with a high roll is put in only after its question is answered with yes; any other answer leaves the unlock
    /// without a piece and pays nothing.</summary>
    [GameData]
    [Test]
    public void AValuablePieceIsPutInOnlyAfterItsQuestion([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        const int most = 1_000_000;
        bool found = false;
        var r = new Rig(Unlock, look, r =>
        {
            var t = r.Model.Tables;
            foreach (int id in t.Items.Ids())
            {
                if (t.Items.Get(id) is not { HasSkinType: false, EquipSubtype: 0xc or 0x13 or 0x14, LevelLimit: >= 50 } data) continue;
                for (int stat = 0; stat < 35 && !found; stat++)
                {
                    if (!t.ItemOptions.IsHighRoll(data, 5, stat, 0, most)) continue;
                    r.Equip(41, open: 1, data: data, rarity: 5);
                    var piece = r.Equip(42, open: 1, data: data, rarity: 5);
                    piece.Record.Options.Stat[2][stat] = most;
                    new ItemTooltip(r.Model, 0x20).RemakeHighRollText(piece, out found);
                }
                if (found) break;
            }
        });
        if (!found) Assert.Ignore("no accessory of this data has a high roll");
        r.Hand.Pick(0, 41);
        Stage(r, Unlock, 41);
        r.Hand.Run(2);
        r.Sent.Clear();
        foreach (int no in new[] { 1, 2 })
        {
            r.Hand.Pick(1, 42);
            Assert.That((r.Boxes.Count, r.C.List(1).Picked.Count), Is.EqualTo((1, 0)), "it asks, and nothing is put in yet");
            r.Answer(no);
            r.Hand.Run(1);
            Assert.That(r.C.List(1).Picked, Is.Empty, "not put in");
            r.Hand.Press();
            Assert.That(r.Sent, Is.Empty, "nothing is paid without the piece");
            r.Hand.Run(1);
        }
        r.Hand.Pick(1, 42);
        r.Answer(0);
        r.Hand.Run(1);
        Assert.That(r.C.List(1).Picked.Count, Is.EqualTo(1));
        r.Hand.Press();
        Assert.That(Hexes(r.Sent), Is.EqualTo(Hexes(Paid(Unlock))));
    }

    /// <summary>A gemstone of the last tier shows a notice, and the button, which stays on, only says why nothing happens.</summary>
    [GameData]
    [Test]
    public void AGemOfTheLastTierSaysSoAndPaysNothing([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = new Rig(Upgrade, look, r =>
        {
            var t = r.Model.Tables.GemstoneUpgrades;
            r.Gem(41, t.ItemIds.OrderBy(i => i).First(i => t.IsLastTier(t.Find(i))));
        });
        r.Hand.Pick(0, 41);
        r.Hand.Run(2);
        var s = r.Hand.State;
        Assert.That((s.Board.Notice.Length > 0, s.OtherShown, s.ButtonOn), Is.EqualTo((true, false, true)));
        r.Hand.Press();
        Assert.That((r.Sent.Count, r.Boxes.Count, r.Notices.Count), Is.EqualTo((0, 0, 1)));
    }

    /// <summary>The row of a filled socket shows the gemstone's picture (GetGemStoneName: the upgrade table's IconId), not its name as one.</summary>
    [GameData]
    [Test]
    public void AFilledSocketsRowShowsTheGemstonesPicture()
    {
        var r = new Rig(Unlock, BoardLook.Desktop, r => r.Equip(41, max: 3, open: 2, gems: 1));
        r.Hand.Pick(0, 41);
        Stage(r, Unlock, 41);
        string row = r.Hand.State.Board.Holes[0].Text, icon = r.Model.Tables.GemstoneUpgrades.Find(r.GemId).Icon;
        Assert.That(icon, Does.StartWith("export_socket_"));
        Assert.That(row, Does.Contain("'" + icon + "'").And.Not.Contain("'" + r.Model.Tables.ItemName(r.GemId) + "'"));
    }

    /// <summary>An item with every socket open keeps the lit button of the original; a press says why and pays nothing.</summary>
    [GameData]
    [Test]
    public void AnItemWithEverySocketOpenSaysSoAndPaysNothing([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = new Rig(Unlock, look, r => r.Equip(41, 2, 2));
        r.Hand.Pick(0, 41);
        r.Hand.Run(2);
        var s = r.Hand.State;
        Assert.That((s.Board.Notice.Length > 0, s.ButtonOn), Is.EqualTo((true, true)));
        r.Hand.Press();
        Assert.That((r.Sent.Count, r.Boxes.Count, r.Notices.Count), Is.EqualTo((0, 0, 1)));
    }

    /// <summary>After a swap both of its items stay marked in their lists; every other page ends without a chosen item.</summary>
    [GameData]
    [Test]
    public void OnlyTheSwapKeepsItsMarksOnTheResult([Values(Upgrade, Unlock, Moves, Swap)] int tab)
    {
        var r = Drawn(tab, BoardLook.Desktop);
        Ready(r, tab);
        Press(r, tab);
        if (tab == Swap)
            for (int next = 0; next < r.Sent.Count; next++)
                if (r.Sent[next] is ItemSocketUnequipGemRequest off) GemBack(r, 41, off.Slot, 70 + off.Slot, true);
                else if (r.Sent[next] is ItemSocketEquipGemRequest on) GemIn(r, 42, on.Slot, on.GemUid);
                else Assert.Fail("a request that is not of the swap");
        else r.C.OnPacket(Done(r, tab));
        r.Hand.Run(.1);
        Assert.That(r.Hand.State.IsResult, Is.True);
        var marked = Enumerable.Range(0, r.C.ListCount).SelectMany(l => Enumerable.Range(0, r.C.List(l).Count).Where(i => r.Hand.State.Marked(l, i))
            .Select(i => r.C.ItemAt(SocketWindowState.BindingOf(r.C.List(l), i)).Uid)).ToArray();
        Assert.That(marked, Is.EqualTo(tab == Swap ? new long[] { 41, 42 } : System.Array.Empty<long>()));
    }

    /// <summary>The item an unlock ended with is marked as new in its list, not as the chosen one.</summary>
    [GameData]
    [Test]
    public void AnUnlockedItemIsMarkedAsNew()
    {
        var r = Drawn(Unlock, BoardLook.Desktop);
        Ready(r, Unlock);
        bool New(int i)
        {
            var set = new List<(string, object)>();
            return r.C.SlotMembers(SocketWindowState.BindingOf(r.C.List(0), i), set) && set.Any(m => m.Item1 == "itemNew" && Equals(m.Item2, 1));
        }
        int at = Enumerable.Range(0, r.C.List(0).Count).First(i => r.C.ItemAt(SocketWindowState.BindingOf(r.C.List(0), i)).Uid == 41);
        Assert.That((r.Hand.State.Marked(0, at), New(at)), Is.EqualTo((true, false)));
        Press(r, Unlock);
        r.C.OnPacket(Done(r, Unlock));
        r.Hand.Run(3);
        Assert.That((r.Hand.State.Marked(0, at), New(at)), Is.EqualTo((false, true)));
    }

    /// <summary>The gemstones of the swap page stand in the middle under their item, and its picture is the chosen item's.</summary>
    [GameData]
    [Test]
    public void TheSwapPagePlacesGemstonesByTheirNumber()
    {
        var r = Drawn(Swap, BoardLook.Desktop);
        r.Hand.Pick(0, 41);
        var w = r.Hand.W;
        Assert.That(r.C.ItemAt(w.ChosenBinding)?.Uid, Is.EqualTo(41));
        double left = SocketWindow.SwapHolePlace(w, 0).X, right = SocketWindow.SwapHolePlace(w, 1).X;
        Assert.That((right - left, (left + right) / 2), Is.EqualTo((SocketWindow.SwapHoleStep, SocketWindow.SwapHoleX + 1.5 * SocketWindow.SwapHoleStep)));
    }

    /// <summary>The words beside a locked and an empty socket come from the movie texts, so their key goes to the window.</summary>
    [GameData]
    [Test]
    public void TheWordsOfASocketGoAsTheirKey()
    {
        var r = new Rig(Equips, BoardLook.Desktop, r => r.Equip(41, max: 3, open: 2, gems: 1));
        r.Hand.Pick(0, 41);
        var holes = r.C.Board.Holes;
        Assert.That(holes.Skip(1).Select(h => (h.Locked, h.Text)), Is.EqualTo(new[] {
            (false, "$s_itemsocketsystem_gemstonemanage_msg_socket_empty"), (true, "$s_itemsocketsystem_gemstonemanage_msg_socket_lock") }));
        Assert.That(SocketWindowState.TextOf(holes[2], k => "<" + k + ">"), Is.EqualTo("<$s_itemsocketsystem_gemstonemanage_msg_socket_lock>"));
        Assert.That(SocketWindowState.TextOf(holes[0], _ => "key"), Is.EqualTo(holes[0].Text));
    }

    /// <summary>The drawn window opens as far from the left as the original one: the movie centres by everything in it, and only the
    /// one with the gem swap page reaches past its panel.</summary>
    [GameData]
    [Test]
    public void TheWindowOpensWhereTheOriginalDoes()
    {
        var movie = new Rig(Upgrade).Host;
        var features = movie.Get(movie.Entity, "m_gemStoneSwapPage") is AsObject
            ? new[] { ItemSocketSystemDialogController.TransferFeature, ItemSocketSystemDialogController.SwapFeature } : Array.Empty<int>();
        double Left(BoardLook look)
        {
            var r = new Rig(Upgrade, look, r => Fill(r, Upgrade), features: features);
            return Rt.ToNumber(r.Host.Get(r.Host.Entity, "x"));
        }
        Assert.That(Left(BoardLook.Desktop), Is.EqualTo(Left(BoardLook.Movie)).Within(1.0));
    }

    /// <summary>The bag offers the window for a gemstone as well, and the window then has it on the upgrade page.</summary>
    [GameData]
    [Test]
    public void AGemstoneOpensItsUpgrade([Values] BoardLook look)
    {
        var r = Drawn(Equips, look);
        var offers = new List<BagChange>();
        new InventoryController { BoundModel = r.Model }.Changes(r.Items[42], offers);
        Assert.That(offers, Is.EqualTo(new[] { BagChange.Sockets }));

        r.C.Pick(42);
        Assert.That((r.C.Tab, Hexes(r.Sent)), Is.EqualTo((Upgrade, Hexes(new[] { new ItemSocketGemUpgradeRequest(true, 0, 0xff, 42) }))));
        r.Sent.Clear();
        r.C.Pick(41);
        Assert.That((r.C.Tab, r.Sent.Count), Is.EqualTo((Equips, 0)), "an item shows its own gemstones");
    }

    /// <summary>With the button held the movie still explains every part the mouse comes to; only the pressed part loses its tooltip.</summary>
    [GameData]
    [Test]
    public void TheTooltipsWithAHeldButtonAreTheMovies([Values(Upgrade, Equips, Unlock, Moves, Swap)] int tab)
    {
        // the global client has no swap page: its movie shows no slots there, however the features are set
        if (tab == Swap && LobbyFeatures.LocaleOf(packs) == "NA") tab = Equips;
        var (movie, native) = (Drawn(tab, BoardLook.Movie), Drawn(tab, BoardLook.Desktop));
        HeldTooltips.AreTheMovies(movie.Host, native.Host, native.Hand.Pc, 702, 673);
    }
}
