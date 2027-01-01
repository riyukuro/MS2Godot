using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

using Hand = WindowHand<PhoneProgressWindow, PhoneProgressHost>;

/// <summary>The booking of a wedding hall as the engine draws it for a mouse and as the page of a phone, over the real controller (needs MS2_DATA).</summary>
[DataFixture]
public class WeddingBookingWindowTests
{
    const long Now = 1_798_470_000;
    const long Own = 1, Partner = 3;
    static readonly PhoneScreen[] Screens = { PhonePartsTests.Phone, new(2400, 1080, 400, Left: 110), new(1280, 720, 267, Left: 60), new(1280, 720, 320) };

    sealed class Rig
    {
        /// <summary>The window is closed or on its way.</summary>
        public bool Closes => C.IsClosed || C.CloseRuns;
        public readonly WeddingManagerState Manager = new();
        public readonly WeddingHallReservationDialogController C;
        public readonly Hand Hand;
        public readonly List<WeddingAction> Sent = new();
        public readonly List<string> Notices = new();
        public readonly List<int> Errors = new();
        public readonly List<BillData> Bills = new();
        public int Ended, BillsBack;
        public WeddingBookingView V => C.Native;
        public bool Phone => Hand.Page != null;

        public Rig(bool phone, int mode = 0, int booked = 0, bool near = true, PhoneScreen? screen = null, double text = 1, int halls = 3, string words = "")
        {
            Manager.OnPacket(new WeddingPacket(0) { Proxy = new WeddingProxyState(0, 1, Now - 3600, Now + 86400, new WeddingPartner(Own, 2, "Rosewhisper", true), new WeddingPartner(Partner, 4, "Thornfield", true), 0, "", "", "", "", Array.Empty<WeddingLogEntry>()) });
            if (booked != 0) Book(booked);
            C = new WeddingHallReservationDialogController
            {
                Manager = Manager, Halls = WeddingHallTable.Of(Enumerable.Range(1, halls).Select(i => (1, i, H(2000000 + i * 2, Math.Min(i, 3), 100 * i, words))).ToArray()),
                Table = new WeddingTable(), Now = () => Now, CharacterId = () => Own, InField = id => id == Own || near && id == Partner,
                HallName = id => "Hall " + id, Send = p => Sent.Add((WeddingAction)p), Notice = Notices.Add, ShowError = Errors.Add, EndTalk = () => Ended++,
                HasCoupon = _ => false, ShowBill = Bills.Add, CloseBill = () => BillsBack++, Package = 1, Mode = mode,
            };
            Hand = new Hand(C, ProgressData.Of.Model(50), phone, () => { var h = new WeddingBookingWindowHost(C); return (h, h.Window); },
                kit => { var p = new PhoneWeddingBookingWindow(kit); return (p, new PhoneWeddingBookingHost(C, p)); }, screen, text, PhoneWeddingBookingWindow.LayoutWidth);
        }

        /// <summary>The server tells of the couple's booking.</summary>
        public void Book(int hall) => Manager.OnPacket(new WeddingPacket(0x16) { Ticket = new WeddingHallTicket(9, 1, hall, Now + 30 * 3600, true, 2, Own, "Rosewhisper", "Thornfield", default, 0) });

        static WeddingHallTable.Hall H(int field, int grade, int merat, string words) => new(field, field + 1, merat)
        {
            Grade = grade, VideoPath = "", Desc = words, Illust = "", Rewards = [new(20000028, 1, 5), new(20000029, 1, 1)],
        };

        public void Press(WeddingBookingSpot part, int i = 0)
        {
            if (Phone) Hand.Tap(NameOf(part, i)); else Hand.Click(part, i);
            Hand.Run(0.5);      // the next tap at the same place is a new one
        }

        string NameOf(WeddingBookingSpot part, int i) => part switch
        {
            WeddingBookingSpot.Tab => "step " + i,
            WeddingBookingSpot.Hall => "hall " + V.Halls[i].Id,
            WeddingBookingSpot.Hour => "hour " + i,
            WeddingBookingSpot.Public => i == 0 ? "public" : "private",
            _ => part.ToString().ToLowerInvariant(),
        };

