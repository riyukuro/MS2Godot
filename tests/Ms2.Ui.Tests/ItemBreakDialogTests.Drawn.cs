using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The dismantle and the donation window as the engine draws them and as the phone's page, over the real controller and manager.</summary>
public partial class ItemBreakDialogTests
{
    /// <summary>One session's manager and bag, and the window over them in any look.</summary>
    sealed class Drawn
    {
        public readonly ItemBreakManager M = new();
        public readonly List<IOutPacket> Sent = new();
        public readonly List<MessageBoxData> Boxes = new();
        /// <summary>The boxes on the screen.</summary>
        public readonly List<MessageBoxData> Shown = new();
        /// <summary>The manager's boxes that were taken back.</summary>
        public readonly List<MessageBoxData> Back = new();
        public readonly List<string> Said = new();
        public readonly Dictionary<long, Item> Inv = new();
        public readonly ItemBook Book = new() { TabOf = _ => 0, BaseSlots = _ => 48 };
        public readonly UiModel Model;
        public ItemBreakDialogController C;
        public BreakHand Hand;
        public string Typed = "";
        readonly bool donation;
        public PhoneScreen? Screen;
        public double Text = 1;
        Action unload;

        public Drawn(BoardLook look, bool donation = false, PhoneScreen? on = null, double text = 1)
        {
            Packs();
            (this.donation, Screen, Text) = (donation, on, text);
            Model = new UiModel(GameTables.Shared(packs, "en")) { HasLocalPlayer = true };
            M.Send = Sent.Add;
            M.Find = u => Inv.GetValueOrDefault(u);
            M.ShowBox = Boxes.Add;
            M.CloseBox = Back.Add;
            M.InputText = _ => Typed;
            M.NoticeId = (id, _) => Said.Add($"{id:x}");
            M.NoticeKey = Said.Add;
            M.NoticeCount = (id, _, _) => Said.Add($"{id:x}");
            int id = Enumerable.Range(11300001, 2000).First(i => !string.IsNullOrEmpty(Model.Tables.ItemName(i)) && Model.Tables.Items.Get(i) is { EnableBreak: not 0, HasSkinType: false });
            for (int i = 1; i <= 6; i++) Add(i, id, 1, 1);
            Open(look, null);
            Sent.Clear();
        }

        public Item Add(long uid, int id, int rarity, int count)
        {
            var it = Item.Create(Model.Tables.Items, id, rarity);
            (it.Uid, it.Rarity, it.Slot) = (uid, rarity, (int)uid - 1);
            it.SetCountClamped(count);
            it.Record = new EquipItem { Id = id, Uid = uid, InventorySlot = (short)(uid - 1), Amount = count, Rarity = rarity };
            Inv[uid] = it;
            Book.Apply(new ItemMessage.Add(it.Record));
            return it;
        }

        /// <summary>A stack of something that can be taken apart.</summary>
        public Item Stack(long uid, int count) => Add(uid, Enumerable.Range(40200001, 100000).First(i => !string.IsNullOrEmpty(Model.Tables.ItemName(i))
            && Model.Tables.Items.Get(i) is { EnableBreak: not 0, IsStackable: true, HasSkinType: false }), 1, count);

        void Open(BoardLook look, ItemBreakDialogController.Held held)
        {
            C = new ItemBreakDialogController(donation) { Mgr = M, ShowData = d => { Boxes.Add(d); Shown.Add(d); }, BoxShown = Shown.Contains, CloseBox = d => Shown.Remove(d), ChatLine = (t, _) => Said.Add(t), TakeOver = held };
            Hand = look == BoardLook.Movie ? null : new BreakHand(C, look, Screen, Text);
            var p = Hand?.Player ?? src.Open(C.Movie, r => r.Budget = 20_000_000).Player;
            (p.StageW, p.StageH) = (1280, 720);
            p.Translate = k => k.TrimStart('$');
            var host = new UiHost(p, C, Model);
            Assert.That(host.Load(), Is.True);
            for (int i = 0; i < 5; i++) p.Tick();
            var hand = Hand;
            unload = () => { host.Unload(); hand?.Pc?.Release(); hand?.Page?.Release(); };
            Hand?.OpenBag(Book, Model);
        }

        /// <summary>The open window in another look, as the hud replaces it.</summary>
        public ItemBreakDialogController Switch(BoardLook look)
        {
            var (was, held) = (C, C.Unanswered);
            was.Redrawn = true;
            was.Close();
            unload();
            Open(look, held);
            return was;
        }

