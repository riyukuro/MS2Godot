using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;
using Ms2.Ui.Shop;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The item lock as the engine draws it for a mouse and as the page of a phone, over the real controller and the lock's own state
/// (needs MS2_DATA).</summary>
[DataFixture]
public class ItemLockWindowTests
{
    static readonly BoardLook[] Looks = { BoardLook.Desktop, BoardLook.Phone };
    static readonly PhoneScreen[] Screens = { PhonePartsTests.Phone, new(2400, 1080, 400, Left: 110), new(1280, 720, 267, Left: 60), new(1280, 720, 320) };

    sealed class Rig
    {
        public readonly ItemLockBook Book = new();
        public readonly List<IOutPacket> Sent = new();
        public readonly List<MessageBoxData> Boxes = new();
        /// <summary>The boxes on the screen.</summary>
        public readonly List<MessageBoxData> Shown = new();
        public readonly Dictionary<long, Item> Inv = new();
        public readonly ItemBook Items = new() { TabOf = _ => 0, BaseSlots = _ => 48 };
        public readonly UiModel Model = ProgressData.Of.Model(50);
        public readonly ItemLockDialogController C;
        public ProgressHand Pc;
        public PhoneHand Finger;
        public PhoneLockHost Page;
        public InventoryController Bag;
        public long Now;
        readonly PhoneScreen? screen;
        readonly double text;
        readonly int id;
        Action unload;

        public Rig(BoardLook look, int items = 6, PhoneScreen? on = null, double size = 1)
        {
            (screen, text) = (on, size);
            Book.Send = Sent.Add;
            Book.Find = u => Inv.GetValueOrDefault(u)?.Record;
            Book.CanBeLocked = i => i.LockState != 1;
            Book.StoreItem = i => Inv[i.Uid].Record = i;
            C = new ItemLockDialogController { Book = Book, FindItem = u => Inv.GetValueOrDefault(u), QuestionStands = Shown.Contains, Clock = () => Now };
            C.ShowData = d => { Boxes.Add(d); Shown.Add(d); };
            id = Enumerable.Range(11300001, 2000).First(i => !string.IsNullOrEmpty(Model.Tables.ItemName(i)) && Model.Tables.Items.Get(i) != null);
            for (int i = 1; i <= items; i++)
            {
                var it = Item.Create(Model.Tables.Items, id, 1);
                (it.Uid, it.Rarity, it.Slot) = (i, 1, i - 1);
                it.Record = Record(id, i, 0);
                Inv[i] = it;
                Items.Apply(new ItemMessage.Add(it.Record));
            }
            Open(look);
            Sent.Clear();
        }

        static EquipItem Record(int id, long uid, byte state) =>
            new() { Id = id, Uid = uid, InventorySlot = (short)(uid - 1), Amount = 1, Rarity = 1, LockState = state };

        void Open(BoardLook look)
        {
            (Finger, Page, Bag) = (null, null, null);
            if (look == BoardLook.Desktop)
            {
                if (Pc == null) Pc = new ProgressHand(C, Model, false, () => { var h = new ItemLockWindowHost(C); return (h, h.Window); }, null);
                else Pc.Reopen(false);
                unload = Pc.Close;
                return;
            }
            var page = new PhoneLockWindow(PhoneHand.KitOf(screen, text));
            page.ShutBag = () => { if (page.Bag is { } b && !b.Controller.IsClosed) b.Controller.CloseAtOnce(); };
            Finger = new PhoneHand(page);
            page.Clock = Finger.Clock;
            Page = new PhoneLockHost(C, page);
            var host = new UiHost(Page.Player, C, Model);
            (Page.Player.StageW, Page.Player.StageH) = (1280, 720);
            Page.Player.Translate = static k => k.TrimStart('$');
            Assert.That(host.Load(), Is.True, "it opens");
            for (int i = 0; i < 5; i++) Page.Player.Tick();
            var drawn = Page;
            unload = () => { host.Unload(); drawn.Release(); };
            OpenBag(page);
        }

        void OpenBag(PhoneLockWindow page)
        {
            Bag = new InventoryController { View = new InventoryView(Items) };
            var (bag, host) = (Bag, new PhoneShopBagHost(Bag));
            page.ShowBag(host.Bag);
            bag.Unloaded += () => { host.Release(); page.BagGone(host.Bag); };
            (host.Player.StageW, host.Player.StageH) = (1280, 720);
            host.Player.Translate = static k => k.TrimStart('$');
            Assert.That(new UiHost(host.Player, bag, Model).Load(), Is.True);
            for (int i = 0; i < 5; i++) { host.Player.Tick(); bag.Process(); }
            page.Settle();
        }

