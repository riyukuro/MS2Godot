using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

using Hand = WindowHand<PhoneProgressWindow, PhoneProgressHost>;

/// <summary>The wedding invitation as the engine draws it for a mouse and as the page of a phone, over the real controller (needs MS2_DATA).</summary>
[DataFixture]
public class WeddingInvitationWindowTests
{
    const long Now = 1_798_470_000;
    static readonly PhoneScreen[] Screens = { PhonePartsTests.Phone, new(2400, 1080, 400, Left: 110), new(1280, 720, 267, Left: 60), new(1280, 720, 320) };

    internal sealed class Rig
    {
        public readonly WeddingInvitationDialogController C;
        public readonly Hand Hand;
        public readonly List<WeddingAction> Sent = new();
        public readonly List<MessageBoxData> Boxes = new();
        public readonly List<string> Notices = new();
        public int Lists;
        public long Clock = 1000;
        public WeddingInvitationView V => C.Native;
        public bool Phone => Hand.Page != null;

        public Rig(bool phone, long after = 7200, PhoneScreen? screen = null, double text = 1)
        {
            var manager = new WeddingManagerState();
            manager.OnPacket(new WeddingPacket(0x16) { Ticket = new WeddingHallTicket(9, 1, 1, Now + after, true, 5, 6, "Rosewhisper", "Thornfield", default, 0) });
            manager.OnPacket(new WeddingPacket(0)
            {
                Proxy = new WeddingProxyState(0, 1, 0, 0, new WeddingPartner(1, 2, "Rosewhisper", true), new WeddingPartner(3, 4, "Thornfield", true), 0, "", "", "", "", []),
            });
            C = new WeddingInvitationDialogController
            {
                Manager = manager, Halls = WeddingHallTable.Of((1, 1, new WeddingHallTable.Hall(62000001, 62000002, 10))), Now = () => Now, HallName = _ => "The hall by the sea",
                Send = p => Sent.Add((WeddingAction)p), Notice = Notices.Add, ShowBox = Boxes.Add, QuestionStands = _ => true, ToggleGuestDialog = () => Lists++, Clock = () => Clock,
            };
            Hand = new Hand(C, ProgressData.Of.Model(50), phone, () => { var h = new WeddingInvitationWindowHost(C); return (h, h.Window); },
                kit => { var p = new PhoneWeddingInvitationWindow(kit); return (p, new PhoneWeddingInvitationHost(C, p)); }, screen, text, PhoneWeddingInvitationWindow.LayoutWidth);
        }

        public static WeddingGuest[] People(int count) => Enumerable.Range(0, count).Select(i => new WeddingGuest(1, 11 + i, 101 + i, "Friend" + i)).ToArray();

        void Press(WeddingInvitationSpot spot, string name)
        {
            if (Phone) Hand.Tap(name); else Hand.Click(spot);
            Hand.Run(0.5);
        }

        /// <summary>The server tells the couple's booking, as it does after a change.</summary>
        public void Book(long after) => Tell(new WeddingPacket(0x16) { Ticket = new WeddingHallTicket(9, 1, 1, Now + after, true, 5, 6, "Rosewhisper", "Thornfield", default, 0) });
        public void Cancel() => Tell(new WeddingPacket(0x13));
        void Tell(WeddingPacket p) { C.Manager.OnPacket(p); C.OnAnswered(p.Mode); Hand.Run(0.1); }

        public void Send() => Press(WeddingInvitationSpot.Send, "send");
        public void Add() => Press(WeddingInvitationSpot.Add, "add");
        public void Answer(int button) { var box = Boxes[^1]; box.Callback(button, box); Hand.Run(0.1); }
    }

    [GameData, Test]
    public void TheCardNamesTheCoupleTheHallAndTheGuests([Values] bool phone)
    {
        var r = new Rig(phone);
        Assert.That((r.V.Card.Groom, r.V.Card.Bride, r.V.Card.Hall), Is.EqualTo(("Rosewhisper", "Thornfield", "The hall by the sea")));
        r.Add();
        Assert.That(r.Lists, Is.EqualTo(1));
        r.C.SetGuests(Rig.People(3));
        Assert.That((r.V.Receivers, r.V.Count), Is.EqualTo((r.C.Receiver, 3)));
    }

