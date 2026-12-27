using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The item merge window as the engine draws it and as the phone's page, over the real controller: a merge is paid once and at the
/// price that is shown, each answer belongs to what was asked, and another look goes on with all of it.</summary>
public partial class ItemMergeOptionDialogTests
{
    sealed class Drawn
    {
        public readonly List<IOutPacket> Sent = new();
        public readonly List<MessageBoxData> Boxes = new(), Shown = new();
        public readonly List<string> Said = new();
        public readonly Dictionary<long, Item> Inv = new();
        public readonly UiModel Model;
        public readonly bool Global;
        public ItemMergeOptionDialogController C;
        public MergeWindowHost Pc;
        public PhoneMergeHost Page;
        public PhoneHand Finger;
        readonly PhoneScreen? screen;
        readonly double text;
        readonly int[] ids;
        Action unload;

        public MergeWindowState State => Pc != null ? Pc.Window : Page?.Window.State;

        /// <summary>Items 1 to 3 can be merged, the third has a merged value; 11 and 12 are crystals.</summary>
        public Drawn(BoardLook look, PhoneScreen? on = null, double text = 1, bool global = false)
        {
            Packs();
            (screen, this.text, Global) = (on, text, global);
            Model = new UiModel(GameTables.Shared(packs, "en")) { HasLocalPlayer = true };
            ids = new[] { 20000001, 20000002, 30000001, 11300001, 12000001 }.Where(i => !string.IsNullOrEmpty(Model.Tables.ItemName(i))).Take(2).ToArray();
            if (ids.Length < 2) Assert.Ignore("no two known items");
            Model.Tables.Items.Get(ids[0]).Fusionable = 1;
            Model.Tables.Items.Get(ids[1]).Fusionable = 0;
            for (int i = 1; i <= 3; i++) Add(i, 0);
            ((EquipItem)Inv[3].Record).Options.Stat[4][4] = 10;
            Add(11, 1); Add(12, 1);
            Open(look, null);
            if (!global) C.OnPacket(new ItemMergePacket(0) { Sub = 0 });
            Sent.Clear();
        }

        public Item Add(long uid, int kind)
        {
            var it = Item.Create(Model.Tables.Items, ids[kind], 4);
            (it.Uid, it.Rarity) = (uid, 4);
            it.Record = new EquipItem { Id = ids[kind], Uid = uid };
            return Inv[uid] = it;
        }

