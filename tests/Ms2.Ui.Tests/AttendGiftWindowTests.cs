using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

using Hand = WindowHand<PhoneProgressWindow, PhoneProgressHost>;

/// <summary>The attendance as the engine draws it for a mouse and as the page of a phone, over the real controller and the attendance's own
/// state (needs MS2_DATA).</summary>
[DataFixture]
public class AttendGiftWindowTests
{
    const long Day = 86400, Start = 1_798_426_800;
    const int Potion = 20000004;
    static readonly PhoneScreen[] Screens = { PhonePartsTests.Phone, new(2400, 1080, 400, Left: 110), new(1280, 720, 267, Left: 60), new(1280, 720, 320) };

    internal sealed class Rig
    {
        public long Now = Start + Day / 2;
        public readonly AttendEvents Events = new();
        public readonly GameEventUserValues Values;
        public readonly AttendGiftState State;
        public readonly AttendGiftDialogController C;
        public readonly List<IOutPacket> Sent = new();
        public readonly List<MessageBoxData> Boxes = new();
        public readonly List<string> Pages = new();
        public readonly Hand Hand;
        public AttendGiftView View => C.Native;
        public bool Phone => Hand.Page != null;

        public Rig(bool phone, PhoneScreen? screen = null, double text = 1, AttendGiftEvent[] events = null)
        {
            Values = new GameEventUserValues(() => Now);
            State = new AttendGiftState(Events, Values, () => Now, static s => s);
            Begin(events ?? [Event(1, 1, 28), Event(2, 0, 20, points: true), Event(3, 2, 14, points: true, name: "A Very Long Name Of An Attendance In December")]);
            Value(0x66, 1, 9); Value(0x65, 1, Now);
            Value(0x69, 2, 12);
            C = new AttendGiftDialogController(State)
            {
                Send = Sent.Add, ShowBox = Boxes.Add, FindItemUid = static _ => 0, ActionKeyDown = static _ => false, IsPreviewHudOn = static () => false,
                ShowDetail = Pages.Add, QuestionStands = _ => true, Clock = () => (long)((Hand?.Now ?? 0) * 1000),
            };
            Value(100, 0, 1);
            Hand = new Hand(C, ProgressData.Of.Model(50), phone, () => { var h = new AttendGiftWindowHost(C); return (h, h.Window); },
                kit => { var p = new PhoneAttendGiftWindow(kit); C.Native = p.View; return (p, new PhoneProgressHost(C, p, () => { if (C.Native == p.View) C.Native = null; })); },
                screen, text, PhoneAttendGiftWindow.LayoutWidth);
            Hand.Each = C.Tick;
        }

        public void Begin(params AttendGiftEvent[] e) =>
            Events.Apply(new GameEventMessage(0, Array.Empty<ShutdownInteractObjectEvent>(), Array.Empty<int>(), false) { AttendGiftEvents = e });
        public void Value(int type, int id, long value) => Values.Apply(new GameEventUserValueMessage(1, 0, new[] { new GameEventVariable(type, id, value.ToString(), Now + 90 * Day) }));

        public void Pay() { if (Phone) Hand.Tap("pay"); else Hand.Click(AttendSpot.Pay); }
        public void Use() { if (Phone) Hand.Tap("use"); else Hand.Click(AttendSpot.Use); }
        public void Pick(int i) { if (Phone) Hand.Tap("event " + i); else Hand.Click(AttendSpot.Event, i); Hand.Run(0.5); }
        public int Count<T>() => Sent.Count(p => p is T);
        public bool Answer(int box, int button) => Boxes[box].Callback(button, Boxes[box]);
        /// <summary>The server's answers.</summary>
        public void Refuses() => State.OnAttendance(new AttendanceMessage.Error(1));
    }

    static AttendGiftEvent Event(int id, byte pay, int gifts, bool points = false, string name = null) =>
        new(id, Start - 9 * Day, Start + 21 * Day, name ?? "Event " + id, "page", false, !points, 0, 0, 0, pay, 3, 50_000, 0,
            Enumerable.Range(1, gifts).Select(i => new GuildStorageItem(Potion, 1, i, false, false, false, false)).ToArray());