        public void List(params long[] uids)
        {
            foreach (long uid in uids) M.OnPacket(new ItemDismantlePacket(1) { Uid = uid, Slots = new[] { new DismantleSlot((ushort)(uid - 1), uid, (int)Inv[uid].Count) } });
        }
        public void Result(params (int Id, int Count)[] goods) =>
            M.OnPacket(new ItemDismantlePacket(3) { Type = (byte)(donation ? 2 : 1), Rewards = goods.Select(g => new DismantleReward(g.Id, g.Count)).ToArray() });
        public void Refuse(int code = 4) => M.OnPacket(new ItemDismantlePacket(4) { Result = code });
        public void Close() { C.Close(); unload(); }
        public void Reopen(BoardLook look) { Open(look, null); Sent.Clear(); Said.Clear(); }
        public int Starts => Sent.Count(p => p is ItemDismantleRequest { Mode: 3 });
        public string[] Out => Sent.OfType<ItemDismantleRequest>().Select(p => $"{p.Mode} {p.Uid} {p.Count}").ToArray();
        public void Answer(int button) { var b = Boxes[^1]; Shown.Remove(b); b.Callback(button, b); }
    }

    static readonly BoardLook[] Looks = { BoardLook.Desktop, BoardLook.Phone };

    [GameData]
    [Test]
    public void ADoubleClickTakesTheListApartOnceAndNoTimeGivesTheButtonBack([ValueSource(nameof(Looks))] BoardLook look, [Values] bool donation)
    {
        var r = new Drawn(look, donation);
        r.Hand.Press();
        r.Hand.Run(3);
        Assert.That(r.Starts, Is.Zero, "nothing is listed");
        r.List(1, 2, 3);
        r.Hand.Press(); r.Hand.Press();
        Assert.That(r.Starts, Is.Zero, "the start goes out where the film has it");
        r.Hand.Run(3);
        Assert.That(r.Starts, Is.EqualTo(1));
        for (int i = 0; i < 5; i++) { if (r.Hand.State.ButtonShown) r.Hand.Press(); r.Hand.Run(20); }
        Assert.That((r.Starts, r.Hand.State.Phase, r.Hand.Lit), Is.EqualTo((1, BreakPhase.Running, false)), "it waits for the answer");
        r.M.OnPacket(new ItemDismantlePacket(3) { Type = (byte)(donation ? 1 : 2) });
        r.M.OnPacket(new ItemDismantlePacket(5) { Previews = [] });
        Assert.That(r.Hand.State.Phase, Is.EqualTo(BreakPhase.Running), "other answers are not its own");
        r.Result();
        Assert.That(r.Hand.State.Phase, Is.EqualTo(BreakPhase.Result));
        r.Hand.Run(3);
        r.Sent.Clear();
        r.Hand.Press(); r.Hand.Press();
        r.Hand.Run(3);
        Assert.That(r.Starts, Is.Zero, "the way back pays nothing");
        if (donation) { Assert.That(r.C.IsClosed || r.Out.SequenceEqual(new[] { "0 0 0" }), Is.True, "a donation closes"); return; }
        Assert.That((r.Hand.State.Phase, r.Hand.Lit), Is.EqualTo((BreakPhase.List, false)));
        r.List(4);
        r.Hand.Press(); r.Hand.Press(); r.Hand.Run(3);
        Assert.That(r.Starts, Is.EqualTo(1), "and the next one goes once");
    }

    /// <summary>A stack that has fewer than were listed is taken off the list by the press, which then asks nothing and takes nothing apart.</summary>
    [GameData]
    [Test]
    public void APressOnAListThatHasChangedOnlyTakesTheChangedOnesOff([ValueSource(nameof(Looks))] BoardLook look, [Values] bool donation)
    {
        var r = new Drawn(look, donation);
        r.Stack(7, 10);
        r.Inv[2].Rarity = 4;
        r.List(2, 7);
        r.Inv[7].Count = 3;
        r.Sent.Clear();
        r.C.ClickBreak();
        r.Hand.Run(3);
        Assert.That((r.Starts, r.Boxes.Count, r.Out.Length), Is.EqualTo((0, 0, 1)), string.Join(", ", r.Out));
        Assert.That(((ItemDismantleRequest)r.Sent[0]).Uid, Is.EqualTo(7));
    }