        void Open(BoardLook look, ItemMergeOptionDialogController.Held held)
        {
            C = new ItemMergeOptionDialogController
            {
                TakeOver = held, IsGms2 = Global, Send = Sent.Add, Find = u => Inv.GetValueOrDefault(u), BagItems = () => Inv.Values, Meso = () => 9_000_000_000, CountById = _ => 5000,
                CountByTag = _ => 5000, Notice = Said.Add, MissingBox = Said.Add, ChatLine = _ => { }, ShowData = b => { Boxes.Add(b); Shown.Add(b); },
                BoxShown = Shown.Contains, CloseBox = b => Shown.Remove(b), Text = k => k == "s_item_merge_option_consume_meso" ? "{0}" : k.StartsWith("s_item_merge_option_material_count") ? "{0}/{1}" : k, ItemName = id => "item" + id,
            };
            (Pc, Page, Finger) = (null, null, null);
            if (look == BoardLook.Desktop) Pc = new MergeWindowHost(C);
            else if (look == BoardLook.Phone)
            {
                Page = new PhoneMergeHost(C, new PhoneMergeWindow(PhoneHand.KitOf(screen, text)));
                Finger = new PhoneHand(Page.Window);
                Page.Window.Clock = Finger.Clock;
            }
            var p = Pc?.Player ?? Page?.Player ?? src.Open(C.Movie, r => r.Budget = 20_000_000).Player;
            (p.StageW, p.StageH) = (1920, 1080);
            p.Translate = k => k.TrimStart('$');
            var host = new UiHost(p, C, Model);
            Assert.That(host.Load(), Is.True);
            for (int i = 0; i < 5; i++) p.Tick();
            var (pc, page) = (Pc, Page);
            unload = () => { host.Unload(); pc?.Release(); page?.Release(); };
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

        public void Run(double seconds)
        {
            if (Finger != null) { Finger.Run(seconds); return; }
            for (double t = 0; t < seconds; t += 1 / 60.0) Pc.Window.Advance(1 / 60.0);
        }

        void Click(MergeHit h)
        {
            var b = Pc.Window.BoxOf(h);
            Pc.Window.MouseDown(b.X + 10, b.Y + 10);
            Pc.Window.MouseUp(b.X + 10, b.Y + 10);
        }

        void Pick(MergePart part, IReadOnlyList<string> slots, long uid)
        {
            int i = Array.FindIndex(slots.ToArray(), s => C.ItemAt(s) == uid);
            Assert.That(i, Is.GreaterThanOrEqualTo(0), $"{uid} is in the list");
            if (Pc != null) Click(new(part, i));
            else if (part == MergePart.Item) Finger.Tap(Page.Window.Items, "items " + i);
            else Finger.Tap(Page.Window.Materials, "materials " + i);
        }
        public void PickItem(long uid) => Pick(MergePart.Item, State.Board.Items, uid);
        public void PickCrystal(long uid) => Pick(MergePart.Crystal, State.Board.Crystals, uid);
        public void PickValue(bool newer) { if (Pc != null) Click(new(MergePart.Value, newer ? 1 : 0)); else Finger.Tap(Page.Window.Items, newer ? "value 1" : "value 0"); }
        public void Press() { if (Pc != null) Click(new(MergePart.Submit)); else Finger.Tap(Page.Window.Materials, "merge"); }
        public bool Lit => Pc != null ? State.ButtonOn : !Finger.Part(Page.Window.Materials, "merge").Off;

        public void Crystals(params long[] uids) => C.OnPacket(new ItemMergePacket(1) { Materials = uids });
        public void Price(long meso, params MergeIngredient[] needs) =>
            C.OnPacket(new ItemMergePacket(2) { Proxy = new MergeOptionProxy(meso, needs, Array.Empty<int>(), Array.Empty<MergeOptionRange>(), Array.Empty<MergeOptionRange>()) });

        /// <summary>An item and a crystal are in and the server has said what the merge takes.</summary>
        public Drawn Ready(long item = 1, long crystal = 11, long meso = 1_234_500)
        {
            PickItem(item);
            Crystals(11, 12);
            PickCrystal(crystal);
            Price(meso);
            Run(1);
            Sent.Clear();
            return this;
        }

        public string[] Merges => Sent.OfType<ItemMergeRequest>().Where(p => p.Mode == 3).Select(p => $"{p.ItemUid} {p.OtherUid}").ToArray();
        public int[] Choices => Sent.OfType<ItemMergeRequest>().Where(p => p.Mode == 4).Select(p => (int)p.Choice).ToArray();
        public void Answer(int button) { var b = Boxes[^1]; Shown.Remove(b); b.Callback(button, b); }
        public void Offer() => C.OnPacket(new ItemMergePacket(4) { Normal = 4, Value = 10 });
    }

    static readonly BoardLook[] Looks = { BoardLook.Desktop, BoardLook.Phone };

