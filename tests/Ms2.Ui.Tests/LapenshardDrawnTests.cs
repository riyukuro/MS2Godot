using System;
using System.Collections.Generic;
using System.Linq;
using Maple2.PacketLib.Tools;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The drawn lapenshard window, on the desktop and on a phone: a fusion is paid for once, for what the page shows, its answer
/// belongs to what was asked, and nothing shows before it.</summary>
[DataFixture]
public class LapenshardDrawnTests
{
    const int Equip = LapenshardWindowState.Equip, Fusion = LapenshardWindowState.Fusion;
    static readonly PerDataSet<PackSet> packs = new();
    static readonly PerDataSet<MovieSource> movies = new();

    static PackSet Packs()
    {
        if (packs.Value == null)
        {
            packs.Value = TestData.Packs(DataSets.Dir());
            movies.Value = TestData.Movies(packs.Value);
        }
        return packs.Value;
    }

    /// <summary>A lapenshard with a fusion that takes others, crystals and meso, and the lowest lapenshard of its group.</summary>
    static (int Source, int Fodder, LapenshardTable.Row Row) Rows(GameTables t)
    {
        foreach (var id in t.Lapenshards.ItemIds().OrderBy(i => i))
        {
            var row = t.Lapenshards.Get(id);
            if (row.Next == 0 || row.MinCount <= 0 || row.Meso < 1000 || t.Items.Get(id) is not { IsLapenshard: true }) continue;
            int first = t.Lapenshards.FirstItem(row.Group);
            if (first == 0 || first == id || t.Items.Get(first) is not { IsLapenshard: true } || t.Lapenshards.Level(first) >= 2) continue;
            return (id, first, row);
        }
        Assert.Ignore("no lapenshard of this data is fused for meso");
        return default;
    }

    /// <summary>A lapenshard that can be put on, by its kind.</summary>
    static int OfKind(GameTables t, int kind) => t.Lapenshards.ItemIds().OrderBy(i => i).First(id => t.Lapenshards.Mask(id) == kind
        && t.Items.Get(id) is { IsLapenshard: true } d && d.IsJobAllowed(10) && d.IsLevelAllowed(99));

    sealed class Rig
    {
        public LapenshardSystemController C = new();
        public LapenshardUpgradeTabPage Page = new();
        public List<IOutPacket> Sent = new();
        public List<Item> Bag = new();
        public List<MessageBoxData> Boxes = new();
        public List<(int Ms, Action Then)> Timers = new();
        public List<string> Notices = new();
        public long Now;
        public int Crystals = 100_000, Sale;
        public long Mesos = 1_000_000_000;
        public UiModel Model;
        public UiHost Host;
        public LapenshardHand Hand;
        public GameTables Tables => Model.Tables;

        public Rig(BoardLook look, Action<Rig> fill, Rig old = null, PhoneScreen? on = null, double text = 1)
        {
            var tables = GameTables.Shared(Packs(), "en");
            Model = old?.Model ?? new UiModel(tables) { FeatureEnabledByName = f => LobbyFeatures.IsEnabled(Packs(), f), HasLocalPlayer = true };
            if (old == null) { Model.Player.Level = 99; Model.Player.JobGroup = 10; }
            else (Bag, Boxes) = (old.Bag, old.Boxes);
            C.Text = k => k;
            C.Send = p => { Sent.Add(p); return true; };
            C.ShowBox = Boxes.Add;
            C.CloseBox = b => Boxes.Remove(b);
            C.InventoryItems = cat => cat == 0xd ? Bag : Array.Empty<Item>();
            C.CanUseItem = _ => true;
            C.Clock = () => Now;
            C.Later = (ms, then) => Timers.Add((ms, then));
            C.NoticeText += Notices.Add;
            Page.CountItems = (_, _) => Crystals;
            Page.CountByTag = _ => Crystals;
            Page.Mesos = () => Mesos;
            Page.SaleRate = () => Sale;
            C.AddTab(new LapenshardEquipTabPage());
            C.AddTab(Page);
            fill?.Invoke(this);
            if (old != null) C.TakeOver(old.C);
            if (look != BoardLook.Movie) Hand = new LapenshardHand(C, look, on, text);
            var p = Hand?.Player ?? movies.Value.Open(C.Movie, r => r.Budget = 40_000_000).Item2;
            p.StageW = 1280; p.StageH = 720;
            p.Translate = k => k.TrimStart('$');
            Host = new UiHost(p, C, Model);
            Assert.That(Host.Load(), Is.True, "load");
            for (int i = 0; i < 40; i++) p.Tick();
        }