    /// <summary>A question comes for good items; no sends nothing, yes given twice counts once.</summary>
    [GameData]
    [Test]
    public void GoodItemsAreAskedAboutAndYesCountsOnce([ValueSource(nameof(Looks))] BoardLook look, [Values] bool donation, [Values(4, 5, 6)] int rarity)
    {
        var r = new Drawn(look, donation);
        r.Inv[2].Rarity = rarity;
        r.List(1, 2);
        r.Hand.Press(); r.Hand.Press(); r.Hand.Run(1); r.Hand.Press();
        Assert.That((r.Boxes.Count, r.Hand.State.Phase), Is.EqualTo((1, BreakPhase.List)), "one question, and nothing runs");
        Assert.That(r.Boxes[0].Msg, Is.Not.Empty);
        r.Answer(1);
        r.Hand.Run(3);
        Assert.That((r.Starts, r.Hand.State.Phase), Is.EqualTo((0, BreakPhase.List)), "no");
        r.Hand.Press();
        Assert.That(r.Boxes, Has.Count.EqualTo(2));
        r.Answer(0); r.Boxes[^1].Callback(0, r.Boxes[^1]);
        r.Hand.Run(3);
        Assert.That(r.Starts, Is.EqualTo(1), "yes");
    }

    /// <summary>An item of a rank that has a question, listed while the film runs, is asked about before the start goes out.</summary>
    [GameData]
    [Test]
    public void AGoodItemThatComesLateIsAskedAbout([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Drawn(look);
        r.Inv[2].Rarity = 5;
        r.List(1);
        r.Hand.Press();
        r.Hand.Run(.3);
        r.List(2);
        r.Hand.Run(3);
        Assert.That((r.Starts, r.Boxes.Count, r.Hand.State.Phase), Is.EqualTo((0, 1, BreakPhase.List)));
        r.Answer(0);
        r.Hand.Run(3);
        Assert.That(r.Starts, Is.EqualTo(1));
    }

    /// <summary>A second press while the question is out asks no second one, and one yes starts it once.</summary>
    [GameData]
    [Test]
    public void ASecondPressAsksNoSecondQuestion([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Drawn(look);
        r.Inv[2].Rarity = 4;
        r.List(2);
        r.C.ClickBreak();
        r.C.ClickBreak();
        Assert.That((r.Boxes.Count, r.Starts), Is.EqualTo((1, 0)));
        r.Answer(0);
        r.C.ClickBreak();
        r.Hand.Run(3);
        Assert.That((r.Boxes.Count, r.Starts), Is.EqualTo((1, 1)));
    }

    /// <summary>Another look (the original, a phone that is turned) goes on with the list, the choices, the running break and its answer.</summary>
    [GameData]
    [Test]
    public void AnotherLookTakesOverTheAnswer([Values] BoardLook from, [Values] BoardLook to, [Values] bool donation)
    {
        if (from == BoardLook.Movie && to == BoardLook.Movie) return;
        var r = new Drawn(from == BoardLook.Movie ? BoardLook.Desktop : from, donation);
        if (from == BoardLook.Movie) r.Switch(from);
        r.List(1, 2);
        if (r.Hand != null) r.Hand.Press(); else r.C.ClickBreak();
        if (r.Hand != null) r.Hand.Run(3); else r.C.SendStart();
        Assert.That(r.Starts, Is.EqualTo(1));
        var old = r.Switch(to);
        r.Hand?.Run(3);
        if (r.Hand == null) r.C.SendStart();
        Assert.That((r.Starts, r.Out.Length, r.C.InProgress), Is.EqualTo((1, 1, true)), "nothing is sent for it");
        int goods = r.Inv[1].ItemId;
        r.Result((goods, 1300));
        Assert.That(r.C.InProgress, Is.False, "the answer comes to the new one");
        if (r.Hand is { } h && !donation) Assert.That((h.State.Phase, h.State.Result.Count), Is.EqualTo((BreakPhase.Result, 1)));
        Assert.That(old.Native, Is.Null);
        if (old.Native == null && r.Hand != null) { r.Hand.Run(3); Assert.That(r.Hand.State.Phase, Is.EqualTo(BreakPhase.Result)); }
        r.Switch(from == BoardLook.Movie ? BoardLook.Phone : from);
        Assert.That((r.Hand.State.Phase, r.Hand.State.Result.Count), Is.EqualTo((BreakPhase.Result, donation ? 0 : 1)), "the result is still there");
        Assert.That(r.Starts, Is.EqualTo(1));
    }

    [GameData]
    [Test]
    public void AResultOutlivesTheMovieBetweenTwoLooks([ValueSource(nameof(Looks))] BoardLook look, [Values(0, 1, 8, 60)] int ticks)
    {
        var r = new Drawn(look);
        r.List(1, 2);
        int goods = r.Inv[1].ItemId;
        r.M.OnPacket(new ItemDismantlePacket(5) { Previews = new[] { new DismantlePreview(goods, 1, 1) } });
        r.Hand.Press(); r.Hand.Run(3);
        r.Result((goods, 1), (goods + 1, 1300));
        r.Hand.Run(1);
        int rows = r.Hand.State.Result.Count;
        r.Switch(BoardLook.Movie);
        for (int i = 0; i < ticks; i++) r.C.Host.Player.Tick();
        r.Switch(look);
        r.Hand.Run(1);
        Assert.That((r.Hand.State.Phase, r.Hand.State.Result.Count, r.Hand.State.Preview.Count, r.Hand.Lit), Is.EqualTo((BreakPhase.Result, rows, 1, true)));
    }

    [GameData]
    [Test]
    public void AnotherLookTakesOverTheListAndTheQuestion([ValueSource(nameof(Looks))] BoardLook from, [Values] BoardLook to)
    {
        var r = new Drawn(from);
        r.Inv[2].Rarity = 5;
        r.List(1, 2);
        r.C.ChooseType(ItemBreakDialogController.TabGem);
        r.C.ChooseRank(3);
        r.Hand.Press();
        Assert.That(r.Boxes, Has.Count.EqualTo(1));
        r.Switch(to);
        Assert.That((r.Boxes.Count, r.Shown.Contains(r.Boxes[0]), r.C.Asking), Is.EqualTo((2, false, true)), "the old question is gone, the new window's stands");
        Assert.That((r.C.BundleType, r.C.BundleRank, r.C.SlotNames.Count(s => r.C.ItemAt(s) != 0)), Is.EqualTo((ItemBreakDialogController.TabGem, 3, 2)));
        r.Boxes[0].Callback(0, r.Boxes[0]);                  // an answer to the old one does nothing
        r.Hand?.Run(3);
        Assert.That((r.Starts, r.C.InProgress), Is.EqualTo((0, false)));
        r.Answer(0);
        if (r.Hand != null) r.Hand.Run(3); else r.C.SendStart();
        Assert.That(r.Starts, Is.EqualTo(1));
    }

    [GameData]
    [Test]
    public void ARefusalGivesTheListAndTheButtonBack([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Drawn(look);
        r.List(1, 2);
        r.Hand.Press(); r.Hand.Run(3);
        r.Refuse(3);
        r.Hand.Run(1);
        Assert.That((r.Hand.State.Phase, r.Hand.Lit, r.Said.Count, r.C.ItemAt(r.C.SlotNames[1])), Is.EqualTo((BreakPhase.List, true, 1, 2L)));
        r.Hand.Press(); r.Hand.Run(3);
        Assert.That(r.Starts, Is.EqualTo(2), "once for each press");
    }

    /// <summary>What is sold, or locked, or used up leaves the list before the start; once the start is out nothing is taken back.</summary>
    [GameData]
    [Test]
    public void AnItemThatIsGoneOrLockedLeavesTheList([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Drawn(look);
        r.List(1, 2, 3);
        r.Inv.Remove(1);
        r.Inv[2].LockState = 1;
        for (int i = 0; i < 3; i++) { r.C.Tick(); r.C.BagChanged(); }
        Assert.That(r.Out, Is.EquivalentTo(new[] { "2 1 0", "2 2 0" }), "each once");
        foreach (long uid in new long[] { 1, 2 }) r.M.OnPacket(new ItemDismantlePacket(2) { Uid = uid });
        Assert.That(r.C.SlotNames.Select(r.C.ItemAt).Where(u => u != 0), Is.EqualTo(new[] { 3L }));
        r.Sent.Clear();
        r.Hand.Press(); r.Hand.Run(3);
        r.Inv.Remove(3);
        r.C.Tick(); r.C.BagChanged();
        Assert.That(r.Out, Is.EqualTo(new[] { "3 0 0" }));
        r.Result();
        r.Hand.Run(3);
        Assert.That(r.Hand.State.Phase, Is.EqualTo(BreakPhase.Result));
    }

    /// <summary>The rows say what the packet says, from the least to the most, with the number as the original writes it.</summary>
    [GameData]
    [Test]
    public void WhatIsExpectedAndWhatComesOutAreTheServersNumbers([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Drawn(look);
        int id = r.Inv[1].ItemId;
        string name = PhoneMarkup.Text(r.Model.Tables.ItemName(id));
        r.List(1);
        foreach (var (low, high, says) in new[] { (2, 1201, " x2 - 1201"), (7, 7, " x7") })
        {
            r.M.OnPacket(new ItemDismantlePacket(5) { Previews = new[] { new DismantlePreview(id, low, high) } });
            Assert.That(r.Hand.State.Preview.Select(p => PhoneMarkup.Text(p.Text)), Is.EqualTo(new[] { name + says }));
        }
        r.Hand.Press(); r.Hand.Run(3);
        r.Result((id, 1300));
        Assert.That(r.Hand.State.Result.Select(p => PhoneMarkup.Text(p.Text)), Is.EqualTo(new[] { name + " x1300" }));
    }

    [GameData]
    [Test]
    public void ManyAreListedOnceForAPressWithTheChoicesThatAreShown([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Drawn(look);
        r.Hand.State.PickType(1);
        r.Hand.State.PickRank(2);
        r.Hand.Many(); r.Hand.Many();
        var s = r.Hand.State;
        Assert.That(r.Sent.OfType<ItemDismantleRequest>().Select(p => (p.Mode, (int)p.Arg, (int)p.B)), Is.EqualTo(new[] { ((byte)6, s.Types[1].Value, s.Ranks[2].Value) }));
        r.List(1);
        r.Hand.Press(); r.Hand.Run(1);
        r.Hand.Many();
        Assert.That(r.Sent.Count(p => p is ItemDismantleRequest { Mode: 6 }), Is.EqualTo(1), "not while a break runs");
    }

    // ---- the phone's page

    [GameData]
    [Test]
    public void ATapPutsAnItemInAndAnotherTakesItOut()
    {
        var r = new Drawn(BoardLook.Phone);
        var h = r.Hand;
        string slot = h.BagSlot(2);
        h.Tap(h.P.Items, slot); h.Tap(h.P.Items, slot);
        Assert.That(r.Out, Is.EqualTo(new[] { "1 2 1" }), "a double tap is one");
        r.List(2);
        Assert.That(h.Part(h.P.Items, slot).Chosen, Is.True, "it is marked in the bag");
        h.Run(1);
        r.Sent.Clear();
        h.Tap(h.P.Items, slot);
        Assert.That(r.Out, Is.EqualTo(new[] { "2 2 0" }), "out again");
        h.Run(1);
        r.Sent.Clear();
        h.Tap(h.P.Item, "item 0");
        Assert.That(r.Out, Is.EqualTo(new[] { "2 2 0" }), "so does a tap in the list");
        h.Press(); h.Run(3);
        r.Sent.Clear();
        h.Tap(h.P.Items, slot); h.Tap(h.P.Items, h.BagSlot(3));
        Assert.That(r.Out, Is.Empty, "nothing goes in or out while it runs");
        r.Result();
        h.Run(3);
        h.Tap(h.P.Items, h.BagSlot(3));
        Assert.That(r.Out, Is.Empty, "nor beside the result");
    }

    [GameData]
    [Test]
    public void AStackAsksHowManyAndSendsThatNumberOnce()
    {
        var r = new Drawn(BoardLook.Phone);
        r.Stack(7, 60);
        var h = r.Hand;
        h.OpenBag(r.Book, r.Model);
        h.Tap(h.P.Items, h.BagSlot(7));
        Assert.That((h.P.PopupName, r.Sent.Count, r.Boxes.Count), Is.EqualTo(("number", 0, 0)));
        h.P.Common = k => k == "s_common_max_size" ? "Tout" : r.Model.Tables.Common(k);
        h.Tap(h.P.Popup, "no");
        h.Run(1);
        h.Tap(h.P.Items, h.BagSlot(7));
        Assert.That(h.P.Popup.Find("max").Texts.Select(t => t.Text), Is.EqualTo(new[] { "Tout" }), "the client's word");
        h.Tap(h.P.Popup, "2"); h.Tap(h.P.Popup, "5");
        h.PartsFit("number");
        h.Tap(h.P.Popup, "yes");
        Assert.That(r.Out, Is.EqualTo(new[] { "1 7 25" }));
        h.Run(1);
        r.Sent.Clear();
        // it is sold while the number stands on the screen
        h.Tap(h.P.Items, h.BagSlot(7));
        r.Inv.Remove(7);
        h.Tap(h.P.Popup, "yes");
        Assert.That(r.Out, Is.Empty);
    }

    [GameData]
    [Test]
    public void WhatCannotBeTakenApartIsRefusedInThePage()
    {
        var r = new Drawn(BoardLook.Phone);
        r.Inv[2].LockState = 1;
        r.M.CanUseItem = _ => true;
        r.Inv[2].Record.LockState = 1;
        r.Hand.Tap(r.Hand.P.Items, r.Hand.BagSlot(2));
        Assert.That(r.Out, Is.Empty);
    }

    [GameData]
    [Test]
    public void EveryStateFitsOnEveryScreen([Values(0, 1, 2)] int screen, [Values(1, 1.25, 1.5)] double text, [Values] bool donation)
    {
        var r = new Drawn(BoardLook.Phone, donation, BoardHand.Screens[screen], text);
        var h = r.Hand;
        h.PartsFit("empty");
        r.List(1, 2, 3, 4, 5, 6);
        int id = r.Inv[1].ItemId;
        if (!donation) r.M.OnPacket(new ItemDismantlePacket(5) { Previews = Enumerable.Range(1, 8).Select(i => new DismantlePreview(id, i, 12000)).ToArray() });
        h.PartsFit("listed");
        if (!donation)
        {
            h.Tap(h.P.Materials, "type");
            Assert.That(h.P.PopupName, Is.EqualTo("type"));
            h.PartsFit("types");
            h.Tap(h.P.Popup, "type 1");
            Assert.That(h.State.Type, Is.EqualTo(1));
        }
        h.Press(); h.Run(3);
        Assert.That(h.P.ShowsFilm, Is.True);
        h.PartsFit("running");
        r.Result(Enumerable.Range(1, 9).Select(i => (id, i * 1000)).ToArray());
        h.Run(5);
        Assert.That(h.P.ShowsFilm, Is.EqualTo(donation), "the rows stand in the film's place, a donation's thanks stays");
        h.PartsFit("result");
        if (!donation) Assert.That(h.P.Item.List.Parts.Count(p => p.Name.StartsWith("row ") && p.Name.IndexOf(' ', 4) < 0), Is.EqualTo(9), "all of them");
        h.P.BagGone(h.P.Bag);
        h.PartsFit("without the bag");
        Assert.That(h.Part(h.P.Items, "open bag"), Is.Not.Null);
    }

    [GameData]
    [Test]
    public void ThePageRestsAndClosesTheBagWithItself()
    {
        var r = new Drawn(BoardLook.Phone);
        r.List(1);
        r.Hand.Run(2);
        Assert.That((r.Hand.P.Counting, r.Hand.P.State.Phase), Is.EqualTo((false, BreakPhase.List)));
        r.C.Close();
        r.Hand.Page.Release();
        Assert.That((r.Hand.Bag.IsClosed, r.C.Native, r.M.CountAsked), Is.EqualTo((true, (IBreakWindow)null, (Func<Item, Action<int>, bool>)null)));
    }

    // ---- the desktop's window

    [GameData]
    [Test]
    public void EveryPartOfTheWindowIsFoundAtItsPlace([Values] bool donation)
    {
        var r = new Drawn(BoardLook.Desktop, donation);
        r.List(1, 2, 3);
        var w = r.Hand.W;
        void Found(BreakPart part, int index = 0)
        {
            var (x, y) = part == BreakPart.Item ? w.PlaceOf(new(part, index)) : (w.BoxOf(part).X, w.BoxOf(part).Y);
            Assert.That(w.HitTest(x + 5, y + 5), Is.EqualTo(new BreakHit(part, index)));
        }
        Found(BreakPart.Item); Found(BreakPart.Item, 14); Found(BreakPart.Submit); Found(BreakPart.Close); Found(BreakPart.Info);
        if (!donation) { Found(BreakPart.Type); Found(BreakPart.Rank); Found(BreakPart.Many); }
        Assert.That(w.HitTest(-3, 3).Part, Is.EqualTo(BreakPart.None));
        w.FitTo(1280, 720);
        Assert.That(w.Height * w.Fit, Is.LessThanOrEqualTo(720), "it is whole on a small stage");
        w.FitTo(1600, 900);
        Assert.That(w.Fit, Is.EqualTo(1));
    }

    [GameData]
    [Test]
    public void ARightClickTakesAnItemOutOnce()
    {
        var r = new Drawn(BoardLook.Desktop);
        r.List(1, 2);
        var (x, y) = r.Hand.W.PlaceOf(new(BreakPart.Item, 1));
        r.Hand.W.RightDown(x + 5, y + 5); r.Hand.W.RightUp(x + 5, y + 5);
        Assert.That(r.Out, Is.EqualTo(new[] { "2 2 0" }));
        r.Hand.Press();
        r.Sent.Clear();
        r.Hand.W.RightDown(x + 5, y + 5); r.Hand.W.RightUp(x + 5, y + 5);
        Assert.That(r.Out, Is.Empty, "not while it runs");
    }

    /// <summary>The pad reaches every place, asks before the start where the game does not, and only starts the list it asked about.</summary>
    [GameData]
    [Test]
    public void ThePadAsksOnceAndStartsOnlyWhatItAskedAbout([Values] bool donation)
    {
        var r = new Drawn(BoardLook.Desktop, donation);
        r.List(1, 2, 3);
        var f = PadWalk.On(r.Hand.Pc);
        PadWalk.ReachesAll(f);
        PadWalk.CostsNothing(f);
        Assert.That(f.StandOn((int)BreakPart.Submit, 0), Is.True);
        f.Act(PadAct.Confirm);
        Assert.That((f.Menu.Open, f.Menu.At, r.Hand.State.Phase), Is.EqualTo((true, 0, BreakPhase.List)), "it asks, and stands on no");
        f.Act(PadAct.Confirm);
        Assert.That((f.Menu.Open, r.Hand.State.Phase), Is.EqualTo((false, BreakPhase.List)), "no");
        f.Act(PadAct.Confirm); f.Move(0, 1);
        r.List(4);
        f.Act(PadAct.Confirm);
        Assert.That(r.Hand.State.Phase, Is.EqualTo(BreakPhase.List), "the list is another one than that it asked about");
        r.Hand.Run(1);
        PadWalk.Rest(f);
        f.StandOn((int)BreakPart.Submit, 0);
        f.Act(PadAct.Confirm); f.Move(0, 1); f.Act(PadAct.Confirm); f.Act(PadAct.Confirm);
        r.Hand.Run(3);
        Assert.That(r.Starts, Is.EqualTo(1), "yes");
    }

    /// <summary>The answer to a start comes after the window was closed. The first refusal in the next window is then its own.</summary>
    [GameData]
    [Test]
    public void AnAnswerWithoutAWindowIsNotWaitedForInTheNext([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Drawn(look);
        r.List(1, 2);
        r.Hand.Press(); r.Hand.Run(3);
        Assert.That(r.Starts, Is.EqualTo(1));
        r.Close();
        r.Result((40100001, 3));
        r.Reopen(look);
        Assert.That(r.Hand.State.Phase, Is.EqualTo(BreakPhase.List));
        r.Refuse(3);
        Assert.That(r.Said, Is.Not.Empty);

        // the answer comes only after the next window is open: it is still nobody's
        r.List(1);
        r.Hand.Press(); r.Hand.Run(3);
        r.Close();
        r.Reopen(look);
        r.Refuse(3);
        Assert.That(r.Said, Is.Empty);
    }

    /// <summary>The number of pieces was asked for a list that is gone: the box goes with the window and its answer adds nothing to the next.</summary>
    [GameData]
    [Test]
    public void TheQuestionForTheNumberGoesWithItsWindow()
    {
        var r = new Drawn(BoardLook.Desktop);
        r.C.AddFromInventory(r.Stack(7, 60));
        var box = r.Boxes[^1];
        Assert.That(r.Back, Is.Empty);
        r.Close();
        Assert.That(r.Back, Is.EqualTo(new[] { box }));
        r.Reopen(BoardLook.Desktop);
        r.Typed = "25";
        Assert.That(box.Callback(0, box), Is.True);
        Assert.That((r.Out.Length, r.Said.Count), Is.EqualTo((0, 0)));

        // an answered one is not taken back again
        r.C.AddFromInventory(r.Inv[7]);
        r.Answer(0);
        Assert.That(r.Out, Is.EqualTo(new[] { "1 7 25" }));
        r.Close();
        Assert.That(r.Back, Has.Count.EqualTo(1));
    }

    /// <summary>The stack got smaller while the number was typed: no more than it has goes in.</summary>
    [GameData]
    [Test]
    public void NoMorePiecesGoInThanTheStackHasByNow()
    {
        var r = new Drawn(BoardLook.Desktop);
        var stack = r.Stack(7, 60);
        r.C.AddFromInventory(stack);
        stack.SetCountClamped(10);
        r.Typed = "25";
        r.Answer(0);
        Assert.That((r.Out.Length, r.Said.Count), Is.EqualTo((0, 1)));
        r.Typed = "10";
        r.Answer(0);
        Assert.That(r.Out, Is.EqualTo(new[] { "1 7 10" }));

        var p = new Drawn(BoardLook.Phone);
        stack = p.Stack(7, 60);
        var h = p.Hand;
        h.OpenBag(p.Book, p.Model);
        h.Tap(h.P.Items, h.BagSlot(7));
        h.Tap(h.P.Popup, "2"); h.Tap(h.P.Popup, "5");
        stack.SetCountClamped(10);
        h.Tap(h.P.Popup, "yes");
        Assert.That(p.Out, Is.Empty);
    }

    /// <summary>What still comes from the bag while the film runs or the result stands there changes nothing: an answer, a drop, a click.</summary>
    [GameData]
    [Test]
    public void NothingIsAddedOrTakenOutDuringTheFilmAndOverTheResult([Values] bool result)
    {
        var r = new Drawn(BoardLook.Desktop);
        var stack = r.Stack(7, 60);
        r.List(1, 2);
        r.C.AddFromInventory(stack);
        r.Hand.Press();
        if (result) { r.Hand.Run(3); r.Result((40100001, 3)); r.Hand.Run(3); Assert.That(r.Hand.State.Phase, Is.EqualTo(BreakPhase.Result)); }
        r.Sent.Clear();
        r.Typed = "25";
        r.Answer(0);
        r.C.AddFromInventory(r.Inv[3]);
        r.C.SlotDroppedOn(r.C.SlotNames.First(), "x", new Bag(r));
        r.C.RemoveFromSlot(0);
        r.C.DroppedOnInventory(1, r.Inv[4]);
        Assert.That(r.Out, Is.Empty);
    }

    sealed class Bag(Drawn r) : IInvenSlotOwner
    {
        public long? InvenSlotUid(string name) => 3;
        public Item FindItem(long uid) => r.Inv[uid];
        public bool CanEquipItem(Item item, int slot, int layer) => false;
        public void RequestEquipItem(Item item, int slot, int layer) { }
        public bool IsDragSlot(string name) => true;
        public void RefreshSlot(string name) { }
        public void SlotDropUnresolved(string name) { }
    }

    /// <summary>The last item leaves the list under the question about it. Yes then says that nothing is listed; no film, no start.</summary>
    [GameData]
    [Test]
    public void YesToAnEmptyListStartsNothing([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Drawn(look);
        r.Add(8, r.Inv[1].Record.Id, 4, 1);
        r.List(8);
        r.Hand.Press();
        Assert.That(r.Shown, Has.Count.EqualTo(1));
        r.Inv.Remove(8);
        r.C.Tick();
        r.M.OnPacket(new ItemDismantlePacket(2) { Uid = 8 });
        r.Said.Clear();
        r.Answer(0);
        Assert.That((r.Hand.State.Phase, r.Said.Count), Is.EqualTo((BreakPhase.List, 1)), "no film");
        r.Hand.Run(3);
        Assert.That((r.Starts, r.Hand.State.Phase, r.Said.Count), Is.EqualTo((0, BreakPhase.List, 1)));
    }

    /// <summary>A pet is called after it was listed, which no message of the bag tells: the press takes it out and starts nothing, also when
    /// the film already runs.</summary>
    [GameData]
    [Test]
    public void APetCalledSinceIsTakenOutAndNotTakenApart([ValueSource(nameof(Looks))] BoardLook look, [Values] bool during)
    {
        var r = new Drawn(look);
        long called = 0;
        r.M.SummonedPetUid = () => called;
        r.List(1, 2);
        if (during) r.Hand.Press();
        called = 2;
        if (!during) r.Hand.Press();
        r.Hand.Run(3);
        Assert.That(r.Out, Is.EqualTo(new[] { "2 2 0" }));
        r.Hand.Press(); r.Hand.Run(3);
        Assert.That(r.Out, Is.EqualTo(new[] { "2 2 0" }), "still listed, asked once");
        r.M.OnPacket(new ItemDismantlePacket(2) { Uid = 2 });
        r.Hand.Press(); r.Hand.Run(3);
        Assert.That(r.Starts, Is.EqualTo(1));
    }

    /// <summary>With the button held the movie still explains every part the mouse comes to; only the pressed part loses its tooltip.</summary>
    [GameData]
    [Test]
    public void TheTooltipsWithAHeldButtonAreTheMovies([Values] bool donation)
    {
        var (movie, native) = (new Drawn(BoardLook.Movie, donation), new Drawn(BoardLook.Desktop, donation));
        foreach (var r in new[] { movie, native }) r.List(1, 2);
        HeldTooltips.AreTheMovies(movie.C.Host, native.C.Host, native.Hand.Pc, 455, donation ? 578 : 864);
    }
}