    [GameData]
    [Test]
    public void APayInMeratsIsToldToTheServerBeforeItsQuestionAndAPayInMesosIsNot([Values] bool phone, [Values(1, 2)] byte pay)
    {
        var r = new Rig(phone, events: [Event(3, pay, 14)]);
        r.Pay(); r.Pay();
        Assert.That((r.Boxes.Count, r.Count<AttendanceMeratPay>(), r.Count<AttendanceEarlyParticipation>()), Is.EqualTo((1, pay == 2 ? 1 : 0, 0)));
        r.Answer(0, 0);
        Assert.That((r.Count<AttendanceMeratPay>(), r.Count<AttendanceEarlyParticipation>()), Is.EqualTo((pay == 2 ? 1 : 0, 1)));
    }

    [GameData]
    [Test]
    public void OneYesSendsOneRequestHoweverOftenItIsPressed([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Pay(); r.Pay();
        Assert.That((r.Boxes.Count, r.Count<AttendanceEarlyParticipation>()), Is.EqualTo((1, 0)), "one question");
        r.Answer(0, 0); r.Answer(0, 0);
        Assert.That((r.Count<AttendanceEarlyParticipation>(), r.View.CanPay), Is.EqualTo((1, false)));
        r.Hand.Run(0.5);
        if (!phone) r.Pay();
        r.C.OnPay();
        Assert.That(r.Boxes, Has.Count.EqualTo(1), "nothing is asked while the answer is out");
        r.Refuses();
        Assert.That(r.View.CanPay, Is.True, "refused: it can be asked again");
        r.Hand.Run(0.5);
        r.Pay();
        r.Answer(1, 1);
        Assert.That((r.Boxes.Count, r.Count<AttendanceEarlyParticipation>(), r.View.CanPay), Is.EqualTo((2, 1, true)), "a no sends nothing");
    }

    [GameData]
    [Test]
    public void ALostAnswerGivesTheButtonsBack([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Pay(); r.Answer(0, 0);
        r.Pick(1);
        r.Use(); r.C.SendSelectedEventRequest();
        Assert.That((r.Count<AttendanceSelectEvent>(), r.View.CanUse), Is.EqualTo((1, false)));
        r.Hand.Run(30);
        Assert.That((r.View.CanUse, r.Count<AttendanceSelectEvent>()), Is.EqualTo((true, 1)), "given up, and nothing sent by itself");
        r.Pick(0);
        Assert.That(r.View.CanPay, Is.True);
    }

    /// <summary>Each waits its own time: the one that was asked first does not wait for the other.</summary>
    [GameData]
    [Test]
    public void OfTwoLostAnswersEachGivesItsOwnButtonBack([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Pay(); r.Answer(0, 0);
        r.Hand.Run(3);
        r.C.SelectEventByIndex(1);
        r.C.SendSelectedEventRequest();
        r.C.SelectEventByIndex(0);
        Assert.That(r.View.CanPay, Is.False);
        r.Hand.Run(3);
        Assert.That(r.View.CanPay, Is.True);
        r.C.SelectEventByIndex(1);
        Assert.That(r.View.CanUse, Is.False, "the other still waits");
    }

    /// <summary>The question names the price of one event.</summary>
    [GameData]
    [Test]
    public void AQuestionGoesWithItsEvent([Values] bool phone, [Values("other event", "event ends", "close")] string how)
    {
        var r = new Rig(phone);
        r.Pay();
        if (how == "other event") r.C.SelectEventByIndex(1);
        else if (how == "event ends") { r.State.RemoveEvent(r.State.Selected); r.C.RefreshAll(); }
        else r.C.Close();
        r.Hand.Run(1);
        r.Answer(0, 0);
        Assert.That(r.Count<AttendanceEarlyParticipation>(), Is.Zero);
    }

    [GameData]
    [Test]
    public void AtTheServersMidnightTheNextDayBegins([Values] bool phone)
    {
        var r = new Rig(phone);
        Assert.That((r.View.Today, r.View.Days[8].Taken), Is.EqualTo((8, true)), "the ninth day is taken");
        long today = r.State.Today, night = r.Now;
        while (r.State.Today == today) r.Now = night += 60;
        r.Now = night - 60;
        r.Hand.Run(0.1);
        Assert.That(r.View.Today, Is.EqualTo(8));
        r.Now = night;
        r.Hand.Run(0.1);
        Assert.That((r.View.Today, r.View.Days[8].Taken, r.View.Days[9].Taken), Is.EqualTo((9, true, false)), "the tenth, not taken yet");
        r.Value(0x66, 1, 10); r.Value(0x65, 1, r.Now);
        r.C.RefreshAll();
        Assert.That((r.View.Today, r.View.Days[9].Taken), Is.EqualTo((9, true)), "and taken when the server says so");
        Assert.That(r.Sent.Where(p => p is not AttendanceWindowOpened), Is.Empty, "the client asks for nothing by itself");
    }

    [GameData]
    [Test]
    public void TheOtherFormShowsTheSameEventAndTellsTheServerNothing([Values] bool phone)
    {
        var r = new Rig(phone);
        Assert.That(r.Count<AttendanceWindowOpened>(), Is.EqualTo(1));
        r.Pick(1);
        r.Hand.Switch(!phone, r.C.Keep);
        Assert.That((r.Phone, r.View.Chosen, r.Count<AttendanceWindowOpened>()), Is.EqualTo((!phone, 1, 1)));
        r.Hand.Run(0.5);
        r.Use();
        Assert.That(r.Count<AttendanceSelectEvent>(), Is.EqualTo(1));
        r.Hand.Switch(phone, r.C.Keep);
        Assert.That(r.View.CanUse, Is.False, "it still waits");
    }

    [GameData]
    [Test]
    public void AnEventWithBothButtonsShowsBoth([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Value(0x69, 3, 4);
        r.Pick(2);
        Assert.That((r.View.PayLabel != null, r.View.UseLabel != null), Is.EqualTo((true, true)));
        r.Use();
        r.Hand.Run(0.5);
        Assert.That(r.Count<AttendanceSelectEvent>(), Is.EqualTo(1), "the points are asked for behind no other button");
        r.Pay();
        Assert.That(r.Boxes, Has.Count.EqualTo(1));
    }

    [GameData]
    [Test]
    public void WhatStandsStillIsNotDrawnAgain()
    {
        var r = new Rig(false);
        r.Hand.Run(1);
        r.Hand.Redraws("another event", () => r.Pick(1));
        r.Hand.Pc.TakeMarks();
        r.Pick(1);
        r.Hand.Run(1);
        Assert.That(r.Boxes, Is.Empty);
        r.Hand.RestsForNothing();
    }

    [GameData]
    [Test]
    public void APadReachesEverythingAndTurnsThePages()
    {
        var r = new Rig(false);
        var f = r.Hand.PadReachesAll();
        Assert.That(f.StandOn((int)AttendSpot.Detail, 0), Is.True);
        f.Act(PadAct.Confirm);
        Assert.That(r.Pages, Is.EqualTo(new[] { "page" }));
        Assert.That(r.Hand.Pc.StepTab(1), Is.True);
        Assert.That(r.View.Chosen, Is.EqualTo(1));
        r.Hand.Pc.StepTab(-1); r.Hand.Pc.StepTab(-1);
        Assert.That(r.View.Chosen, Is.EqualTo(2), "round from the first to the last");
        Assert.That(r.Sent.Where(p => p is not AttendanceWindowOpened), Is.Empty);
    }

    [GameData]
    [Test]
    public void ThePhonePageFits([ValueSource(nameof(Screens))] PhoneScreen on, [Values(1, 1.5, 2)] double size)
    {
        var r = new Rig(true, on, size);
        for (int i = 0; i < 3; i++)
        {
            r.C.SelectEventByIndex(i);
            r.Hand.PartsFit("event " + i);
        }
        r.Hand.RestsForNothing();
    }

    [GameData]
    [Test]
    public void NoEventLeavesAnEmptyWindowThatCloses([Values] bool phone)
    {
        var r = new Rig(phone, events: []);
        r.Hand.Run(0.5);
        Assert.That((r.View.Events.Count, r.View.PayLabel, r.View.UseLabel), Is.EqualTo((0, (string)null, (string)null)));
        r.C.EscapeKey();
        r.Hand.Run(1);
        Assert.That(r.C.IsClosed, Is.True);
    }
}
