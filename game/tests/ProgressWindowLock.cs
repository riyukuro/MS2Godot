using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>The item lock beside the bag, and on phones with the bag inside: the server is the check itself, which answers when it is told to.</summary>
sealed class LockCase : TableCase
{
    const long First = 8001;
    const int Many = 24;
    public override string MovieField => "itemLockMovie";
    public override string ControllerField => "itemLock";
    public override Type Page => typeof(PhoneLockWindow);
    ItemBook Items => D.Field<ItemBook>("offlineBook");
    ItemLockDialogController C => (ItemLockDialogController)D.Controller;
    LockStock stock;
    long[] listed => stock.Listed;
    ItemLockBook book => stock.Book;

    public override void Prepare()
    {
        D.Call("OfflineInventory");
        stock = new LockStock(Items, Model.Tables, First, Many, D.Sent.Add);
        D.Check(stock.Count == Many, "the data has items to lock");
    }

    public override void Open() => D.Call("ShowItemLock", stock.Window());

    void Choose(int count, int from = 0) { for (int i = 0; i < count; i++) C.Pick(First + from + i); }

    public override async Task Pictures()
    {
        await D.Look("empty");
        Choose(3);
        await D.Seconds(0.3);
        await D.Look("three");
        if (!D.WalksAlong || ProgressWindowCheck.Phone) return;
        await D.On(195, 68, true);
        await D.Seconds(0.3);
        await D.Look("unlock");
        await D.On(50, 68, true);
        Choose(18);
        await D.Seconds(0.3);
        await D.Look("full");
        await D.On(200, 340);
        await D.Look("over-button", aside: false);
    }

    void Answer()
    {
        var done = listed.Where(static uid => uid != 0).Select(static uid => (uid, (EquipItem)null)).ToArray();
        Array.Clear(listed);
        book.Apply(new ItemLockMessage.Applied(done));
    }

    /// <summary>From the listed items to the answer: two presses ask once, a no sends nothing, a yes once, and nothing more until the answer.</summary>
    async Task Asks(Func<int, Task> press)
    {
        D.Sent.Clear();
        await press(2);
        await D.Seconds(0.3);
        D.Nothing("two presses only ask");
        await D.Look("ask", measure: false);
        await D.Press(Key.Escape);
        await D.Seconds(0.5);
        D.Nothing("a no");
        D.Check(D.IsOpen && C.Native.Any, "a no leaves the window and its list");
        await press(1);
        await D.Seconds(0.3);
        await D.Press(Key.Enter);
        await D.Seconds(0.5);
        D.Once<ItemLockConfirmRequest>("a yes");
        D.Check(C.Native.Waits, "the window waits for the answer");
        await D.Look("waits", measure: false);
        Answer();
        await D.Seconds(0.3);
        D.Check(!C.Native.Waits && !C.Native.Any, "the answer empties the list");
        D.Sent.Clear();
    }

    public override async Task Mouse(PlacedWindow window)
    {
        var w = (ItemLockWindow)window;
        D.Check(D.Field<UiController>("inventory") is { IsClosed: false }, "the bag stands beside it");
        D.Sent.Clear();
        await D.Over((int)LockSpot.Slot, 1);
        await D.Seconds(0.6);
        await D.Look("tip", aside: false);
        await D.Click(LockSpot.Slot, 1, button: MouseButton.Right);
        D.Once<ItemLockRemoveRequest>("the right button takes an item out");
        await Asks(times => D.Click(LockSpot.Submit, 0, times));
        await D.Click(LockSpot.Tab, 1);
        await D.Seconds(0.3);
        D.Check(w.View.Tab == ItemLockView.Unlock, "the second tab opens");
        D.Sent.Clear();
        Choose(4, Many - 4);
        await D.Seconds(0.3);
        await D.Look("unlock");
        await D.Click(LockSpot.Tab, 0);
        Choose(ItemLockBook.Slots + 1);
        await D.Seconds(0.3);
        await D.Look("full");
        await D.Over((int)LockSpot.Submit);
        await D.Look("over-button", aside: false);
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneLockWindow)page;
        D.Check(w.Bag != null, "the bag is inside the page");
        D.Sent.Clear();
        await D.Tap(w.Items, "slot 5");
        D.Once<ItemLockSelectRequest>("a tap on an item lists it");
        await D.Look("four");
        await D.Tap(w.Items, "slot 5");
        D.Once<ItemLockRemoveRequest>("a second one takes it off");
        await Asks(times => D.Tap(w.Materials, "submit", times));
        await D.Tap(w.Materials, "page 1");
        Choose(4, Many - 4);
        await D.Seconds(0.3);
        await D.Look("unlock");
        await D.Tap(w.Materials, "page 0");
        Choose(ItemLockBook.Slots + 1);
        await D.Seconds(0.3);
        await D.Look("full");
    }
}