        /// <summary>The second hall, tomorrow at ten, and on to the last page.</summary>
        public void Choose()
        {
            Press(WeddingBookingSpot.Hall, 1);
            Press(WeddingBookingSpot.Right);
            Press(WeddingBookingSpot.Later);
            Press(WeddingBookingSpot.Hour, 10);
            Press(WeddingBookingSpot.Right);
            Assert.That(V.Page, Is.EqualTo(WeddingBookingPage.Confirm));
        }
    }

    static long Tomorrow(int hour) => WeddingHallReservationDialogController.TruncateToDay(Now + 4 * 3600) + 86400 + hour * 3600L;

    [GameData, Test]
    public void AHallIsBookedOnceWhenTheBillIsPaid([Values] bool phone)
    {
        var r = new Rig(phone);
        Assert.That((r.V.Page, r.V.Hall.Id, r.V.Hall.Gifts.Count), Is.EqualTo((WeddingBookingPage.Halls, 1, 2)), "the first hall is picked");
        var gift = r.V.Hall.Gifts[0];
        Assert.That((r.V.Members(gift, []), r.V.TipOf(gift) != null), Is.EqualTo((true, true)), "a gift has its picture and its tooltip");
        r.Choose();
        Assert.That(r.Sent, Is.Empty);
        r.Press(WeddingBookingSpot.Right);
        r.Bills[^1].Answer(1, false);
        Assert.That((r.Sent.Count, r.Closes, r.Ended), Is.EqualTo((0, false, 0)), "a bill not paid books nothing and the window stays");
        r.Press(WeddingBookingSpot.Right);
        Assert.That(r.Bills, Has.Count.EqualTo(2));
        r.Bills[0].Answer(0, false);
        Assert.That(r.Sent, Is.Empty, "the first bill is over");
        r.Bills[1].Answer(0, false);
        r.Bills[1].Answer(0, false);
        Assert.That(r.Sent, Has.Count.EqualTo(1));
        var t = r.Sent[0];
        Assert.That((t.Mode, t.Ticket.HallId, t.Ticket.Time, t.Coupon), Is.EqualTo(((byte)0xD, 2, Tomorrow(10), false)));
        Assert.That(r.Ended, Is.EqualTo(1), "the talk ends with the window");
    }