        /// <summary>The open window in its other form, as the hud replaces it.</summary>
        public void Switch(BoardLook look) { unload(); Open(look); }

        // what the player does

        public ItemLockView View => C.Native;
        /// <summary>A press of the button; two at once are one double press.</summary>
        public void Press(int times = 1) { Run(0.5); for (int i = 0; i < times; i++) PressNow(); }
        void PressNow() { if (Page != null) Finger.Tap(Page.Window.Materials, "submit"); else Pc.Click(LockSpot.Submit); }
        public void Tab(int tab) { if (Page != null) Finger.Tap(Page.Window.Materials, "page " + tab); else Pc.Click(LockSpot.Tab, tab); }
        public bool Lit => Page != null ? !Finger.Part(Page.Window.Materials, "submit").Off : Pc.Lit(LockSpot.Submit);

        public void Run(double seconds)
        {
            Now += (long)(seconds * 1000);
            if (Page == null) Pc.Run(seconds);
            else
            {
                Finger.Run(seconds);
                for (double t = 0; t < seconds; t += 1 / 60.0)
                {
                    Page.Player.Tick();
                    if (Page.Running) Page.Advance(1 / 60.0);
                }
            }
            C.Tick();
        }

        public void TapBag(long uid)
        {
            for (int i = 0; i < Page.Window.Bag.Slots; i++)
                if (Bag.ShownUidAt(i) == uid) { Finger.Tap(Page.Window.Items, "slot " + i); return; }
            Assert.Fail($"the bag shows item {uid}");
        }

        public void Answer(int button)
        {
            var b = Shown[^1];
            Shown.Remove(b);
            b.Callback(button, b);
        }

        // what the server says

        public void Put(params long[] uids) { foreach (long u in uids) Book.Apply(new ItemLockMessage.Locked(u, Free())); }
        short Free() { short i = 0; while (Book[i] != 0) i++; return i; }
        public void Applied(byte state, params long[] uids) =>
            Book.Apply(new ItemLockMessage.Applied(uids.Select(u => (u, Record(id, u, state))).ToArray()));

        public int Confirms => Sent.Count(p => p is ItemLockConfirmRequest);
        public int Resets => Sent.Count(p => p is ItemLockResetRequest);
        public long[] Listed => Enumerable.Range(0, ItemLockBook.Slots).Select(i => Book[i]).Where(u => u != 0).ToArray();
    }

    [GameData]
    [Test]
    public void OneYesSendsOneRequestHoweverOftenItIsPressed([ValueSource(nameof(Looks))] BoardLook look, [Values] bool unlock)
    {
        var r = new Rig(look);
        if (unlock)
        {
            foreach (var i in r.Inv.Values) i.Record.LockState = 1;
            r.Tab(1);
        }
        Assert.That(r.Lit, Is.False, "nothing is listed");
        r.Press();
        Assert.That(r.Boxes, Is.Empty);
        r.Put(1, 2);
        Assert.That(r.Lit, Is.True);
        r.Press(2);
        Assert.That((r.Boxes.Count, r.Confirms), Is.EqualTo((1, 0)), "a double press asks once");
        var box = r.Boxes[0];
        r.Answer(0);
        box.Callback(0, box); box.Callback(0, box);
        Assert.That((r.Confirms, r.Lit), Is.EqualTo((1, false)), "yes, once; the button waits");
        r.Press(2);
        Assert.That((r.Boxes.Count, r.Confirms), Is.EqualTo((1, 1)), "nothing more while the answer is out");
        r.Applied((byte)(unlock ? 2 : 1), 1, 2);
        Assert.That((r.Listed.Length, r.Lit, r.View.Waits), Is.EqualTo((0, false, false)), "done: the list is empty");
        r.Put(3);
        Assert.That(r.Lit, Is.True, "and the next can be asked for");
    }

    [GameData]
    [Test]
    public void NoAndEscapeSendNothingAndItCanBeAskedAgain([ValueSource(nameof(Looks))] BoardLook look, [Values(1, 2, -1)] int button)
    {
        var r = new Rig(look);
        r.Put(1);
        r.Press();
        r.Answer(button);
        Assert.That((r.Sent.Count, r.Lit), Is.EqualTo((0, true)));
        r.Press();
        Assert.That(r.Boxes, Has.Count.EqualTo(2));
        r.Answer(0);
        Assert.That(r.Confirms, Is.EqualTo(1));
    }

