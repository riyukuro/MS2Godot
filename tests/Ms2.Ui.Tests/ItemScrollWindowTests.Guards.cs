using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>What the drawn windows never let through is asked of the controllers directly: a movie, the pad or a key can ask at any time.</summary>
public partial class ItemScrollWindowTests
{
    static readonly string[] SlotNames =
    {
        ItemRepackingScrollDialogController.Slot, ItemSocketScrollDialogController.Slot, ItemExtractionScrollDialogController.Bag + ".0", "PetExtractionScrollDialog.0",
        EnchantScrollDialogController.Slot, ItemRemakeScrollDialogController.Slot, "ItemExchangeScrollDialog_drag_0", "ItemPetTrainingDialog.slot",
    };

    /// <summary>The kinds with a question between the press and the packet.</summary>
    static readonly ScrollKind[] Questions = { ScrollKind.Extract, ScrollKind.PetExtract, ScrollKind.Socket, ScrollKind.Enchant, ScrollKind.PetTraining };

    /// <summary>All a player can do with a window, past the drawn one.</summary>
    static IEnumerable<(string Name, Action Do)> Everything(Rig r)
    {
        var c = r.C;
        yield return ("press", c.Press);
        yield return ("the same item", () => c.Pick(1));
        yield return ("another item", () => c.Pick(2));
        yield return ("given by the bag", () => c.Give(2));
        yield return ("count", () => c.SetCount(3));
        yield return ("lock", () => c.ToggleLock(0));
        yield return ("choose", () => c.Choose(1));
        string slot = SlotNames.FirstOrDefault(s => c.ItemAt(s) != 0);
        yield return ("out of its slot", () => c.TakeOut(slot));
        if (c is IItemScrollSlotOwner owner) yield return ("dragged onto the bag", () => owner.ScrollSlotDroppedOnBag(slot));
        switch (c)
        {
            case ItemRepackingScrollDialogController w: yield return ("dropped", () => w.Drop(2)); break;
            case ItemSocketScrollDialogController w: yield return ("dropped", () => w.Drop(2)); break;
            case ItemExtractionScrollDialogController w: yield return ("dropped", () => w.Drop(2)); break;
            case PetExtractionScrollDialogController w: yield return ("dropped", () => w.DropPet(2)); break;
            case ItemPetTrainingDialogController w: yield return ("dropped", () => w.DropPet(2)); yield return ("asked past the button", w.SendTrainingRequest); break;
            case EnchantScrollDialogController w: yield return ("dropped", () => w.Drop(2)); break;
            case ItemRemakeScrollDialogController w:
                yield return ("dropped", () => w.DropTarget(2));
                yield return ("beside it", () => w.DropIngredient(Rolling.Keeper));
                yield return ("asked past the button", () => w.SendRemakeRequest(1, 0));
                break;
        }
    }

    static int GivenTo(Rig r) => r switch { Enchanting e => e.Given.Count, Upgrading u => u.Given.Count, _ => 0 };
    static void Hold(Rig r) { if (r is Enchanting e) e.Slow = true; if (r is Upgrading u) u.Slow = true; }

    static void NothingComesOfIt(Rig r, string when)
    {
        Hold(r);
        var was = (r.Sent.Count, r.Said.Count, r.Shown.Count, r.In, GivenTo(r), r.C.Unanswered.Asked);
        foreach (var (name, act) in Everything(r))
        {
            act();
            Assert.That((r.Sent.Count, r.Said.Count, r.Shown.Count, r.In, GivenTo(r), r.C.Unanswered.Asked), Is.EqualTo(was), when + ": " + name);
        }
    }

    static void WhenClosed(ItemScrollController c, Action then)
    {
        switch (c)
        {
            case EnchantScrollDialogController w: w.Closed += then; break;
            case ItemExchangeScrollDialogController w: w.Closed += then; break;
            case ItemRemakeScrollDialogController w: w.Closed += then; break;
            case ItemRepackingScrollDialogController w: w.Closed += then; break;
            case ItemSocketScrollDialogController w: w.Closed += then; break;
            case PetExtractionScrollDialogController w: w.Closed += then; break;
            case ItemPetTrainingDialogController w: w.Closed += then; break;
        }
    }

    /// <summary>The large button of the look that is there: an exchange's movie says how many itself.</summary>
    static void PressIt(Rig r)
    {
        if (r.Hand == null && r.C is ItemExchangeScrollDialogController w) w.OnCallback("onOk", [1.0]); else r.C.Press();
    }

