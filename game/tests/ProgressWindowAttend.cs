using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>The attendance over a server that is the check itself (<see cref="AttendStock"/>).</summary>
sealed class AttendCase : TableCase
{
    public override string MovieField => "attendGiftMovie";
    public override string ControllerField => "attendGift";
    public override Type Page => typeof(PhoneAttendGiftWindow);
    AttendGiftDialogController C => (AttendGiftDialogController)D.Controller;
    AttendStock stock;
    readonly List<string> pages = new();

    public override void Prepare()
    {
        stock = new AttendStock(Model.Tables, ProgressWindowCheck.Phone || Settings.TextSize != 100);
        D.Check(stock.Gifts > 100, "the data has gifts");
    }

    // the server of the last opening is gone with what it was told
    public override void Open()
    {
        stock = new AttendStock(Model.Tables, ProgressWindowCheck.Phone || Settings.TextSize != 100);
        D.Call("ShowAttendGift", stock.Window(pages.Add));
    }

    public override async Task Pictures()
    {
        await D.Look("open");
        C.SelectEventByIndex(1);
        await D.Seconds(0.3);
        await D.Look("points");
        C.SelectEventByIndex(2);
        await D.Seconds(0.3);
        await D.Look("short");
        C.SelectEventByIndex(0);
        if (!D.WalksAlong || ProgressWindowCheck.Phone) return;
        await D.On(370, 640);
        await D.Look("over-button", aside: false);
        await D.On(370, 118);
        await D.Look("over-event", aside: false);
    }

    void Only<T>(string what) { D.Check(stock.Sent.Count == 1 && stock.Sent[0] is T, $"{what}: sent {string.Join("; ", stock.Sent)}"); stock.Sent.Clear(); }
    void Nothing(string what) { D.Check(stock.Sent.Count == 0, $"{what}: sent {string.Join("; ", stock.Sent)}"); stock.Sent.Clear(); }

    /// <summary>The early participation and the points: a question once, a yes once, and nothing more until the answer.</summary>
    async Task Asks(Func<int, Task> pay, Func<int, Task> use, Func<int, Task> pick)
    {
        await D.Look("open");
        stock.Sent.Clear();
        await pay(2);
        await D.Seconds(0.3);
        Nothing("two presses only ask");
        await D.Look("ask", measure: false);
        await D.Press(Key.Escape);
        await D.Seconds(0.5);
        Nothing("a no");
        D.Check(D.IsOpen, "a no leaves the window");
        await pay(1);
        await D.Seconds(0.3);
        await D.Press(Key.Enter);
        await D.Seconds(0.5);
        Only<AttendanceEarlyParticipation>("a yes");
        D.Check(!C.Native.CanPay, "the button waits for the answer");
        await D.Look("waits");
        int before = C.Native.Today;
        stock.Pays();
        await D.Seconds(0.3);
        D.Check(C.Native.CanPay && C.Native.Today == before + 1, "the answer brings the next day");
        stock.Midnight();
        await D.Seconds(0.3);
        D.Check(C.Native.Today == before + 2 && !C.Native.Days[before + 2].Taken, "midnight brings a day that is not taken yet");
        await D.Look("next-day");

        await pick(1);
        await D.Seconds(0.3);
        D.Check(C.Native.Chosen == 1 && C.Native.CanUse, "the second event has points");
        await D.Look("points");
        await use(2);
        Only<AttendanceSelectEvent>("two presses spend once");
        stock.Spends();
        await D.Seconds(0.3);
        D.Check(!C.Native.CanUse, "nothing is left to spend");
        await D.Look("spent");
        await pick(2);
        await D.Seconds(0.3);
        await D.Look("short");
        await pick(0);
        await D.Seconds(0.3);
    }

    public override async Task Mouse(PlacedWindow window)
    {
        await Asks(n => D.Click(AttendSpot.Pay, 0, n), n => D.Click(AttendSpot.Use, 0, n), i => D.Click(AttendSpot.Event, i));
        await D.Over((int)AttendSpot.Day, 3);
        await D.Seconds(0.6);
        await D.Look("tip", aside: false);
        pages.Clear();
        await D.Click(AttendSpot.Detail);
        D.Check(pages.Count == 1, "the event's page opens");
        await D.Over((int)AttendSpot.Pay);
        await D.Look("over-button", aside: false);
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneAttendGiftWindow)page;
        await Asks(n => D.Tap(w.Events, "pay", n), n => D.Tap(w.Events, "use", n), i => D.Tap(w.Events, "event " + i));
        await D.Tap(w.Days, "day 4");
        await D.Look("gift");
        D.Check(w.PopupName != null, "a tap tells about the gift");
        w.Back();
        pages.Clear();
        await D.Tap(w.Events, "detail");
        D.Check(pages.Count == 1, "the event's page opens");
    }
}