    [GameData]
    [Test]
    public void ARefusedALateAndALostAnswerGiveTheButtonBack([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look);
        r.Put(1);
        r.Press(); r.Answer(0);
        r.Book.Apply(new ItemLockMessage.Result(3));
        Assert.That((r.Listed.Length, r.Lit), Is.EqualTo((1, true)), "refused: the list stays and can be sent again");
        r.Press(); r.Answer(0);
        r.Run(4);
        Assert.That(r.Lit, Is.False, "it still waits");
        r.Run(2);
        Assert.That((r.Lit, r.Confirms), Is.EqualTo((true, 2)), "given up, and nothing sent by itself");
        r.Applied(1, 1);
        Assert.That((r.Listed.Length, r.Lit), Is.EqualTo((0, false)), "the late answer still counts");
    }

    /// <summary>A map change drops a box that waits behind another one without an answer.</summary>
    [GameData]
    [Test]
    public void AQuestionThatWentUnansweredDoesNotHoldTheButton([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look);
        r.Put(1);
        r.Press();
        r.Shown.Clear();
        r.Press();
        Assert.That(r.Boxes, Has.Count.EqualTo(2));
        r.Boxes[0].Callback(0, r.Boxes[0]);
        Assert.That(r.Confirms, Is.Zero, "the first one is gone");
        r.Answer(0);
        Assert.That(r.Confirms, Is.EqualTo(1));
    }

    /// <summary>The question is about what was listed: the other page, an empty list and the close take it back.</summary>
    [GameData]
    [Test]
    public void AnAnswerToAnOldQuestionSendsNothing([ValueSource(nameof(Looks))] BoardLook look, [Values("tab", "empty", "close")] string how)
    {
        var r = new Rig(look);
        r.Put(1);
        r.Press();
        var box = r.Boxes[0];
        if (how == "tab") r.Tab(1);
        else if (how == "empty") r.Book.Apply(new ItemLockMessage.Removed(1));
        else r.C.Close();
        box.Callback(0, box);
        Assert.That(r.Confirms, Is.Zero);
    }

    [GameData]
    [Test]
    public void ItClosesWhileItWaits([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look);
        r.Put(1);
        r.Press(); r.Answer(0);
        Assert.That(r.C.EscapeKey(), Is.True);
        r.C.EscapeKey();
        r.Run(2);
        Assert.That((r.C.IsClosed, r.Resets, r.Book.DialogOpen), Is.EqualTo((true, 1, false)), "closed, and the server told once");
        r.Applied(1, 1);
        Assert.That(r.Confirms, Is.EqualTo(1));
    }

    [GameData]
    [Test]
    public void TheOtherTabDropsTheListAndTheOpenOneKeepsIt([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look);
        r.Put(1, 2);
        r.Tab(0);
        Assert.That((r.Listed.Length, r.Sent.Count), Is.EqualTo((2, 0)));
        r.Tab(1);
        Assert.That((r.Listed.Length, r.Resets, r.View.Tab, r.View.Any), Is.EqualTo((0, 1, 1, false)));
    }

    /// <summary>The switch of the options and of the screen: the list, the page and the request that is out stay.</summary>
    [GameData]
    [Test]
    public void TheOtherFormKeepsTheListAndTheRequest([ValueSource(nameof(Looks))] BoardLook look)
    {
        var other = look == BoardLook.Desktop ? BoardLook.Phone : BoardLook.Desktop;
        var r = new Rig(look);
        foreach (var i in r.Inv.Values) i.Record.LockState = 1;
        r.Tab(1);
        r.Put(1, 2);
        r.Sent.Clear();
        r.Switch(other);
        Assert.That((r.Sent.Count, r.View.Tab, r.Listed.Length, r.Lit), Is.EqualTo((0, 1, 2, true)));
        r.Press(); r.Answer(0);
        r.Switch(look);
        Assert.That((r.Confirms, r.Resets, r.Lit), Is.EqualTo((1, 0, false)), "it still waits");
        r.Applied(2, 1, 2);
        Assert.That((r.View.Any, r.View.Waits), Is.EqualTo((false, false)));
    }

    [GameData]
    [Test]
    public void TheRightButtonTakesAnItemOut()
    {
        var r = new Rig(BoardLook.Desktop);
        r.Put(1, 2);
        var w = r.Pc.Pc;
        void Right(int slot)
        {
            var p = w.PlaceOf(new((int)LockSpot.Slot, slot)).Value;
            w.RightDown(p.X + 20, p.Y + 20);
            w.RightUp(p.X + 20, p.Y + 20);
        }
        Right(5);
        Assert.That(r.Sent, Is.Empty, "an empty slot");
        Right(1);
        Assert.That(r.Sent.Single(), Is.EqualTo(new ItemLockRemoveRequest(2)));
        r.Pc.Redraws("the item went", () => r.Book.Apply(new ItemLockMessage.Removed(2)));
        Assert.That(r.View.Slots[1], Is.Null);
    }