    static void PutInAndPress(Rig r)
    {
        r.C.Pick(1);
        PressIt(r);
        if (r.Asks) r.Answer(0);
        Assert.That((r.Sent, r.In), Is.EqualTo((Once(r), 1L)));
    }

    /// <summary>One scroll, one packet: while its answer is out, and while the box says that it is done, nothing goes in or out.</summary>
    [GameData]
    [Test]
    public void NothingMovesUntilTheAnswerIsReadWhoeverAsks([ValueSource(nameof(Kinds))] ScrollKind kind, [Values] BoardLook look)
    {
        var r = New(kind).Start(look);
        PutInAndPress(r);
        NothingComesOfIt(r, "the answer is out");
        if (!r.TellsDone || kind == ScrollKind.Remake) return;
        r.Done(1);
        Assert.That((r.C.Finished, r.Shown.Count), Is.EqualTo((true, 1)));
        NothingComesOfIt(r, "its box is up");
    }

    /// <summary>A window on its way out, or not there yet, does nothing more, and closes once.</summary>
    [GameData]
    [Test]
    public void AWindowOnItsWayOutDoesNothingMore([ValueSource(nameof(Kinds))] ScrollKind kind, [Values] BoardLook look, [Values] bool asked)
    {
        var r = New(kind).Start(look);
        r.C.Pick(1);
        if (asked) { PressIt(r); if (r.Asks) r.Answer(0); }
        int closed = 0;
        WhenClosed(r.C, () => closed++);
        r.C.Close();
        Assert.That(r.C.Takes(r.Inv[2]), Is.False);
        for (int i = 0; i < 2; i++)
        {
            NothingComesOfIt(r, i == 0 ? "closing" : "closed");
            r.C.BagChanged();
            r.C.Close();
            r.Hand?.Run(2);
        }
        if (r.Hand != null) Assert.That((r.Leaving, r.C.Takes(r.Inv[2])), Is.EqualTo((true, false)));
        Assert.That((closed, r.Shown.Count), Is.EqualTo((r is Looks ? 0 : 1, 0)));
    }

    [GameData]
    [Test]
    public void AWindowThatIsNotThereYetTakesNothing([ValueSource(nameof(Kinds))] ScrollKind kind)
    {
        var r = New(kind).Start(BoardLook.Desktop);
        var item = r.Inv[1];
        Assert.That(r.C.Takes(item), Is.True);
        r.Make(new(Scroll));
        Assert.That(r.C.Takes(item), Is.False);
        NothingComesOfIt(r, "not loaded");
    }

    /// <summary>The box that says it is done is gone in another way than by its button: the window stays, and looks at the bag anew.</summary>
    [GameData]
    [Test]
    public void ABoxThatGoesWithoutItsButtonLeavesTheWindow([Values(ScrollKind.Repack, ScrollKind.Socket, ScrollKind.Enchant)] ScrollKind kind, [Values] BoardLook look, [Values] bool gone)
    {
        var r = New(kind).Start(look);
        PutInAndPress(r);
        r.Done(1);
        if (gone) r.Inv.Remove(1);
        r.Answer(1);
        Assert.That((r.Leaving, r.C.Finished, r.In), Is.EqualTo((false, false, gone ? 0L : 1L)));
        r.C.Pick(2);
        Assert.That(r.In, Is.EqualTo(2));
    }

    /// <summary>The good answer finds its item gone, or what was made of it: no word of it, and the window is free for the next item.</summary>
    [GameData]
    [Test]
    public void AnAnswerWhoseItemIsGoneFreesTheWindow([Values(ScrollKind.Repack, ScrollKind.Socket, ScrollKind.Extract)] ScrollKind kind, [Values] BoardLook look, [Values] bool made)
    {
        if (made && kind != ScrollKind.Extract) return;
        var r = New(kind).Start(look);
        PutInAndPress(r);
        r.Inv.Remove(made ? 50 : 1);
        r.C.BagChanged();
        r.Done(1);
        Assert.That((r.Leaving, r.C.InFlight, r.Shown.Count, r.In), Is.EqualTo((false, false, 0, made ? 1L : 0L)));
        r.C.Pick(2);
        PressIt(r);
        if (r.Asks) r.Answer(0);
        Assert.That(r.Sent, Is.EqualTo(new[] { r.Request(1), r.Request(2) }));
    }