    [GameData, Test]
    public void TheInvitationsArePaidForOnce([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Send();
        Assert.That(r.Boxes, Is.Empty, "without a guest there is nothing to ask");
        r.C.SetGuests(Rig.People(2));
        r.Send();
        r.Send();
        Assert.That(r.Boxes, Has.Count.EqualTo(1));
        r.Answer(1);
        Assert.That(r.Sent, Is.Empty);
        r.Send();
        r.Answer(0);
        r.Answer(0);
        Assert.That(r.Sent.Select(a => (a.Mode, a.Guests.Count)), Is.EqualTo(new[] { (WeddingAction.SendInvitation, 2) }));
        r.V.Send();
        Assert.That((r.Boxes.Count, r.V.Waits()), Is.EqualTo((2, true)), "sent and not answered yet");
        r.C.OnAnswered(0x11);
        r.Send();
        Assert.That(r.Boxes, Has.Count.EqualTo(3), "a refusal gives the button back");
        r.Answer(0);
        r.Clock += 60_000;
        r.C.Tick();
        r.Send();
        Assert.That((r.Sent.Count, r.Boxes.Count), Is.EqualTo((2, 4)), "and so does an answer that never comes");
    }

    [GameData, Test]
    public void OtherGuestsEndAnOpenQuestion([Values] bool phone)
    {
        var r = new Rig(phone);
        r.C.SetGuests(Rig.People(2));
        r.Send();
        r.C.SetGuests(Rig.People(5));
        r.Answer(0);
        Assert.That(r.Sent, Is.Empty, "the price asked was that of two");
        r.Send();
        r.Answer(0);
        Assert.That(r.Sent.Single().Guests, Has.Count.EqualTo(5));
    }

    [GameData, Test]
    public void TooLateOneNoticeAndNothingIsSent([Values] bool phone)
    {
        var r = new Rig(phone, after: 600);
        r.C.SetGuests(Rig.People(1));
        r.Send();
        r.Answer(0);
        Assert.That((r.Sent.Count, r.Notices.Count, r.V.Waits()), Is.EqualTo((0, 1, false)));
    }

    [GameData, Test]
    public void TheOtherFormKeepsGuestsQuestionAndWait([Values] bool phone)
    {
        var r = new Rig(phone);
        r.C.SetGuests(Rig.People(2));
        r.Send();
        r.Hand.Switch(!phone, r.C.Keep);
        Assert.That((r.Phone, r.V.Count), Is.EqualTo((!phone, 2)));
        r.Answer(0);
        Assert.That(r.Sent, Has.Count.EqualTo(1));
        r.Hand.Switch(phone, r.C.Keep);
        r.V.Send();
        Assert.That((r.Boxes.Count, r.V.Waits()), Is.EqualTo((1, true)));
        r.C.Close();
        r.Hand.Run(1);
        r.Hand.Close();
        r.Hand.Reopen(phone);
        Assert.That((r.V.Count, r.V.Waits()), Is.EqualTo((0, true)), "closed for good it begins with no guests");
    }

    /// <summary>The card still moves out when its guests are gone: a yes of that moment has nobody to invite.</summary>
    [GameData, Test]
    public void AClosingCardAsksNothingMore([Values] bool phone)
    {
        var r = new Rig(phone);
        r.C.SetGuests(Rig.People(2));
        r.Send();
        r.C.Close();
        r.Answer(0);
        Assert.That(r.Sent, Is.Empty);
    }

    /// <summary>The partner books another hour while the card is open: the card names it and the old card's question pays nothing.</summary>
    [GameData, Test]
    public void TheCardFollowsAChangedBooking([Values] bool phone)
    {
        var r = new Rig(phone);
        r.C.SetGuests(Rig.People(2));
        r.Send();
        string before = r.V.Card.Date;
        r.Book(7200);
        Assert.That(r.V.Card.Date, Is.EqualTo(before));
        Assert.That(r.Boxes, Has.Count.EqualTo(1));
        r.Book(7200 + 86400);
        Assert.That((r.V.Card.Date != before, r.V.Card.Date, r.V.Count), Is.EqualTo((true, r.C.Shown.Date, 2)));
        r.Answer(0);
        Assert.That(r.Sent, Is.Empty, "the yes was for the hour before");
        r.Send();
        r.Answer(0);
        Assert.That(r.Sent, Has.Count.EqualTo(1));
    }

    /// <summary>The same booking told again, and a cancelled one, leave the card: an empty one would show a date of 1970.</summary>
    [GameData, Test]
    public void TheCardKeepsItsTextWithoutABooking([Values] bool phone)
    {
        var r = new Rig(phone);
        r.C.SetGuests(Rig.People(2));
        r.Send();
        var card = r.V.Card;
        r.Book(7200);
        r.Cancel();
        Assert.That(r.V.Card, Is.EqualTo(card));
        r.Answer(0);
        Assert.That((r.Sent.Count, r.Notices.Count), Is.EqualTo((0, 1)));
    }

    /// <summary>The guests can be picked again faster than a slow server answers.</summary>
    [GameData, Test]
    public void AClosedCardDoesNotPayTwice([Values] bool answered, [Values] bool phone)
    {
        var r = new Rig(phone);
        r.C.SetGuests(Rig.People(2));
        r.Send();
        r.Answer(0);
        r.C.Close();
        r.Hand.Run(1);
        r.Hand.Close();
        if (answered) r.C.OnAnswered(0x1D);
        r.Hand.Reopen(phone);
        r.C.SetGuests(Rig.People(2));
        r.Send();
        Assert.That((r.Sent.Count, r.Boxes.Count), Is.EqualTo((1, answered ? 2 : 1)));
        r.Clock += 5_000;
        r.C.Tick();
        if (!answered) r.Send();
        r.Answer(0);
        Assert.That(r.Sent, Has.Count.EqualTo(2), "answered, or given up, it can be paid again");
    }

    [GameData, Test]
    public void ManyNamesScroll([Values] bool phone)
    {
        var r = new Rig(phone);
        r.C.SetGuests(Rig.People(70));
        r.Hand.Run(0.1);
        Assert.That(r.V.Receivers, Does.Contain("Friend69"));
        if (phone) { r.Hand.PartsFit("seventy names"); return; }

        // What the canvas tells once it has set the names: ten lines of 23.
        var w = r.Hand.Pc as WeddingInvitationWindow;
        w.SetNames(10, 23);
        r.Hand.Run(0.1);
        Assert.That((w.Names.Height - 4) % 23, Is.Zero, "no line shows cut");
        var bar = w.Names.Bar;
        var (x, y) = (bar.X + bar.Width / 2, bar.Y + 1.5 * bar.Arrow + bar.Track);
        Assert.That(w.HitTest(x, y).Part, Is.EqualTo((int)WeddingInvitationSpot.Down));
        w.MouseDown(x, y);
        w.MouseUp(x, y, false);
        Assert.That(w.Names.Bar.First, Is.EqualTo(23), "one press, one line");
        w.Names.Bar.MoveTo(int.MaxValue);
        Assert.That(w.Names.Bar.First, Is.EqualTo((10 - 3) * 23), "the last page ends with the last line");
        w.SetNames(2, 20);
        Assert.That((w.Names.Bar.First, w.Names.Bar.Last), Is.EqualTo((0, 0)), "two lines need no bar");
        w.SetNames(1, 120);
        Assert.That(w.Names.Bar.Last, Is.Zero, "nor does one line, however large it is written");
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
        Assert.That(r.V.Fit, Is.EqualTo(Math.Min(1, 720 / (607.0 + 8))).Within(.001), "as large as the stage lets it be");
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
    public void ThePageKeepsTheLinesOfTheInvitation()
    {
        var r = new Rig(true);
        string[] written = PhoneMarkup.Lines(r.V.Card.Words).Split('\n');
        Assert.That(written, Has.Length.EqualTo(2), "the text of the data has a break");
        var lines = ((PhoneWeddingInvitationWindow)r.Hand.Page).CardArea.List.Parts.Where(p => p.Name.StartsWith("words ")).Select(p => string.Concat(p.Texts.Select(t => t.Text)).Trim()).ToList();
        foreach (string line in written)
            Assert.That(lines.Any(l => l.StartsWith(line.Trim().Split(' ')[0])), Is.True, $"\"{line}\" starts none of: {string.Join(" | ", lines)}");
    }

    [GameData, Test]
    public void ThePageFitsEveryPhone([ValueSource(nameof(Screens))] PhoneScreen screen, [Values(1, 1.5)] double text)
    {
        var r = new Rig(true, screen: screen, text: text);
        r.Hand.PartsFit("without a guest");
        r.C.SetGuests(Rig.People(70));
        r.Hand.PartsFit("seventy names");
        r.Send();
        r.Answer(0);
        r.Hand.PartsFit("sent");
    }

    [GameData, Test]
    public void TheWindowRestsAndThePadGoesEverywhere([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Hand.RestsForNothing();
        if (!phone) r.Hand.PadReachesAll();
        r.C.SetGuests(Rig.People(2));
        r.Send();
        r.Answer(0);
        r.Hand.RestsForNothing();
    }
}