    [GameData, Test]
    public void ABillWhoseWindowIsGonePaysForNothing([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Choose();
        r.Press(WeddingBookingSpot.Right);
        r.C.Close();
        Assert.That((r.Bills.Count, r.BillsBack), Is.EqualTo((1, 1)), "the bill goes with its window");
        r.Bills[0].Answer(0, false);
        Assert.That(r.Sent, Is.Empty);
        r.C.CloseAtOnce();
        r.Hand.Close();
        r.C.Mode = WeddingHallReservationDialogController.ModeCancel;
        r.Hand.Reopen(phone);
        r.Bills[0].Answer(0, false);
        Assert.That((r.Sent.Count, r.Closes), Is.EqualTo((0, false)), "nor does it touch the next one");

        var paid = new Rig(phone);
        paid.Choose();
        paid.Press(WeddingBookingSpot.Right);
        paid.Hand.Switch(!phone, paid.C.Keep);
        Assert.That(paid.BillsBack, Is.EqualTo(0), "the other form keeps the bill");
        paid.Bills[0].Answer(0, false);
        Assert.That((paid.Sent.Count, paid.BillsBack), Is.EqualTo((1, 0)));
    }

    [GameData, Test]
    public void AChangeShowsThePriceOfTheBookingThatHoldsNow([Values] bool phone)
    {
        var r = new Rig(phone, mode: 1, booked: 1);
        r.Press(WeddingBookingSpot.Left);
        r.Choose();
        string dearer = r.V.Summary.Price;
        r.Book(2);      // the partner was faster
        r.C.OnManagerChanged();
        r.Hand.Run(0.5);
        Assert.That((r.V.Page, r.V.Summary.Price != dearer), Is.EqualTo((WeddingBookingPage.Confirm, true)), "the difference is to the new booking");
        r.Book(3);
        r.C.OnManagerChanged();
        r.Hand.Run(0.5);
        Assert.That((r.V.Page, r.V.Hall.Id, r.Sent.Count), Is.EqualTo((WeddingBookingPage.Halls, 3, 0)), "a hall below the booking's class is picked anew");
        Assert.That(r.V.Halls.Select(h => h.Enabled), Is.EqualTo(new[] { false, false, true }));
        r.Press(WeddingBookingSpot.Right);
        r.Press(WeddingBookingSpot.Later);
        int hour = r.V.Hour;
        r.C.OnManagerChanged();
        Assert.That((r.V.Page, r.V.Hour), Is.EqualTo((WeddingBookingPage.Day, hour)), "the same booking changes nothing");
    }

    [GameData, Test]
    public void WithoutAnHourThereIsANotice([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Press(WeddingBookingSpot.Right);
        r.Press(WeddingBookingSpot.Right);
        Assert.That((r.V.Page, r.Notices.Count), Is.EqualTo((WeddingBookingPage.Day, 1)));
        r.Press(WeddingBookingSpot.Left);
        Assert.That(r.V.Page, Is.EqualTo(WeddingBookingPage.Halls));
    }

    [GameData, Test]
    public void AClosedHourCannotBePicked([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Press(WeddingBookingSpot.Right);
        int first = r.V.Day.From;
        Assert.That(first, Is.GreaterThan(0), "today has hours that are over");
        Assert.That((r.V.Day.Open(first - 1), r.V.Day.Open(first)), Is.EqualTo((false, true)));
        r.Press(WeddingBookingSpot.Hour, first - 1);
        Assert.That((r.C.Time, r.V.Hour), Is.EqualTo((0L, -1)));
        r.Press(WeddingBookingSpot.Hour, first);
        Assert.That(r.V.Hour, Is.EqualTo(first));
        r.Press(WeddingBookingSpot.Later);
        Assert.That(r.V.Hour, Is.EqualTo(-1), "the picked hour is of the other day");
        r.Press(WeddingBookingSpot.Earlier);
        Assert.That(r.V.Hour, Is.EqualTo(first));
    }

    [GameData, Test]
    public void ABookingIsChangedForAHallOfItsClassOrBetter([Values] bool phone)
    {
        var r = new Rig(phone, mode: 1, booked: 2);
        Assert.That(r.V.Page, Is.EqualTo(WeddingBookingPage.Change));
        r.Press(WeddingBookingSpot.Left);
        Assert.That(r.V.Halls.Select(h => h.Enabled), Is.EqualTo(new[] { false, true, true }));
        r.Press(WeddingBookingSpot.Hall, 0);
        Assert.That(r.V.Hall.Id, Is.EqualTo(2));
        r.Press(WeddingBookingSpot.Hall, 2);
        r.Press(WeddingBookingSpot.Right);
        r.Press(WeddingBookingSpot.Later);
        r.Press(WeddingBookingSpot.Hour, 12);
        r.Press(WeddingBookingSpot.Public, 0);
        r.Press(WeddingBookingSpot.Right);
        Assert.That((r.V.Summary.Hall, r.V.Summary.Public), Is.EqualTo(("Hall 2000006", true)));
        r.Hand.Run(0.2);
        r.Press(WeddingBookingSpot.Right);
        Assert.That((r.Bills.Count, r.Sent.Count, r.Ended), Is.EqualTo((0, 1, 1)));
        Assert.That((r.Sent[0].Ticket.HallId, r.Sent[0].Ticket.Time), Is.EqualTo((3, Tomorrow(12))));
    }

    [GameData, Test]
    public void ABookingIsCalledOffOnce([Values] bool phone)
    {
        var r = new Rig(phone, mode: 2, booked: 2);
        Assert.That((r.V.Page, r.V.Tabs.Count), Is.EqualTo((WeddingBookingPage.Cancel, 1)));
        r.Hand.Run(0.7);
        if (phone) r.Hand.Tap("left"); else r.Hand.Click(WeddingBookingSpot.Left, 0);
        if (!r.Closes) r.Press(WeddingBookingSpot.Left);
        Assert.That((r.Sent.Count, r.Sent[0].Mode, r.Ended), Is.EqualTo((1, (byte)0x10, 1)));
        var kept = new Rig(phone, mode: 2, booked: 2);
        kept.Press(WeddingBookingSpot.Right);
        Assert.That((kept.Sent.Count, kept.Ended), Is.EqualTo((0, 1)), "the other button leaves it as it is");
    }

    /// <summary>The button goes on at the same place on every step, and the last one of a change asks the server without a bill.</summary>
    [GameData, Test]
    public void QuickPressesNeverSendAChangeThatWasNotSeen([Values] bool phone, [Values(2, 3, 6)] int presses, [Values(0.05, 0.3)] double apart)
    {
        var r = new Rig(phone, mode: 1, booked: 1);
        r.Press(WeddingBookingSpot.Left);
        r.Press(WeddingBookingSpot.Hall, 1);
        r.Press(WeddingBookingSpot.Right);
        r.Press(WeddingBookingSpot.Later);
        r.Press(WeddingBookingSpot.Hour, 10);
        for (int i = 0; i < presses; i++)
        {
            if (phone) r.Hand.Tap("right"); else r.Hand.Click(WeddingBookingSpot.Right);
            r.Hand.Run(apart);
        }
        Assert.That((r.V.Page, r.Sent.Count, r.Closes), Is.EqualTo((WeddingBookingPage.Confirm, 0, false)), "the change and its price are only shown");
        r.Hand.Run(0.7);
        Assert.That(r.V.Counting, Is.False);
        if (phone) r.Hand.Tap("right"); else r.Hand.Click(WeddingBookingSpot.Right);
        if (!r.Closes) r.Press(WeddingBookingSpot.Right);
        Assert.That(r.Sent.Select(s => s.Mode), Is.EqualTo(new byte[] { 0x14 }), "a press of its own sends it once");
    }

    /// <summary>The pad's button too: the change is sent by a press that came after the page was seen.</summary>
    [GameData, Test]
    public void ThePadSendsAChangeOnlyAfterItWasSeen()
    {
        var r = new Rig(false, mode: 1, booked: 1);
        r.Press(WeddingBookingSpot.Left);
        r.Press(WeddingBookingSpot.Hall, 1);
        r.Press(WeddingBookingSpot.Right);
        r.Press(WeddingBookingSpot.Later);
        r.Press(WeddingBookingSpot.Hour, 10);
        var pad = r.Hand.PadReachesAll();
        Assert.That(pad.StandOn((int)WeddingBookingSpot.Right, 0), Is.True);
        pad.Act(PadAct.Confirm);
        Assert.That(r.V.Page, Is.EqualTo(WeddingBookingPage.Confirm));
        for (int i = 0; i < 3; i++)
        {
            PadWalk.Rest(pad);          // the pad's own moment is over, the page's is not
            Assert.That(pad.StandOn((int)WeddingBookingSpot.Right, 0), Is.True);
            pad.Act(PadAct.Confirm);
        }
        Assert.That((r.Sent.Count, r.Closes), Is.EqualTo((0, false)));
        r.Hand.Run(0.7);
        PadWalk.Rest(pad);              // the button has come on: to the pad it is a new one, as on the bills
        pad.Act(PadAct.Confirm);
        Assert.That(r.Sent.Select(s => s.Mode), Is.EqualTo(new byte[] { 0x14 }));
    }

    /// <summary>The press that chose the cancelling in the talk may be one of two.</summary>
    [GameData, Test]
    public void TheEndOfABookingIsNotAskedByThePressThatOpenedIt([Values] bool phone)
    {
        var r = new Rig(phone, mode: 2, booked: 2);
        for (int i = 0; i < 3; i++)
        {
            if (phone) r.Hand.Tap("left"); else r.Hand.Click(WeddingBookingSpot.Left);
            r.Hand.Run(0.1);
        }
        Assert.That((r.Sent.Count, r.Closes), Is.EqualTo((0, false)));
        r.Hand.Run(0.7);
        r.Press(WeddingBookingSpot.Left);
        Assert.That(r.Sent.Select(s => s.Mode), Is.EqualTo(new byte[] { 0x10 }));
    }

    /// <summary>Another price on the open page has to be seen too; the same booking told again keeps nobody waiting.</summary>
    [GameData, Test]
    public void AnotherPriceKeepsTheChangeBackForAMoment([Values] bool phone)
    {
        var r = new Rig(phone, mode: 1, booked: 1);
        r.Press(WeddingBookingSpot.Left);
        r.Choose();
        r.Hand.Run(0.2);
        Assert.That(r.V.Counting, Is.False);
        r.C.OnStreamerModeChanged();
        Assert.That(r.V.Counting, Is.False, "the same words");
        r.Book(2);
        r.C.OnManagerChanged();
        r.Press(WeddingBookingSpot.Right);
        Assert.That(r.Sent, Is.Empty);
        r.Hand.Run(0.7);
        r.Press(WeddingBookingSpot.Right);
        Assert.That(r.Sent, Has.Count.EqualTo(1));
    }

    [GameData, Test]
    public void TheOtherFormGoesOnWhereItWas([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Choose();
        var before = r.V.Summary;
        r.Hand.Switch(!phone, r.C.Keep);
        Assert.That((r.Phone, r.V.Page, r.V.Summary, r.C.Time), Is.EqualTo((!phone, WeddingBookingPage.Confirm, before, Tomorrow(10))));
        r.C.CloseAtOnce();
        r.Hand.Close();
        r.Hand.Reopen(phone);
        Assert.That((r.V.Page, r.C.Time, r.V.Hall.Id), Is.EqualTo((WeddingBookingPage.Halls, 0L, 1)), "closed for good it starts anew");
    }

    [GameData, Test]
    public void AStepWithoutItsChoiceCannotBeGoneTo([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Press(WeddingBookingSpot.Tab, 2);
        Assert.That(r.V.Page, Is.EqualTo(WeddingBookingPage.Halls));
        r.Choose();
        r.Press(WeddingBookingSpot.Tab, 0);
        Assert.That((r.V.Page, r.V.Hall.Id), Is.EqualTo((WeddingBookingPage.Halls, 2)), "back at the halls the picked one is kept");
        r.Press(WeddingBookingSpot.Tab, 2);
        Assert.That(r.V.Page, Is.EqualTo(WeddingBookingPage.Confirm));
    }

    /// <summary>On a large screen the window is whole above the talk's line; on a small one it stands over the talk, which comes back with its end.</summary>
    [GameData, Test]
    public void TheWindowIsWholeBesideTheTalk()
    {
        var r = new Rig(false);
        var over = new List<bool>();
        r.V.CoversTalk = over.Add;
        int line = 702;
        (r.C.LowerCutGlobalY, r.C.IllustGlobalX) = (() => line, () => 1300);
        r.C.Layout(1920, 1080);
        var (_, y) = r.C.Position();
        Assert.That(y, Is.GreaterThanOrEqualTo(0), "its bar is on the screen");
        Assert.That(y + r.V.Counted.Height, Is.LessThanOrEqualTo(line + .5), "its last button is above the talk");
        Assert.That(r.V.Fit, Is.GreaterThanOrEqualTo(.8));
        Assert.That(over, Is.Empty);

        line = 468;
        r.C.Layout(1280, 720);
        (_, y) = r.C.Position();
        Assert.That(r.V.OverTalk);
        Assert.That(r.V.Fit, Is.EqualTo(Math.Min(1, 720 / (739.0 + 8))).Within(.001), "as large as the stage lets it be");
        Assert.That(y, Is.EqualTo((720 - r.V.Counted.Height) / 2).Within(.51));
        r.C.Layout(1280, 720);
        Assert.That(over, Is.EqualTo(new[] { true }), "said once");

        line = 702;
        r.C.Layout(1920, 1080);
        Assert.That(over, Is.EqualTo(new[] { true, false }));
        line = 468;
        r.C.Layout(1280, 720);
        r.Hand.Close();
        Assert.That(over, Is.EqualTo(new[] { true, false, true, false }), "the talk is back when the window is gone");
    }

    [GameData, Test]
    public void ThePageFillsTheScreenBesideTheTalkWindow([Values] bool talking)
    {
        var r = new Rig(true, screen: new PhoneScreen(1280, 720, 320));
        if (talking) (r.C.LowerCutGlobalY, r.C.IllustGlobalX) = (() => 500, () => 400);
        r.C.Layout(1280, 720);
        Assert.That(r.C.Position(), Is.EqualTo((0f, 0f)));
    }

    [GameData, Test]
    public void ThePageFitsEveryPhone([ValueSource(nameof(Screens))] PhoneScreen screen, [Values(1, 1.5)] double text)
    {
        var r = new Rig(true, screen: screen, text: text, halls: 7);
        r.Hand.PartsFit("the halls");
        r.Press(WeddingBookingSpot.Right);
        r.Hand.PartsFit("the day");
        r.Press(WeddingBookingSpot.Later);
        r.Press(WeddingBookingSpot.Hour, 10);
        r.Press(WeddingBookingSpot.Right);
        r.Hand.PartsFit("the booking");
        new Rig(true, mode: 1, booked: 2, screen: screen, text: text).Hand.PartsFit("a change");
        new Rig(true, mode: 2, booked: 2, screen: screen, text: text).Hand.PartsFit("calling off");
    }

    /// <summary>Every written line of a text starts a line of the page.</summary>
    static void KeepsItsLines(PhoneArea area, string part, string html)
    {
        string[] written = PhoneMarkup.Lines(html).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var lines = area.List.Parts.Where(p => p.Name.StartsWith(part + " ")).Select(p => string.Concat(p.Texts.Select(t => t.Text)).Trim()).ToList();
        foreach (string line in written)
        {
            string start = line.Trim().Split(' ')[0];
            Assert.That(lines.Any(l => l.StartsWith(start)), Is.True, $"\"{start}\" starts none of: {string.Join(" | ", lines)}");
        }
    }

    [GameData, Test]
    public void ThePageKeepsTheLinesOfItsTexts()
    {
        var r = new Rig(true, words: "s_wedding_hall_field_desc_tria");
        var about = ((PhoneWeddingBookingWindow)r.Hand.Page).About;
        KeepsItsLines(about, "words", r.V.Hall.Text);
        r.Press(WeddingBookingSpot.Right);
        r.Press(WeddingBookingSpot.Later);
        r.Press(WeddingBookingSpot.Hour, 10);
        r.Press(WeddingBookingSpot.Right);
        KeepsItsLines(about, "note", r.Hand.Page.Translate(WeddingBookingView.SummaryTip));
    }

    [GameData, Test]
    public void TheGiftsStandWholeUnderTheWords([ValueSource(nameof(Screens))] PhoneScreen screen, [Values(1, 1.25, 1.5)] double text)
    {
        var r = new Rig(true, screen: screen, text: text, words: "s_wedding_hall_field_desc_tria");
        var about = ((PhoneWeddingBookingWindow)r.Hand.Page).About;
        var view = about.List.View;
        var gifts = about.List.Parts.Where(p => p.Name.StartsWith("gift ")).ToList();
        Assert.That(gifts, Has.Count.EqualTo(2));
        foreach (var p in gifts) Assert.That(view.Has(p.Box.Moved(view.X, view.Y)), Is.True, $"{p.Name} {p.Box} in a list {view.H} high");
    }

    [GameData, Test]
    public void TheWindowRestsAndThePadGoesEverywhere([Values] bool phone)
    {
        var r = new Rig(phone);
        foreach (int step in new[] { 0, 1, 2 })
        {
            r.Hand.RestsForNothing();
            if (!phone) r.Hand.PadReachesAll();
            if (step == 1) { r.Press(WeddingBookingSpot.Later); r.Press(WeddingBookingSpot.Hour, 10); }
            if (step < 2) r.Press(WeddingBookingSpot.Right);
        }
        Assert.That(r.V.Page, Is.EqualTo(WeddingBookingPage.Confirm));
    }
}