    static MessageBoxData AskAbout(Rig r)
    {
        if (r is Sockets s) s.W.Count = 4;
        if (r is Enchanting) (r.Inv[1].Record.Enchant.Charge, r.Inv[1].Record.Enchant.Version) = (5, ItemEnchantBook.ChargeVersion - 1);
        if (r is Training) r.Inv[1].Record.Transfer.Rule = 8;                      // its movie asks only about a pet that will be bound
        r.C.Pick(1);
        if (r is not Enchanting) PressIt(r);
        Assert.That((r.Shown.Count, r.C.Asking, r.Sent.Count), Is.EqualTo((1, true, 0)));
        return r.Shown[0];
    }

    /// <summary>A press beside an open question neither asks again nor sends.</summary>
    [GameData]
    [Test]
    public void APressBesideTheQuestionDoesNothing([ValueSource(nameof(Questions))] ScrollKind kind, [Values] BoardLook look)
    {
        var r = New(kind).Start(look);
        AskAbout(r);
        PressIt(r); PressIt(r);
        Assert.That((r.Shown.Count, r.Sent.Count, r.In), Is.EqualTo((1, 0, r is Enchanting ? 0L : 1L)));      // the enchant scroll asks before the item is in
    }

    /// <summary>The question goes with what it was about: another item, no item, one that is gone, the window. Its old yes does nothing.</summary>
    [GameData]
    [Test]
    public void TheQuestionGoesWithWhatItWasAbout([ValueSource(nameof(Questions))] ScrollKind kind, [Values] BoardLook look, [Values("another", "out", "gone", "spoiled", "closed")] string way)
    {
        if (kind == ScrollKind.Enchant && way == "out") return;      // it asks before the item is in
        var r = New(kind).Start(look);
        var box = AskAbout(r);
        switch (way)
        {
            case "another": r.C.Pick(2); break;
            case "out": r.C.Pick(1); break;
            case "gone": r.Inv.Remove(1); r.C.BagChanged(); break;
            case "spoiled": r.Spoil(r.Inv[1]); r.C.BagChanged(); break;
            case "closed": r.C.Close(); break;
        }
        Assert.That((r.Shown.Count, r.C.Asking), Is.EqualTo((0, false)));
        if (way != "closed") Assert.That(r.In, Is.EqualTo(way == "another" ? 2 : 0));
        box.Callback(0, box);
        Assert.That(r.Sent, Is.Empty);
    }

    /// <summary>An item that can no longer be used does not come over into the other look.</summary>
    [GameData]
    [Test]
    public void AnotherLookLooksAtTheItemAnew([Values(ScrollKind.Repack, ScrollKind.Socket, ScrollKind.Extract, ScrollKind.PetExtract, ScrollKind.PetTraining)] ScrollKind kind, [ValueSource(nameof(Drawn))] BoardLook from, [Values] BoardLook to)
    {
        if (from == to) return;
        var r = New(kind).Start(from);
        r.C.Pick(1);
        r.Spoil(r.Inv[1]);
        r.Switch(to);
        Assert.That(r.In, Is.EqualTo(0));
    }

    /// <summary>The server takes the scroll before it answers: another look still shows what is under way.</summary>
    [GameData]
    [Test]
    public void AnotherLookShowsWhatIsUnderWayWithoutTheScroll([ValueSource(nameof(Ending))] ScrollKind kind, [Values] BoardLook from, [ValueSource(nameof(Drawn))] BoardLook to)
    {
        if (from == to) return;
        var r = New(kind).Start(from);
        PutInAndPress(r);
        var plan = r.C.Plan;
        r.Inv.Remove(Scroll);
        r.C.BagChanged();
        Assert.That(r.C.Plan, Is.EqualTo(plan));
        var was = r.Hand?.State.Board;
        r.Switch(to);
        var now = r.Hand.State.Board;
        Assert.That((now.Title == "", now.Item, now.Waiting, r.C.Plan), Is.EqualTo((false, 1L, true, plan)));
        if (was != null) Assert.That((now.Title, now.ItemName), Is.EqualTo((was.Title, was.ItemName)));
        r.Done(1);
        Assert.That(r.Leaving || r.C.Finished, Is.True);
    }

    // ---- the enchant scroll