    [GameData]
    [Test]
    public void ATapListsAnItemOfTheBagAndAnotherTakesItOff()
    {
        var r = new Rig(BoardLook.Phone);
        r.TapBag(3); r.TapBag(3);
        Assert.That(r.Sent.Single(), Is.EqualTo(new ItemLockSelectRequest(0, 3)), "a double tap is one tap");
        r.Put(3);
        r.Run(1);
        r.TapBag(3);
        Assert.That(r.Sent[^1], Is.EqualTo(new ItemLockRemoveRequest(3)));
        r.Book.Apply(new ItemLockMessage.Removed(3));
        r.Run(1);
        r.Inv[4].Record.LockState = 1;
        int before = r.Sent.Count;
        r.TapBag(4);
        Assert.That(r.Sent, Has.Count.EqualTo(before), "a locked item is not for this page");
    }

    [GameData]
    [Test]
    public void AFullListShowsEveryItem([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look, ItemLockBook.Slots);
        r.Put(Enumerable.Range(1, ItemLockBook.Slots).Select(i => (long)i).ToArray());
        Assert.That(r.View.Slots.Count(s => s != null), Is.EqualTo(ItemLockBook.Slots));
        if (r.Page != null) r.Finger.PartsFit("full");
        else Assert.That(r.Pc.Pc.PlaceOf(new((int)LockSpot.Slot, ItemLockBook.Slots - 1)), Is.Not.Null);
    }

    [GameData]
    [Test]
    public void ThePhonePageFits([ValueSource(nameof(Screens))] PhoneScreen on, [Values(1, 1.5, 2)] double size)
    {
        var r = new Rig(BoardLook.Phone, 12, on, size);
        r.Finger.PartsFit("empty");
        r.Put(1, 2, 3, 4, 5, 6, 7);
        r.Finger.PartsFit("seven");
        r.Press(); r.Answer(0);
        r.Finger.PartsFit("waits");
        r.Tab(1);
        r.Finger.PartsFit("the other page");
    }

    [GameData]
    [Test]
    public void APadReachesEverythingAndTheWindowRestsForNothing()
    {
        var r = new Rig(BoardLook.Desktop);
        r.Put(1, 2);
        var f = r.Pc.PadReachesAll();
        Assert.That(f.StandOn((int)LockSpot.Slot, 1), Is.True);
        f.Act(PadAct.Confirm);
        Assert.That(r.Sent.Single(), Is.EqualTo(new ItemLockRemoveRequest(2)), "a pad's press takes the item out");
        r.Pc.RestsForNothing();
    }

    [GameData]
    [Test]
    public void ThePhonePageRestsForNothing()
    {
        var r = new Rig(BoardLook.Phone);
        r.Put(1, 2);
        r.Run(3);
        var page = r.Page.Window;
        Assert.That(page.Counting, Is.False);
        void Frames() { for (int i = 0; i < 100; i++) page.Advance(1 / 60.0); }
        Frames();
        Assert.That(Alloc.Least(Frames), Is.Zero);
    }

    [GameData]
    [Test]
    public void ASmallStageShowsTheWholeWindow([Values] bool bagOpen)
    {
        var r = new Rig(BoardLook.Desktop);
        UiHost bag = null;
        if (bagOpen)
        {
            var c = new InventoryController { View = new InventoryView(r.Items) };
            var host = new BagWindowHost(c);
            (host.Player.StageW, host.Player.StageH) = (426, 240);
            host.Player.Translate = static k => k.TrimStart('$');
            Assert.That((bag = new UiHost(host.Player, c, r.Model)).Load(), Is.True);
            r.C.OpenInventory = () => c;
        }
        var window = r.Pc.Pc;
        r.C.Layout(426, 240);
        var (x, y) = r.C.Position();
        double fit = r.View.Fit;
        Assert.That(fit, Is.LessThan(1));
        Assert.That(x >= 0 && y >= 0 && x + window.Width * fit <= 426 && y + window.Height * fit <= 240, Is.True, $"at {x} {y}, {fit} of its size");
        Assert.That(r.Pc.PcHost.Entity.scaleX, Is.EqualTo(fit), "it is drawn as small");
        r.C.Layout(1280, 720);
        Assert.That((r.View.Fit, r.Pc.PcHost.Entity.scaleX), Is.EqualTo((1.0, 1.0)), "with room again it has its size");
        bag?.Unload();
    }
}