    /// <summary>While the merge is out no other crystal is asked about and the page is not emptied: its answer is about what is in.</summary>
    [GameData]
    [Test]
    public void WhatIsInStaysUntilTheAnswer([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Drawn(look).Ready();
        r.Press();
        r.Sent.Clear();
        r.C.SelectMaterial(12);
        r.C.ResetDialog();
        r.C.ClickMerge();
        Assert.That((r.Sent.Count, r.C.ItemUid, r.C.MaterialUid), Is.EqualTo((0, 1L, 11L)));
    }

    [GameData]
    [Test]
    public void ADoublePressMergesOnceAndNoTimeGivesTheButtonBack([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Drawn(look);
        r.Press();
        Assert.That(r.Merges, Is.Empty, "nothing is in");
        r.Run(1);
        r.Ready();
        r.Press(); r.Press();
        for (int i = 0; i < 5; i++) { r.Run(20); r.Press(); }
        Assert.That((r.Merges, r.Lit), Is.EqualTo((new[] { "1 11" }, false)));
        r.Crystals(11); r.Price(5);
        r.C.ShowMergeResult(r.Inv[2]);
        r.Run(1);
        Assert.That((r.Lit, r.State.Phase), Is.EqualTo((false, MergePhase.Lists)), "answers about something else");
        r.C.ShowMergeResult(r.Inv[1]);
        Assert.That(r.State.Phase, Is.EqualTo(MergePhase.Film));
        r.Press();
        r.Run(20);
        Assert.That((r.State.Phase, r.Lit), Is.EqualTo((MergePhase.Outcome, true)));
        r.Press(); r.Press();
        r.Run(1);
        Assert.That((r.Merges.Length, r.State.Phase), Is.EqualTo((1, MergePhase.Lists)), "the way back pays nothing");
    }

    [GameData]
    [Test]
    public void ARefusalSaysWhyAndGivesTheButtonBack([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Drawn(look).Ready();
        r.Press();
        r.C.ShowMergeError(2);
        r.Run(1);
        Assert.That((r.Said.Count, r.Lit, r.State.Phase), Is.EqualTo((1, true, MergePhase.Lists)));
        r.Press();
        Assert.That(r.Merges, Has.Length.EqualTo(2), "once for each press");
    }

    /// <summary>The key that closes windows is taken while a merge or a question waits, and only then.</summary>
    [GameData]
    [Test]
    public void ARefusalAndANoLetTheWindowGo([ValueSource(nameof(Looks))] BoardLook look, [Values(1, 3)] int item)
    {
        var r = new Drawn(look).Ready(item);
        r.Press();
        Assert.That(r.C.CanClose, Is.False, "it waits");
        if (item == 3)
        {
            r.Answer(1);
            Assert.That((r.C.CanClose, r.Merges.Length), Is.EqualTo((true, 0)), "no");
            r.Run(1);
            r.Press();
            r.Answer(0);
            Assert.That(r.C.CanClose, Is.False, "yes");
        }
        r.C.ShowMergeError(9);
        Assert.That((r.C.CanClose, r.C.Phase), Is.EqualTo((true, 3)), "refused");
        if (look == BoardLook.Desktop) Assert.That(r.C.EscapeKey(), Is.False, "the key goes on to the talk");
    }

    [GameData]
    [Test]
    public void AMergeThatNothingAnswersCanBeLeftButIsNotPaidTwice([ValueSource(nameof(Looks))] BoardLook look, [Values] bool choice)
    {
        long now = 5000;
        var r = new Drawn(look);
        r.C.Clock = () => now;
        r.Ready(3);
        r.Press();
        now += 20_000;                                   // the question is no request: it waits as long as the player does
        Assert.That(r.C.CanClose, Is.False);
        r.Answer(0);
        if (choice) { r.Offer(); r.Run(20); now += 20_000; r.Press(); Assert.That(r.Choices, Has.Length.EqualTo(1)); }
        now += ItemMergeOptionDialogController.UnansweredMs - 1;
        Assert.That(r.C.CanClose, Is.False);
        now++;
        Assert.That(r.C.CanClose, Is.True);
        r.Run(20);
        r.Press();
        Assert.That((r.Merges.Length, r.Choices.Length, r.Lit), Is.EqualTo((1, choice ? 1 : 0, false)));
    }

    /// <summary>The server says nothing to a pick that has left the bag by then: what is picked later gets its own answer.</summary>
    [GameData]
    [Test]
    public void APickThatNothingAnswersHoldsNoLaterOne([ValueSource(nameof(Looks))] BoardLook look, [Values] bool same)
    {
        long now = 5000;
        var r = new Drawn(look);
        r.C.Clock = () => now;
        int Asked(int mode) => r.Sent.OfType<ItemMergeRequest>().Count(p => p.Mode == mode);
        r.PickItem(1);
        r.PickItem(1);
        Assert.That(Asked(1), Is.EqualTo(1), "it is asked for already");
        now += 10_000;
        r.Run(1);
        r.PickItem(same ? 1 : 2);
        Assert.That(Asked(1), Is.EqualTo(2));
        r.Crystals(11, 12);
        r.Run(1);
        r.PickCrystal(11);
        r.PickCrystal(11);
        Assert.That(Asked(2), Is.EqualTo(1), "it is asked for already");
        now += 10_000;
        r.Run(1);
        r.PickCrystal(same ? 11 : 12);
        Assert.That(Asked(2), Is.EqualTo(2));
        r.Price(700);
        r.Run(1);
        r.Press();
        Assert.That(r.Merges, Is.EqualTo(new[] { same ? "1 11" : "2 12" }));
        now += 10_000;
        r.C.ShowMergeError(9);
        r.PickCrystal(same ? 11 : 12);
        Assert.That(Asked(2), Is.EqualTo(2), "it has its price");
    }

    /// <summary>The item is sold or gone by the time one of its two values is chosen: the server only refuses, and there is nothing to choose any more.</summary>
    [GameData]
    [Test]
    public void AChoiceForAnItemThatIsGoneGoesBackToTheLists([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Drawn(look).Ready(3);
        r.Press();
        r.Answer(0);
        r.Offer();
        r.Run(20);
        r.Press();
        r.C.ShowMergeError(9);
        Assert.That((r.C.Choosing, r.State.Phase), Is.EqualTo((true, MergePhase.Outcome)), "refused, and still to be chosen");
        r.Run(1);
        r.Press();
        r.Inv.Remove(3);
        r.C.BagChanged();
        r.C.ShowMergeError(3);
        r.Run(1);
        Assert.That((r.C.Choosing, r.State.Phase, r.C.CanClose, r.State.Board.Item), Is.EqualTo((false, MergePhase.Lists, true, 0L)));
        r.Ready(1);
        r.Press();
        Assert.That(r.Merges, Is.EqualTo(new[] { "1 11" }));
    }

    [GameData]
    [Test]
    public void WhatLeftTheBagDuringAMergeLeavesTheWindowWithTheRefusal([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Drawn(look).Ready();
        r.Press();
        r.Inv.Remove(11);
        r.C.BagChanged();
        r.C.ShowMergeError(4);
        r.Run(1);
        Assert.That((r.State.Board.Item, r.State.Board.Crystal, r.State.Board.Crystals.Count, r.Lit), Is.EqualTo((1L, 0L, 1, false)));
    }

    /// <summary>A merge and a take-back are refused by the same answer: no merge goes out while a take-back waits.</summary>
    [GameData]
    [Test]
    public void NothingIsMergedWhileATakeBackWaits([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Drawn(look).Ready();
        bool other = true;
        r.C.OtherInFlight = () => other;
        r.C.ClickMerge();
        Assert.That(r.Merges, Is.Empty);
        other = false;
        r.C.ClickMerge();
        Assert.That(r.Merges, Is.EqualTo(new[] { "1 11" }));
    }

    /// <summary>A press that comes before the price of the crystal that is in pays nothing: the button still told another's.</summary>
    [GameData]
    [Test]
    public void ACrystalWithoutItsPriceIsNotPaid([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Drawn(look).Ready();
        r.PickCrystal(12);
        r.C.ClickMerge();
        Assert.That(r.Merges, Is.Empty);
        r.Price(5);
        r.C.ClickMerge();
        Assert.That(r.Merges, Is.EqualTo(new[] { "1 12" }));
    }

    /// <summary>A crystal's price is never paid with another crystal's merge, in whatever order the server's answers come.</summary>
    [GameData]
    [Test]
    public void WhatIsPaidIsThePriceThatIsShown([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Drawn(look).Ready();
        Assert.That(r.State.Board.Price, Is.EqualTo("1,234,500"));
        if (r.Finger != null) Assert.That(r.Finger.Says(r.Page.Window.Materials), Does.Contain("1,234,500"));
        r.PickCrystal(12);
        Assert.That((r.Lit, r.State.Board.Priced), Is.EqualTo((false, false)), "the first one's price is gone");
        r.Press();
        r.PickCrystal(11); r.PickCrystal(12);
        r.Price(1); r.Price(2);
        Assert.That(r.Lit, Is.False, "answers about crystals that are out again");
        r.Run(1);
        r.Press();
        Assert.That(r.Merges, Is.Empty);
        r.Price(7_654_321);
        Assert.That((r.Lit, r.State.Board.Price), Is.EqualTo((true, "7,654,321")));
        r.Run(1);
        r.Press();
        Assert.That(r.Merges, Is.EqualTo(new[] { "1 12" }));
    }

    [GameData]
    [Test]
    public void AMergedItemIsAskedAboutAndYesCountsOnce([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Drawn(look).Ready(3);
        r.Press(); r.Press(); r.Run(1); r.Press(); r.C.ClickMerge();
        Assert.That((r.Boxes.Count, r.Merges.Length), Is.EqualTo((1, 0)), "one question");
        r.PickItem(1); r.PickCrystal(12);
        Assert.That(r.Sent, Is.Empty, "nothing changes under it");
        r.Answer(1);
        Assert.That(r.Merges, Is.Empty, "no");
        r.Run(1);
        r.Press();
        r.Answer(0); r.Boxes[^1].Callback(0, r.Boxes[^1]);
        Assert.That(r.Merges, Is.EqualTo(new[] { "3 11" }), "yes");
    }

    /// <summary>The question goes with its window and with the item it is about, and its answer does nothing then.</summary>
    [GameData]
    [Test]
    public void AQuestionGoesWithWhatItAsksAbout([ValueSource(nameof(Looks))] BoardLook look, [Values("window", "item", "crystal")] string gone)
    {
        var r = new Drawn(look).Ready(3);
        r.Press();
        Assert.That(r.Shown, Has.Count.EqualTo(1));
        if (gone == "window") r.C.Close();
        else
        {
            r.Inv.Remove(gone == "item" ? 3 : 11);
            r.C.BagChanged();
        }
        Assert.That(r.Shown, Is.Empty);
        r.Boxes[0].Callback(0, r.Boxes[0]);
        Assert.That(r.Merges, Is.Empty);
        if (gone == "window") return;
        r.Run(1);
        Assert.That((r.Lit, r.State.Board.Item, r.State.Board.Crystal), Is.EqualTo((false, gone == "item" ? 0L : 3L, 0L)));
    }

    /// <summary>An item or a crystal that is sold, traded or used up leaves the window; not while a merge waits for its answer.</summary>
    [GameData]
    [Test]
    public void WhatIsGoneLeavesTheWindow([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Drawn(look).Ready();
        r.Inv.Remove(2);
        r.C.BagChanged();
        Assert.That((r.State.Board.Items.Count, r.State.Board.Item, r.Lit), Is.EqualTo((2, 1L, true)));
        r.Inv.Remove(11);
        r.C.BagChanged();
        Assert.That((r.State.Board.Crystal, r.State.Board.Crystals.Count, r.Lit), Is.EqualTo((0L, 1, false)));
        r.PickCrystal(12); r.Price(5);
        r.Run(1);
        r.Press();
        r.Inv.Remove(12);
        r.C.BagChanged();
        Assert.That((r.State.Board.Item, r.Lit), Is.EqualTo((1L, false)), "the merge has used it up");
        r.C.ShowMergeResult(r.Inv[1]);
        Assert.That(r.State.Phase, Is.EqualTo(MergePhase.Film));
    }

    /// <summary>Of the old and the new value the one that is marked is sent, once, and only its answer goes on.</summary>
    [GameData]
    [Test]
    public void TheMarkedValueIsKeptAndSentOnce([ValueSource(nameof(Looks))] BoardLook look, [Values] bool newer)
    {
        var r = new Drawn(look).Ready(3);
        r.Press();
        r.Answer(0);
        r.Offer();
        r.Run(20);
        Assert.That((r.State.Phase, r.State.KeepNew, r.Choices.Length), Is.EqualTo((MergePhase.Outcome, false, 0)), "the old one is marked first");
        r.PickValue(!newer); r.PickValue(newer);
        r.Press(); r.Press();
        r.PickValue(!newer);
        r.Run(20);
        r.Press();
        Assert.That((r.Choices, r.State.KeepNew, r.Lit), Is.EqualTo((new[] { newer ? 1 : 0 }, newer, false)));
        r.C.ShowMergeResult(r.Inv[3]);
        r.Run(5);
        Assert.That((r.State.Outcome.Choice, r.Lit), Is.EqualTo((false, true)));
        r.Press();
        Assert.That((r.Choices.Length, r.Merges.Length), Is.EqualTo((1, 1)));
    }

    /// <summary>Another look (the original, a phone that is turned) goes on with the merge and its answer.</summary>
    [GameData]
    [Test]
    public void AnotherLookTakesOverTheMerge([ValueSource(nameof(Looks))] BoardLook from, [Values] BoardLook to)
    {
        var r = new Drawn(from).Ready();
        r.Switch(to);
        Assert.That(r.Sent, Is.Empty, "what is in and its price are taken over, nothing is asked again");
        Assert.That((r.C.ItemUid, r.C.MaterialUid, r.C.Priced), Is.EqualTo((1L, 11L, true)));
        if (r.State != null) { r.Run(1); Assert.That((r.State.Board.Price, r.Lit), Is.EqualTo(("1,234,500", true))); r.Press(); }
        else r.C.ClickMerge();
        Assert.That(r.Merges, Is.EqualTo(new[] { "1 11" }));
        r.Switch(from);
        r.Run(5);
        r.Press();
        Assert.That((r.Merges.Length, r.Lit), Is.EqualTo((1, false)), "it waits for the first one's answer");
        r.C.ShowMergeResult(r.Inv[1]);
        r.Run(20);
        Assert.That(r.State.Phase, Is.EqualTo(MergePhase.Outcome));
        r.Switch(to);
        r.Switch(from);
        Assert.That((r.State.Phase, r.State.Outcome.Choice, r.Merges.Length), Is.EqualTo((MergePhase.Outcome, false, 1)), "the result is still out");
    }

    [GameData]
    [Test]
    public void AnotherLookTakesOverTheQuestion([ValueSource(nameof(Looks))] BoardLook from, [Values] BoardLook to)
    {
        var r = new Drawn(from).Ready(3);
        r.Press();
        r.Switch(to);
        Assert.That((r.Boxes.Count, r.Shown.Count, r.C.Asking), Is.EqualTo((2, 1, true)), "the new window asks, the old question is gone");
        r.Boxes[0].Callback(0, r.Boxes[0]);
        Assert.That(r.Merges, Is.Empty, "an answer to the old one does nothing");
        r.Answer(0);
        Assert.That(r.Merges, Is.EqualTo(new[] { "3 11" }));
    }

    [GameData]
    [Test]
    public void AnotherLookTakesOverTheChoice([ValueSource(nameof(Looks))] BoardLook from, [ValueSource(nameof(Looks))] BoardLook to, [Values] bool newer)
    {
        var r = new Drawn(from).Ready(3);
        r.Press();
        r.Answer(0);
        r.Offer();
        r.Run(20);
        r.PickValue(newer);
        r.Switch(to);
        r.Run(1);
        Assert.That((r.State.Phase, r.State.Outcome.Choice, r.State.KeepNew, r.Lit), Is.EqualTo((MergePhase.Outcome, true, newer, true)), "the marked value stays marked");
        r.Press();
        r.Switch(from);
        r.Run(1);
        r.Press();
        Assert.That((r.Choices, r.State.KeepNew, r.Lit), Is.EqualTo((new[] { newer ? 1 : 0 }, newer, false)), "it is said once");
        r.C.ShowMergeResult(r.Inv[3]);
        Assert.That(r.State.Outcome.Choice, Is.False);
    }

    /// <summary>The crystals have no bar to press while only a text stands in their place.</summary>
    [GameData]
    [Test]
    public void TheCrystalsHaveTheirBarOnlyWithAnItem()
    {
        var r = new Drawn(BoardLook.Desktop);
        r.Run(3);
        var w = r.Pc.Window;
        var bar = w.Scroll(MergeWindow.CrystalBar);
        MergeHit Under() => w.HitTest(bar.X + 5, bar.Y + 5);
        Assert.That(Under().Part, Is.EqualTo(MergePart.Body), "no item is picked");
        r.Ready();
        r.Run(3);
        Assert.That(Under(), Is.EqualTo(new MergeHit(MergePart.BarUp, MergeWindow.CrystalBar)), "with an item");
    }

    /// <summary>Nothing moves in a window that rests: it is not run any more.</summary>
    [GameData]
    [Test]
    public void ARestingWindowIsNotRun([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Drawn(look);
        bool Runs() => r.Pc?.Window.Counting ?? r.Page.Window.Counting;
        r.Run(3);
        Assert.That(Runs(), Is.False, "empty");
        r.Ready();
        r.Run(3);
        Assert.That(Runs(), Is.False, "ready");
        r.Press();
        r.Run(3);
        Assert.That(Runs(), Is.False, "waiting");
        r.C.ShowMergeResult(r.Inv[1]);
        Assert.That(Runs(), Is.True, "the film");
        r.Run(20);
        Assert.That(Runs(), Is.False, "the result");
    }

    /// <summary>The pad asks once before a merge the game itself does not ask about, and before one of two values goes.</summary>
    [GameData]
    [Test]
    public void ThePadAsksBeforeItPays()
    {
        var r = new Drawn(BoardLook.Desktop).Ready();
        var f = PadWalk.On(r.Pc);
        PadWalk.ReachesAll(f);
        PadWalk.CostsNothing(f);
        Assert.That(f.StandOn((int)MergePart.Submit, 0), Is.True);
        f.Act(PadAct.Confirm);
        Assert.That((f.Menu.Open, f.Menu.At, r.Merges.Length), Is.EqualTo((true, 0, 0)), "it asks, and stands on no");
        f.Act(PadAct.Confirm);
        Assert.That((f.Menu.Open, r.Merges.Length), Is.EqualTo((false, 0)), "no");
        f.Act(PadAct.Confirm); f.Move(0, 1);
        r.C.SelectMaterial(12); r.Price(9);
        f.Act(PadAct.Confirm);
        Assert.That(r.Merges, Is.Empty, "another crystal than that it asked about");
        r.Run(1);
        PadWalk.Rest(f);
        f.StandOn((int)MergePart.Submit, 0);
        f.Act(PadAct.Confirm); f.Move(0, 1); f.Act(PadAct.Confirm); f.Act(PadAct.Confirm); f.Act(PadAct.Confirm);
        Assert.That(r.Merges, Is.EqualTo(new[] { "1 12" }), "yes");
        r.Offer();
        r.Run(20);
        PadWalk.Rest(f);
        PadWalk.ReachesAll(f);
        f.StandOn((int)MergePart.Value, 1);
        f.Act(PadAct.Confirm);
        Assert.That((r.State.KeepNew, r.Choices.Length), Is.EqualTo((true, 0)));
        f.StandOn((int)MergePart.Submit, 0);
        f.Act(PadAct.Confirm);
        Assert.That((f.Menu.Open, r.Choices.Length), Is.EqualTo((true, 0)));
        f.Move(0, 1); f.Act(PadAct.Confirm); f.Act(PadAct.Confirm);
        Assert.That(r.Choices, Is.EqualTo(new[] { 1 }));
    }

    [GameData]
    [Test]
    public void EveryPartOfThePhonesPageFits([Values(0, 1, 2)] int screen, [Values(1, 1.5)] double text)
    {
        var r = new Drawn(BoardLook.Phone, BoardHand.Screens[screen], text);
        var h = r.Finger;
        h.PartsFit("empty");
        r.PickItem(3);
        r.Crystals(11, 12);
        h.PartsFit("item");
        r.PickCrystal(11);
        r.Price(1_234_567_890, new MergeIngredient(r.Inv[11].ItemId, 0, 1250), new MergeIngredient(r.Inv[11].ItemId, 0, 3));
        r.Run(1);
        h.PartsFit("priced");
        r.Press();
        r.Answer(0);
        h.PartsFit("waiting");
        r.Offer();
        r.Run(20);
        h.PartsFit("two values");
        r.Press();
        r.C.ShowMergeResult(r.Inv[3]);
        r.Run(20);
        h.PartsFit("result");
    }

    /// <summary>With the button held the movie still explains every part the mouse comes to; only the pressed part loses its tooltip.</summary>
    [GameData]
    [Test]
    public void TheTooltipsWithAHeldButtonAreTheMovies()
    {
        var (movie, native) = (new Drawn(BoardLook.Movie), new Drawn(BoardLook.Desktop));
        HeldTooltips.AreTheMovies(movie.C.Host, native.C.Host, native.Pc, 891, 748);
    }
}