    /// <summary>The scroll's window is there once: another scroll used takes it over, and what the one before asked for and said is over.</summary>
    [GameData]
    [Test]
    public void AnotherEnchantScrollStartsTheWindowOver([Values] BoardLook look, [Values("answer", "question")] string open)
    {
        var r = new Enchanting();
        r.Start(look);
        MessageBoxData box = null;
        if (open == "answer") PutInAndPress(r); else box = AskAbout(r);
        r.Use();
        Assert.That((r.In, r.Shown.Count, r.C.InFlight, r.C.Asking), Is.EqualTo((0L, 0, false, false)));
        box?.Callback(0, box);
        r.C.Pick(2);
        PressIt(r);
        Assert.That(r.Sent[^1], Is.EqualTo(r.Request(2)));
        Assert.That(r.Sent, Has.Count.EqualTo(open == "answer" ? 2 : 1));
    }

    /// <summary>What the scroll makes of an item can come without being asked for: it counts, but not under a scroll that is being used.</summary>
    [GameData]
    [Test]
    public void APreviewOfItsOwnAccordCountsOnlyAtRest([ValueSource(nameof(Drawn))] BoardLook look)
    {
        var r = new Enchanting();
        r.Start(look);
        void Tell(long uid, int stat) => r.Book.Apply(new EnchantScrollMessage.Preview(uid, 1, true, true, [new(stat, 120, 0)], []));
        r.C.Pick(1);
        var first = r.Hand.State.Board.Changes;
        Tell(1, 1);
        var second = r.Hand.State.Board.Changes;
        Assert.That(second, Is.Not.EqualTo(first), "at rest");
        PressIt(r);
        Tell(1, 2); Tell(2, 3);
        Assert.That((r.In, r.C.Unanswered.Asked), Is.EqualTo((1L, 1L)));
        r.Hand.Run(1);
        Assert.That(r.Hand.State.Board.Changes, Is.EqualTo(second), "while the answer is out");
    }

    [GameData]
    [Test]
    public void AFreshPreviewTakesTheQuestionAboutTheOldOneAway([Values] BoardLook look)
    {
        var r = new Enchanting();
        r.Start(look);
        var box = AskAbout(r);
        r.Book.Apply(new EnchantScrollMessage.Preview(2, 1, true, true, [new(0x1b, 120, 0)], []));
        Assert.That((r.Shown.Contains(box), r.In), Is.EqualTo((false, 2L)));
        box.Callback(0, box);
        Assert.That(r.Sent, Is.Empty);
    }

    /// <summary>While the server has not said what the scroll makes of the item given last, the press is not for the one before.</summary>
    [GameData]
    [Test]
    public void APressBeforeThePreviewSendsNothing([Values] BoardLook look, [Values(ScrollKind.Enchant, ScrollKind.Upgrade)] ScrollKind kind)
    {
        var r = New(kind).Start(look);
        r.C.Pick(1);
        Hold(r);
        r.C.Pick(2);
        PressIt(r);
        Assert.That((r.Sent.Count, GivenTo(r)), Is.EqualTo((0, 1)));
        if (r is Enchanting e) e.Tell(); else ((Upgrading)r).Tell();
        PressIt(r);
        Assert.That(r.Sent, Is.EqualTo(new[] { r.Request(2) }));
    }

    /// <summary>An item that has changed under the scroll that is being used on it is not given again.</summary>
    [GameData]
    [Test]
    public void AChangedItemIsNotGivenAgainWhileItsAnswerIsOut([Values] BoardLook look)
    {
        var r = new Enchanting();
        r.Start(look);
        PutInAndPress(r);
        Hold(r);
        (r.Inv[1] = r.Inv[1].Clone()).Record = r.Inv[1].Record.Clone();
        r.C.BagChanged();
        Assert.That((r.Given.Count, r.Sent.Count), Is.EqualTo((0, 1)));
    }

    /// <summary>The item goes back into the bag the way it came.</summary>
    [GameData]
    [Test]
    public void AnItemDraggedOntoTheBagLeavesTheWindow([Values(ScrollKind.Repack, ScrollKind.Socket, ScrollKind.Enchant, ScrollKind.Upgrade, ScrollKind.Remake, ScrollKind.PetTraining)] ScrollKind kind, [Values] BoardLook look)
    {
        var r = New(kind).Start(look);
        r.C.Pick(1);
        var owner = (IItemScrollSlotOwner)r.C;
        string slot = SlotNames.Single(s => r.C.ItemAt(s) == 1);
        Assert.That((owner.ScrollSlotDroppedOnBag("another"), r.In), Is.EqualTo((false, 1L)));
        Assert.That((owner.ScrollSlotDroppedOnBag(slot), r.In), Is.EqualTo((true, 0L)));
    }