        public Item Give(int id, long uid, uint count = 1)
        {
            var it = Item.Create(Tables.Items, id, 0);
            (it.Uid, it.Count) = (uid, count);
            Bag.Add(it);
            return it;
        }
        public void Wear(params (int, int)[] worn) => Model.Player.Lapenshards.Apply(new LapenshardMessage.Worn(worn));
        /// <summary>The bag changed under the open window.</summary>
        public void Changed(int id) => C.OnBagChanged(id);
        public void Drop(long uid)
        {
            var it = Bag.Find(i => i.Uid == uid);
            Bag.Remove(it);
            Changed(it.ItemId);
        }
        public void Answer(int button) { var b = Boxes[0]; Boxes.RemoveAt(0); b.Callback(button, b); }
    }

    /// <summary>11 is to be fused, 12 and 13 go into it.</summary>
    static void Fill(Rig r)
    {
        var x = Rows(r.Tables);
        r.Give(x.Source, 11);
        r.Give(x.Fodder, 12, (uint)x.Row.MinCount + 3);
        r.Give(x.Fodder, 13, (uint)x.Row.MinCount);
    }

    static Rig Drawn(BoardLook look) => new(look, Fill);

    /// <summary>Puts in what a fusion needs, up to the button that pays.</summary>
    static void Ready(Rig r, long key = 11)
    {
        if (r.Hand.State.Tab != Fusion) r.Hand.Turn(Fusion);
        r.Hand.Run(1);
        r.Hand.Pick(0, key);
        r.C.OnPacket(new LapenshardMessage.Preview(4250));
        r.Hand.Run(1);
        r.Hand.Pick(1, 12);
        r.Hand.Run(1);
        r.Sent.Clear();
    }

    static LapenshardUpgrade Paid(Rig r, int sale = 0) => new(11, Rows(r.Tables).Source, 0, new[] { (12L, Rows(r.Tables).Row.MinCount) }, sale);
    static LapenshardMessage.UpgradeResult Done(Rig r, bool success = true, long uid = 0) => new(uid, Rows(r.Tables).Source, 0, success);
    static string[] Hexes(IEnumerable<IOutPacket> sent) => sent.Select(p =>
    {
        var w = new ByteWriter();
        p.Write(w);
        return p.Op + " " + Convert.ToHexString(w.Buffer.AsSpan(0, w.Length).ToArray());
    }).ToArray();
    static void SentIs(Rig r, params IOutPacket[] want) => Assert.That(Hexes(r.Sent), Is.EqualTo(Hexes(want)));

    /// <summary>The window opens where the original's does: that one is centred by the height of its movie, which is more than its picture.</summary>
    [GameData]
    [Test]
    public void TheWindowOpensWhereTheOriginalDoes()
    {
        var (x, y) = new Rig(BoardLook.Movie, null).C.OpenPosition();
        var (ourX, ourY) = new Rig(BoardLook.Desktop, null).C.OpenPosition();
        Assert.That(ourY, Is.EqualTo(y).Within(0.6), "from the top");
        Assert.That(ourX, Is.EqualTo(x).Within(0.6), "from the left");
    }