    /// <summary>One cell of the bag, "bag.uid".</summary>
    sealed class Cells(Rig r) : IInvenSlotOwner
    {
        public long? InvenSlotUid(string name) => IsDragSlot(name) ? long.Parse(name[4..]) : null;
        public Item FindItem(long uid) => r.Inv.GetValueOrDefault(uid);
        public bool IsDragSlot(string name) => name.StartsWith("bag.", StringComparison.Ordinal);
        public void RefreshSlot(string name) { }
        public void SlotDropUnresolved(string name) { }
        public bool CanEquipItem(Item item, int slot, int layer) => false;
        public void RequestEquipItem(Item item, int slot, int layer) { }
    }

    /// <summary>What is dragged out of the bag goes in where the window's slot is, in each of its looks.</summary>
    [GameData]
    [Test]
    public void AnItemDraggedOutOfTheBagGoesIn([ValueSource(nameof(Kinds))] ScrollKind kind, [Values] BoardLook look)
    {
        var r = New(kind).Start(look);
        r.C.Pick(1);
        string slot = SlotNames.First(s => r.C.ItemAt(s) == 1);
        var slots = new BindingRegistry();
        slots.Add((IDragSlotOwner)r.C);
        slots.Add(new Cells(r));
        NotifyDragSlot.SlotDragEnd(slots, ["bag.2", slot]);
        Assert.That(r.In, Is.EqualTo(2));
    }

    // ---- the exchange

    /// <summary>What it takes for an item can come without being asked for, but not while the window waits for its result.</summary>
    [GameData]
    [Test]
    public void AnUpgradesItemOfItsOwnAccordComesInOnlyAtRest([Values] BoardLook look)
    {
        var r = new Upgrading();
        r.Start(look);
        void Comes(long uid) => r.W.OnPacket(new ItemExchangePacket(0) { ScrollUid = Scroll, TargetUid = uid, Ingredients = [new(Stuff, 0, 7)] });
        Comes(2);
        Assert.That(r.In, Is.EqualTo(2));
        Comes(1);
        PressIt(r);
        Comes(2);
        Assert.That((r.In, r.Sent), Is.EqualTo((1L, Once(r))));
    }

    /// <summary>Of two items given one is refused: the window still waits for the other.</summary>
    [GameData]
    [Test]
    public void ARefusedItemLeavesTheOneGivenAfterIt([Values(ScrollKind.Enchant, ScrollKind.Upgrade)] ScrollKind kind, [Values] BoardLook look)
    {
        var r = New(kind).Start(look);
        Hold(r);
        r.C.Pick(1); r.C.Pick(2);
        if (r is Enchanting e) { e.Given.Dequeue(); e.Refuse(); e.Tell(); }
        else { var u = (Upgrading)r; u.Given.Dequeue(); u.Refuse(); u.Tell(); }
        PressIt(r);
        Assert.That((r.In, r.Sent), Is.EqualTo((2L, new[] { r.Request(2) })));
    }

    /// <summary>A window that has gone says nothing of the answers that still come.</summary>
    [GameData]
    [Test]
    public void AnExchangeThatIsClosedSaysNothing([Values] BoardLook look, [Values(0, 1)] int owed)
    {
        var r = new Making { Owed = owed };
        r.Start(look);
        PressIt(r);
        r.C.Close();
        Assert.That(r.W.Owed, Is.EqualTo(owed + 1));
        r.C.Close();
        for (int i = 0; i < 3; i++) r.Refuse();
        Assert.That((r.W.Owed, r.Said.Count), Is.EqualTo((0, 0)));
    }

    // ---- the choice between two rolls

    /// <summary>With the choice on the screen nothing but the choice itself does anything; an answer to a window that is gone neither.</summary>
    [GameData]
    [Test]
    public void AChoiceHoldsAllButItself([Values] BoardLook look, [Values(false, true)] bool pet)
    {
        var r = Rolls(look, pet);
        r.C.Pick(1);
        r.C.Press();
        if (r.Shown.Count > 0) r.Answer(0);
        r.Done(1);
        Assert.That((r.W.State, r.Sent.Count), Is.EqualTo((3, 1)));
        foreach (var (name, act) in Everything(r))
        {
            if (name is "press" or "choose") continue;
            act();
            r.C.BagChanged();
            Assert.That((r.W.State, r.In, r.Sent.Count, r.Said.Count, r.Shown.Count, r.C.InFlight, r.W.Chosen), Is.EqualTo((3, 1L, 1, 0, 0, false, 0)), name);
        }
        r.C.Choose(1);
        r.C.Press();
        Assert.That((r.Sent.Count, r.C.InFlight), Is.EqualTo((2, true)));
        r.C.Close();
        r.Taken(1); r.Refuse();
        Assert.That((r.W.State, r.Said.Count, r.Shown.Count, r.Inv[1].Record.Options.Stat[2].Values.First()), Is.EqualTo((0, 0, 0, 10)));

        r = Rolls(look, pet);
        r.C.Pick(1);
        r.C.Choose(1);
        Assert.That(r.W.Chosen, Is.Zero, "there is no choice yet");
        r.C.Press();
        if (r.Shown.Count > 0) r.Answer(0);
        r.C.Close();
        r.Done(1);
        Assert.That((r.W.State, r.Shown.Count), Is.EqualTo((0, 0)));
    }

    /// <summary>The question what to keep goes with what it is about, and its yes with it.</summary>
    [GameData]
    [Test]
    public void TheQuestionWhatToKeepGoesWithWhatItIsAbout([ValueSource(nameof(Drawn))] BoardLook look,
        [Values("item gone", "keeper gone", "another item", "keeper anew", "closed")] string what)
    {
        var r = Rolls(look, pet: true);
        r.C.Pick(1);
        r.C.Pick(Rolling.Keeper);
        r.C.ToggleLock(1);
        r.C.Press();
        Assert.That((r.Sent.Count, r.Shown.Count), Is.EqualTo((0, 1)));
        var ask = r.Shown[0];
        r.C.Press(); r.C.Pick(2); r.C.Pick(Rolling.Keeper); r.C.ToggleLock(0); r.C.TakeOut(ItemRemakeScrollDialogController.IngredientSlot);
        Assert.That((r.Shown.Count, r.In), Is.EqualTo((1, 1L)), "nothing beside it");
        switch (what)
        {
            case "item gone": r.Inv.Remove(1); r.C.BagChanged(); break;
            case "keeper gone": r.Inv.Remove(Rolling.Keeper); r.C.BagChanged(); break;
            case "another item": r.W.DropTarget(2); break;
            case "keeper anew": r.W.DropIngredient(Rolling.Keeper); break;
            case "closed": r.C.Close(); break;
        }
        Assert.That(r.Shown, Is.Empty);
        ask.Callback(0, ask);
        Assert.That((r.Sent.Count, r.C.InFlight), Is.EqualTo((0, false)));
    }

    // ---- the drawn window

    sealed class BareWindow : ScrollWindowState
    {
        internal readonly List<string> Did = new();
        internal bool Question;
        internal BareWindow()
        {
            Submit = () => Did.Add("press"); Picked = u => Did.Add("pick " + u); Counted = n => Did.Add("count " + n); Kept = r => Did.Add("keep " + r); Chose = s => Did.Add("choose " + s);
            Asked = () => Question;
        }
        protected override void Mark(ScrollDirty what) { }
        public override void Wake() { }
        internal void Pass(double s) => Step(s);
        internal string[] All()
        {
            Did.Clear();
            Press(); Pick(1); Keep(0); Choose(1); SetCount(5); StepCount(4);
            Pass(1);
            return [.. Did];
        }
    }

    /// <summary>The drawn window lets nothing through beside a question, while it waits, or for the second half of a double press.</summary>
    [Test]
    public void TheDrawnWindowAsksNothingBesideAQuestion()
    {
        var w = new BareWindow();
        var board = new ScrollBoard { On = true, Count = new ScrollCount(2, 1, 9, true), Values = new ScrollValues("a\nb", 2, [], true), Choice = new ScrollChoice("a", 1, "b", 1, 0) };
        w.Show(board);
        string[] all = ["press", "pick 1", "keep 0", "choose 1", "count 5", "count 9"];
        Assert.That(w.All(), Is.EqualTo(all));
        w.Question = true;
        Assert.That(w.All(), Is.Empty);
        w.Question = false;
        w.Show(board with { Waiting = true });
        Assert.That(w.All(), Is.Empty);
        w.Show(board);
        w.Did.Clear();
        w.Press(); w.Press();
        w.Pass(ScrollWindowState.DoublePress / 2);
        w.Press();
        w.Pass(ScrollWindowState.DoublePress / 2);
        w.Press();
        Assert.That(w.Did, Is.EqualTo(new[] { "press" }), "each press counts anew");
        w.Pass(ScrollWindowState.DoublePress);
        w.Press();
        Assert.That(w.Did, Has.Count.EqualTo(2));
    }
}