    [GameData]
    [Test]
    public void ADoubleClickOnTheButtonPaysOnce([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = Drawn(look);
        Ready(r);
        Assert.That(r.Hand.Lit, Is.True, "the button is lit");
        r.Hand.Press(); r.Hand.Press();
        r.Now = 3_600_000;
        r.Hand.Run(2);
        r.Hand.Press();
        Assert.That(r.Page.SendMode3(r.Bag[^1]), Is.False, "nothing else goes in while the fusion is out");
        SentIs(r, Paid(r));
        Assert.That((r.C.Waits, r.Hand.Lit, r.Hand.State.IsResult), Is.EqualTo((BoardWait.Pay, false, false)), "it waits, and shows no result");
    }

    [GameData]
    [Test]
    public void TheAnswerShowsOnceAndAgainPaysNothing([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look, [Values] bool success)
    {
        var r = Drawn(look);
        Ready(r);
        r.Hand.Press();
        r.C.OnPacket(Done(r, success, 77));
        r.C.OnPacket(new LapenshardMessage.UpgradeResult(0, Rows(r.Tables).Fodder, 0, success));
        Assert.That((r.C.Waits, r.Hand.State.IsResult), Is.EqualTo((BoardWait.Pay, false)), "answers about other lapenshards");
        r.C.OnPacket(Done(r, success));
        r.Hand.Run(.5);
        var moment = success ? LapenMoment.Success : LapenMoment.Fail;
        Assert.That((r.C.Waits, r.Hand.State.Board.Moment, r.Hand.State.Told, r.Hand.Lit), Is.EqualTo((BoardWait.None, moment, false, false)), "the work runs");
        Assert.That(r.C.ItemAt(r.Hand.State.ResultBinding).ItemId, Is.EqualTo(Rows(r.Tables).Source), "the film does not tell before its time");
        Assert.That(r.Hand.State.ResultName, Does.Contain(r.Tables.ItemName(Rows(r.Tables).Source)));
        r.Hand.Run(4);
        Assert.That((r.Hand.State.Told, r.Hand.Lit), Is.EqualTo((true, true)));
        int id = r.C.ItemAt(r.Hand.State.ResultBinding).ItemId;
        Assert.That(r.Hand.State.ResultName, Is.EqualTo(r.Hand.State.Board.Name));
        Assert.That(id, Is.EqualTo(success ? Rows(r.Tables).Row.Next : Rows(r.Tables).Source), "what came of it");
        r.C.OnPacket(Done(r, success));
        r.Sent.Clear();
        r.Hand.Press(); r.Hand.Press();
        r.Hand.Run(1);
        r.Hand.Press();
        Assert.That((r.Sent.Count, r.Hand.State.Board.Moment), Is.EqualTo((0, LapenMoment.Start)), "again is an empty page");
    }

    /// <summary>A result that was told stays told: a lapenshard picked up or put on beside it does not run the film again.</summary>
    [GameData]
    [Test]
    public void TheFilmOfAResultRunsOnce([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look, [Values] bool success, [Values] bool worn)
    {
        var r = Drawn(look);
        Ready(r);
        r.Hand.Press();
        r.C.OnPacket(Done(r, success));
        r.Hand.Run(4.5);
        Assert.That((r.Hand.State.Told, r.Hand.Lit), Is.EqualTo((true, true)));
        var board = r.Hand.State.Board;
        if (worn) r.Wear((0, Rows(r.Tables).Fodder)); else r.Give(Rows(r.Tables).Fodder, 991);
        r.Changed(Rows(r.Tables).Fodder);
        r.Hand.Run(.1);
        Assert.That((r.Hand.State.Told, r.Hand.Lit, r.Hand.State.Board), Is.EqualTo((true, true, board)));
        r.Hand.Press();
        Assert.That(r.Hand.State.Board.Moment, Is.EqualTo(LapenMoment.Start), "again is an empty page");
    }

    /// <summary>While the fusion is out and while its film runs, nothing that comes into the bag and no choice moves the page.</summary>
    [GameData]
    [Test]
    public void NothingMovesThePageUntilTheFilmHasTold([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look, [Values] bool success, [Values] bool answered)
    {
        var r = Drawn(look);
        r.Give(Rows(r.Tables).Source, 14);
        Ready(r);
        r.Hand.Press();
        if (answered) { r.C.OnPacket(Done(r, success)); r.Hand.Run(.5); }
        r.Sent.Clear();
        var board = r.Hand.State.Board;
        r.C.ChooseItem(0, 14);
        r.Give(Rows(r.Tables).Source, 15);
        r.Changed(Rows(r.Tables).Source);
        Assert.That((r.Sent.Count, r.Hand.State.Board), Is.EqualTo((0, board)));
        if (!answered) r.C.OnPacket(Done(r, success));
        r.Hand.Run(4.5);
        Assert.That((r.Hand.State.Told, r.Hand.State.Board.Moment), Is.EqualTo((true, success ? LapenMoment.Success : LapenMoment.Fail)));
    }

    /// <summary>A server that refuses without a word: the button comes back, and the wait of the first request does not end the second.</summary>
    [GameData]
    [Test]
    public void ARefusalWithoutAWordGivesTheButtonBack([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = Drawn(look);
        Ready(r);
        r.Hand.Press();
        Assert.That(r.Timers.Single().Ms, Is.EqualTo(LapenshardSystemController.RefusalMs));
        r.Timers[0].Then();
        r.Hand.Run(1);
        Assert.That((r.C.Waits, r.Hand.Lit, r.Hand.State.Board.Moment), Is.EqualTo((BoardWait.None, true, LapenMoment.Chosen)));
        r.Sent.Clear();
        r.Hand.Press();
        SentIs(r, Paid(r));
        r.Timers[0].Then();
        Assert.That(r.C.Waits, Is.EqualTo(BoardWait.Pay), "the first one's time is over already");
    }

    /// <summary>What goes into the fusion leaves the page when it is sold, locked or too few; the lapenshard itself empties it.</summary>
    [GameData]
    [Test]
    public void WhatIsGoneFromTheBagLeavesThePage([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look, [Values("sold", "locked", "fewer", "source")] string how)
    {
        var r = Drawn(look);
        Ready(r);
        var given = r.Bag.Find(i => i.Uid == 12);
        if (how == "sold") r.Drop(12);
        else if (how == "source") r.Drop(11);
        else
        {
            if (how == "locked") given.LockState = 1; else given.Count = 1;
            r.Changed(given.ItemId);
        }
        r.Hand.Run(1);
        Assert.That(r.C.List(1).Picked ?? Array.Empty<int>(), Is.Empty);
        Assert.That(r.Hand.State.Board.Moment, Is.EqualTo(how == "source" ? LapenMoment.Start : LapenMoment.Chosen));
        r.Hand.Press();
        r.Hand.Run(1);
        Assert.That(r.Sent.OfType<LapenshardUpgrade>(), Is.Empty);
        if (how == "source") { Assert.That(r.Hand.Shown(0), Has.No.Member(11L)); return; }
        r.Sent.Clear();
        r.Hand.Pick(1, 13);
        r.Hand.Run(1);
        r.Sent.Clear();
        r.Hand.Press();
        SentIs(r, new LapenshardUpgrade(11, Rows(r.Tables).Source, 0, new[] { (13L, Rows(r.Tables).Row.MinCount) }, 0));
    }

    /// <summary>An offer that began under the open page: the press shows the new counts and pays nothing, the next one pays them.</summary>
    [GameData]
    [Test]
    public void AChangedOfferIsShownBeforeItIsPaid([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look, [Values] bool told)
    {
        var r = Drawn(look);
        Ready(r);
        var before = r.Hand.State.Board;
        r.Sale = 50;
        if (told) r.C.OnSaleChanged();
        else { r.Hand.Press(); r.Hand.Run(1); }
        Assert.That(r.Sent.OfType<LapenshardUpgrade>(), Is.Empty);
        Assert.That(r.Hand.State.Board, Is.Not.SameAs(before));
        if (r.Tables.Lapenshards.Get(Rows(r.Tables).Source) is { } row && LapenshardTable.Scaled(row, 50).Zip(LapenshardTable.Scaled(row, 0)).Any(p => p.First.Count != p.Second.Count))
            Assert.That(r.Hand.State.Board.Lines.Select(l => l.Text), Is.Not.EqualTo(before.Lines.Select(l => l.Text)));
        Assert.That(r.C.List(1).Picked.Count, Is.EqualTo(1), "what was put in stays");
        r.Sent.Clear();
        r.Hand.Press();
        SentIs(r, Paid(r, 50));
    }

    /// <summary>A pad question that was open while anything of the fusion changed does nothing.</summary>
    [GameData]
    [Test]
    public void AnAnswerToAnOldBoardPaysNothing()
    {
        var r = Drawn(BoardLook.Desktop);
        Ready(r);
        var f = PadWalk.On(r.Hand.Pc);
        Assert.That(f.StandOn((int)LapenPart.Submit, 0), Is.True);
        f.Act(PadAct.Confirm);
        r.Crystals = 200_000;
        r.Changed(r.Bag[1].ItemId);
        f.Move(0, 1); f.Act(PadAct.Confirm);
        Assert.That(r.Sent.OfType<LapenshardUpgrade>(), Is.Empty);
    }

    [GameData]
    [Test]
    public void ThePadAsksBeforeItPays()
    {
        var r = Drawn(BoardLook.Desktop);
        Ready(r);
        r.Hand.PadAsksOnce(() => r.Sent.Count);
        SentIs(r, Paid(r));
    }

    /// <summary>The pad's yes counts when something else came into the bag under the question, and not when what was asked about has changed.</summary>
    [GameData]
    [Test]
    public void ThePadsYesIsForWhatWasAskedAbout([Values] bool changed)
    {
        var r = Drawn(BoardLook.Desktop);
        Ready(r);
        var f = PadWalk.On(r.Hand.Pc);
        Assert.That(f.StandOn((int)LapenPart.Submit, 0), Is.True);
        f.Act(PadAct.Confirm);
        if (changed) r.C.OnPacket(new LapenshardMessage.Preview(9000));
        else
        {
            r.Give(Rows(r.Tables).Fodder, 991);
            r.Changed(Rows(r.Tables).Fodder);
        }
        r.Hand.Run(.1);
        Assert.That(f.Menu.Open, Is.True);
        r.Sent.Clear();
        f.Move(0, 1);
        f.Act(PadAct.Confirm);
        if (changed) Assert.That(r.Sent, Is.Empty); else SentIs(r, Paid(r));
    }

    /// <summary>A turned phone or the original look goes on with what is put in and with a fusion that is out.</summary>
    [GameData]
    [Test]
    public void AFusionGoesOverIntoTheNextLook([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook from, [Values] BoardLook to, [Values] bool paid)
    {
        var r = Drawn(from);
        Ready(r);
        if (paid) r.Hand.Press();
        var next = new Rig(to, null, r);
        r.C.Close();
        next.Hand?.Run(2);
        Assert.That((next.C.Waits, next.C.CurrentTab, next.Sent.OfType<LapenshardUpgrade>().Count()), Is.EqualTo((paid ? BoardWait.Pay : BoardWait.None, Fusion, 0)));
        r.C.OnPacket(Done(r));
        Assert.That(next.C.Waits, Is.EqualTo(paid ? BoardWait.Pay : BoardWait.None), "the closed look takes nothing");
        if (next.Hand is not { } h)
        {
            next.C.OnPacket(Done(next));
            Assert.That(next.C.Waits, Is.EqualTo(BoardWait.None));
            return;
        }
        Assert.That((h.State.Board.Key, h.State.IsResult, h.Lit), Is.EqualTo((11L, false, !paid)));
        next.Sent.Clear();
        h.Press();
        SentIs(next, paid ? Array.Empty<IOutPacket>() : new IOutPacket[] { Paid(r) });
        next.C.OnPacket(Done(next));
        h.Run(.1);
        Assert.That((next.C.Waits, h.State.Board.Moment), Is.EqualTo((BoardWait.None, LapenMoment.Success)));
    }

    /// <summary>The page turned while a fusion is out: nothing is put on or taken off meanwhile, and the answer is there on the way back.</summary>
    [GameData]
    [Test]
    public void TurningThePageKeepsTheFusionLocked([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = new Rig(look, x => { x.Wear((1, OfKind(x.Tables, 1))); Fill(x); });
        Ready(r);
        r.Hand.Press();
        r.Sent.Clear();
        r.Hand.Turn(Equip);
        r.Hand.Run(1);
        r.Hand.TakeOff(0);
        r.Hand.Run(1);
        r.Hand.PutOn(r.Hand.Shown(0)[0]);
        Assert.That((r.Sent.Count, r.C.Waits), Is.EqualTo((0, BoardWait.Pay)));
        r.C.OnPacket(Done(r));
        r.Hand.Run(1);
        Assert.That((r.C.Waits, r.Hand.State.Tab, r.Hand.State.IsResult), Is.EqualTo((BoardWait.None, Equip, false)), "the other page shows no result");
        r.Hand.Turn(Fusion);
        r.Hand.Run(1);
        Assert.That(r.Hand.State.Board.Moment, Is.EqualTo(LapenMoment.Success), "it stands there as it ended");
        r.Sent.Clear();
        r.Hand.Press();
        r.Hand.Run(1);
        Assert.That(r.Sent.OfType<LapenshardUpgrade>(), Is.Empty);
    }

    /// <summary>A worn lapenshard is fused by its slot; the server says what is worn before it says how it went.</summary>
    [GameData]
    [Test]
    public void AWornLapenshardIsFusedInItsSlot([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look, [Values] bool success)
    {
        var r = new Rig(look, x => { x.Wear((3, Rows(x.Tables).Source)); Fill(x); });
        int id = Rows(r.Tables).Source;
        Ready(r, -id);
        r.Hand.Press();
        SentIs(r, new LapenshardUpgrade(0, id, 3, new[] { (12L, Rows(r.Tables).Row.MinCount) }, 0));
        var worn = new LapenshardMessage.Worn(new[] { (3, success ? Rows(r.Tables).Row.Next : id) });
        r.Model.Player.Lapenshards.Apply(worn);
        r.C.OnPacket(worn);
        r.Hand.Run(1);
        Assert.That((r.C.Waits, r.Hand.Lit), Is.EqualTo((BoardWait.Pay, false)));
        r.C.OnPacket(new LapenshardMessage.UpgradeResult(0, id, 3, success));
        r.Hand.Run(4);
        Assert.That((r.C.Waits, r.Hand.State.Board.Moment), Is.EqualTo((BoardWait.None, success ? LapenMoment.Success : LapenMoment.Fail)));
        Assert.That(r.Hand.Shown(0).Contains(-id), Is.EqualTo(!success), "the list is what is worn now");
    }

    [GameData]
    [Test]
    public void PuttingOnAndTakingOffAskOnce([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = new Rig(look, x => { x.Wear((1, OfKind(x.Tables, 1))); x.Give(OfKind(x.Tables, 2), 21); x.Give(OfKind(x.Tables, 4), 22); });
        r.Hand.Run(1);
        r.Hand.PutOn(21); r.Hand.PutOn(21);
        r.Hand.Run(1);
        r.Hand.PutOn(22);
        r.Hand.TakeOff(0);
        Assert.That(r.C.SendLapenshard(2, 22), Is.False, "one request at a time");
        SentIs(r, new LapenshardEquip(3, 21));
        r.Model.Player.Lapenshards.Apply(new LapenshardMessage.Equipped(3, OfKind(r.Tables, 2)));
        r.Bag.RemoveAll(i => i.Uid == 21);
        r.C.OnPacket(new LapenshardMessage.Equipped(3, OfKind(r.Tables, 2)));
        r.Hand.Run(1);
        Assert.That((r.Hand.State.IsWorn(2), r.Hand.Shown(0)), Is.EqualTo((true, new[] { 22L })));
        r.Sent.Clear();
        r.Hand.TakeOff(0); r.Hand.TakeOff(0);
        SentIs(r, new LapenshardUnequip(1));
        r.Now += LapenshardSystemController.EquipMs + 1;                     // refused without a word
        r.Hand.Run(1);
        r.Hand.TakeOff(0);
        SentIs(r, new LapenshardUnequip(1), new LapenshardUnequip(1));
    }

    /// <summary>On the phone a picked lapenshard lights the slots of its colour, and a tap on one puts it there.</summary>
    [GameData]
    [Test]
    public void APickedLapenshardGoesOnTheSlotThatIsTapped()
    {
        var r = new Rig(BoardLook.Phone, x => { x.Give(OfKind(x.Tables, 2), 21); x.Give(OfKind(x.Tables, 4), 22); });
        r.Hand.Run(1);
        r.Hand.TapItem(21);
        Assert.That(Enumerable.Range(0, 6).Select(r.Hand.State.IsLit), Is.EqualTo(new[] { false, false, true, true, false, false }));
        r.Hand.TapSlot(4);
        Assert.That(r.Sent, Is.Empty, "a slot of another colour");
        r.Hand.TapSlot(3);
        SentIs(r, new LapenshardEquip(4, 21));
        r.Drop(21);
        r.Hand.Run(1);
        Assert.That((r.Hand.P.Picked, r.Hand.State.LitKind), Is.EqualTo((0L, 0)), "it left the bag");
    }

    /// <summary>One of a pile is put on: the pile is picked no more, so a tap on the slot shows what is worn and does not put on the next.</summary>
    [GameData]
    [Test]
    public void OneOfAPileGoesOnOnce()
    {
        int id = 0;
        var r = new Rig(BoardLook.Phone, x => x.Give(id = OfKind(x.Tables, 1), 21, 3));
        r.Hand.Run(1);
        r.Hand.PutOn(21);
        SentIs(r, new LapenshardEquip(1, 21));
        r.Bag[0].Count = 2;
        r.Changed(id);
        r.Hand.Run(.1);
        Assert.That(r.Hand.P.Picked, Is.EqualTo(21L), "the bag alone says nothing about the slot");
        r.Wear((1, id));
        r.C.OnPacket(new LapenshardMessage.Equipped(1, id));
        r.Hand.Run(1);
        Assert.That(r.Hand.P.Picked, Is.Zero);
        r.Sent.Clear();
        r.Hand.TapSlot(0);
        Assert.That((r.Sent.Count, r.Hand.P.Picked), Is.EqualTo((0, -1L)));
    }

    /// <summary>An improved lapenshard goes into a fusion only after its question; the question goes with the window, the page and the
    /// lapenshard it is about, and over into the next look.</summary>
    [GameData]
    [Test]
    public void AnImprovedLapenshardIsGivenOnlyAfterItsQuestion([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look, [Values("no", "yes", "close", "turn", "gone", "look")] string how)
    {
        var r = new Rig(look, x => { Fill(x); x.Give(Rows(x.Tables).Source, 14); });
        if (r.Tables.Lapenshards.Level(Rows(r.Tables).Source) < 2) Assert.Ignore("the lapenshard is of the first level");
        r.Hand.Turn(Fusion);
        r.Hand.Run(1);
        r.Hand.Pick(0, 11);
        r.Hand.Run(1);
        r.Hand.Pick(1, 14);
        Assert.That((r.Boxes.Count, r.C.List(1).Picked.Count), Is.EqualTo((1, 0)), "it asks first");
        switch (how)
        {
            case "yes" or "no":
                r.Answer(how == "yes" ? 0 : 1);
                Assert.That(r.C.List(1).Picked.Count, Is.EqualTo(how == "yes" ? 1 : 0));
                return;
            case "close": r.C.Close(); break;
            case "turn": r.Hand.Turn(Equip); break;
            case "gone": r.Drop(11); break;
            default:
                var next = new Rig(look, null, r);
                r.C.Close();
                Assert.That(r.Boxes.Count, Is.EqualTo(1));
                r.Answer(0);
                Assert.That(next.C.List(1).Picked.Count, Is.EqualTo(1));
                return;
        }
        Assert.That(r.Boxes, Is.Empty);
    }

    [GameData]
    [Test]
    public void TheFeeIsTheTablesWithThousandsSeparators([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = Drawn(look);
        Ready(r);
        string fee = PhoneMarkup.Text(r.Hand.State.Board.Fee);
        Assert.That(System.Text.RegularExpressions.Regex.IsMatch(fee, @"\d{4,}"), Is.False, fee);
        Assert.That(new string(fee.Where(char.IsDigit).ToArray()), Is.EqualTo(Rows(r.Tables).Row.Meso.ToString()));
        Assert.That(r.Hand.State.Board.Chance, Does.Contain("42.50"));
        r.Mesos = 0;
        r.Hand.Press();
        Assert.That(r.Sent, Is.Empty, "too little meso");
    }

    [GameData]
    [Test]
    public void TheChanceIsNotAnotherLapenshards([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = Drawn(look);
        Ready(r);
        r.Hand.Pick(0, r.Hand.Shown(0).First(k => k != 11));
        r.Hand.Run(1);
        Assert.That(r.Hand.State.Board.Chance, Is.Empty, "the server has not said it yet");
    }

    /// <summary>A lapenshard of the last tier is in no list of the fusion page.</summary>
    [GameData]
    [Test]
    public void OnlyWhatCanBeFusedIsListed([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = new Rig(look, x =>
        {
            Fill(x);
            x.Give(x.Tables.Lapenshards.ItemIds().OrderBy(i => i).First(i => !x.Tables.Lapenshards.HasUpgrade(i) && x.Tables.Items.Get(i) is { IsLapenshard: true }), 31);
        });
        r.Hand.Turn(Fusion);
        r.Hand.Run(1);
        Assert.That(r.Hand.Shown(0), Does.Contain(11L).And.No.Member(31L));
        Assert.That(r.Hand.Shown(1), Is.Empty);
        r.Hand.Pick(0, 11);
        r.Hand.Run(1);
        Assert.That(r.Hand.Shown(1), Does.Contain(12L).And.Contain(13L).And.No.Member(11L));
    }

    [GameData]
    [Test]
    public void EveryPartOfThePhonePagesFits([Values(0, 1, 2)] int screen, [Values(1, 1.5)] double text)
    {
        var r = new Rig(BoardLook.Phone, x => { x.Wear((1, OfKind(x.Tables, 1)), (3, OfKind(x.Tables, 2))); Fill(x); }, null, BoardHand.Screens[screen], text);
        var h = r.Hand;
        h.PartsFit("equip");
        h.TapSlot(0);
        h.PartsFit("a worn one");
        h.TapItem(11);
        h.PartsFit("one of the bag");
        h.Turn(Fusion);
        h.PartsFit("empty");
        Ready(r);
        h.PartsFit("both");
        h.Press();
        h.Run(1);
        h.PartsFit("waiting");
        r.C.OnPacket(Done(r));
        h.Run(4);
        h.PartsFit("done");
    }

    /// <summary>The name in the film of a result is as large as a small text of the phone, whatever the film is scaled to, and stays in it.</summary>
    [GameData]
    [Test]
    public void TheNameInTheFilmCanBeRead([Values(0, 1, 2)] int screen)
    {
        var r = new Rig(BoardLook.Phone, Fill, null, BoardHand.Screens[screen]);
        Ready(r);
        var (box, _, _, scale) = r.Hand.P.FilmPlace;
        var (letters, room) = r.Hand.P.FilmName;
        Assert.That(letters * scale, Is.EqualTo(r.Hand.P.Kit.M.Small).Within(0.01));
        Assert.That(room * scale, Is.InRange(box.W * 0.8, box.W - 2));
    }

    /// <summary>The lapenshard and what it becomes stand in two rows alike: large text makes both names larger, on one line or on two.</summary>
    [GameData]
    [Test]
    public void BothNamesOfAFusionAreOfOneSize([Values(0, 1, 2)] int screen, [Values(1, 1.5)] double text)
    {
        var r = new Rig(BoardLook.Phone, Fill, null, BoardHand.Screens[screen], text);
        Ready(r);
        var parts = r.Hand.P.Item.Parts;
        (int Lines, double Size) Of(string row)
        {
            var names = parts.Where(p => p.Name.StartsWith(row)).SelectMany(p => p.Texts).ToList();
            Assert.That(names, Is.Not.Empty, row);
            return (names.Count, names[0].Size);
        }
        var (from, to) = (Of("item head "), Of("result 0 name "));
        Assert.That(from.Lines, Is.EqualTo(to.Lines), "lines");
        // one line of the head may be the title's size, the slots of the two rows are not quite as high
        Assert.That(from.Size, Is.EqualTo(to.Size).Within(to.Size / 8 + 1));
    }

    /// <summary>Esc and Back close the window, and nothing is counted in a window at rest.</summary>
    [GameData]
    [Test]
    public void AWindowAtRestCountsNothing([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = Drawn(look);
        Ready(r);
        r.Hand.Run(2);
        Assert.That(r.Hand.Pc != null ? r.Hand.W.Counting : r.Hand.P.Counting, Is.False);
        Assert.That(r.C.EscapeKey(), Is.True);
    }

    /// <summary>The bag offers the window for a lapenshard, which is then picked on the page of what is worn: a phone says there what
    /// can be done with it.</summary>
    [GameData]
    [Test]
    public void ALapenshardOfTheBagOpensTheWindow([Values(BoardLook.Desktop, BoardLook.Phone)] BoardLook look)
    {
        var r = Drawn(look);
        Ready(r);
        var offers = new List<BagChange>();
        new InventoryController { BoundModel = r.Model }.Changes(r.Bag[0], offers);
        Assert.That(offers, Is.EqualTo(r.Model.IsFeatureEnabled(LapenshardSystemController.FeatureId) ? new[] { BagChange.Lapenshard } : Array.Empty<BagChange>()));
        Assert.That(InventoryController.ChangeCall(BagChange.Lapenshard), Is.EqualTo("onClickLapenshard"));
        r.Sent.Clear();
        r.C.Pick(r.Bag[0].Uid);
        r.Hand.Run(.5);
        Assert.That((r.C.CurrentTab, r.Sent.Count), Is.EqualTo((Equip, 0)), "nothing is sent by that");
        if (look == BoardLook.Phone) Assert.That(r.Hand.P.Picked, Is.EqualTo(r.Bag[0].Uid));
    }

    /// <summary>With the button held the movie still explains every part the mouse comes to; only the pressed part loses its tooltip.</summary>
    [GameData]
    [Test]
    public void TheTooltipsWithAHeldButtonAreTheMovies()
    {
        Rig Of(BoardLook look) { var r = new Rig(look, Fill); return r; }
        var (movie, native) = (Of(BoardLook.Movie), Of(BoardLook.Desktop));
        HeldTooltips.AreTheMovies(movie.Host, native.Host, native.Hand.Pc, 930, 648);
    }
}
