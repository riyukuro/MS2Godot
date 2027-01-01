using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

using Hand = WindowHand<PhoneProgressWindow, PhoneProgressHost>;

/// <summary>The guest list of the wedding invitation as the engine draws it for a mouse and as the page of a phone, over the real controller
/// (needs MS2_DATA).</summary>
[DataFixture]
public class WeddingGuestWindowTests
{
    const long Now = 1_798_470_000;
    static readonly PhoneScreen[] Screens = { PhonePartsTests.Phone, new(2400, 1080, 400, Left: 110), new(1280, 720, 267, Left: 60), new(1280, 720, 320) };

    sealed class Rig
    {
        /// <summary>The window is closed or on its way.</summary>
        public bool Closes => C.IsClosed || C.CloseRuns;
        public readonly WeddingManagerState Manager;
        public readonly WeddingGuestDialogController C;
        public readonly Hand Hand;
        public readonly List<WeddingAction> Sent = new();
        public readonly List<WeddingGuest> Added = new();
        public readonly List<string> Notices = new();
        public readonly List<int> Errors = new();
        public long Clock = 1000;
        public WeddingGuestView V => C.Native;
        public bool Phone => Hand.Page != null;
        public IEnumerable<string> Picks => C.Guests.Select(g => g.Name).Order();

        public Rig(bool phone, int friends = 12, int most = 70, PhoneScreen? screen = null, double text = 1)
        {
            Manager = new WeddingManagerState { InvitationMaxCount = () => most };
            Manager.OnPacket(new WeddingPacket(0x16) { Ticket = new WeddingHallTicket(9, 1, 1, Now + 7200, true, 5, 6, "Rosewhisper", "Thornfield", default, 0) });
            Manager.OnPacket(new WeddingPacket(0)
            {
                Proxy = new WeddingProxyState(0, 1, 0, 0, new WeddingPartner(1, 2, "Rosewhisper", true), new WeddingPartner(3, 4, "Thornfield", true), 0, "", "", "", "", []),
            });
            var buddies = new BuddyBook();
            buddies.Apply(new BuddyMessage(1) { Entries = Enumerable.Range(0, friends).Select(i => Friend(i, "Friend" + (char)('A' + i))).ToArray() });
            C = new WeddingGuestDialogController
            {
                Manager = Manager, Buddies = buddies, Send = p => Sent.Add((WeddingAction)p), Notice = Notices.Add, ShowError = Errors.Add, ProfileImagePath = (_, p) => p,
                SetInvitationGuests = g => { Added.Clear(); Added.AddRange(g); }, Clock = () => Clock,
            };
            Hand = new Hand(C, ProgressData.Of.Model(50), phone, () => { var h = new WeddingGuestWindowHost(C); return (h, h.Window); },
                kit => { var p = new PhoneWeddingGuestWindow(kit); return (p, new PhoneWeddingGuestHost(C, p)); }, screen, text, PhoneWeddingGuestWindow.LayoutWidth);
        }

        static BuddyInfo Friend(int i, string name) => new() { Id = 1 + i, AccountId = 51 + i, CharacterId = 101 + i, Name = name, Level = 40, JobGroup = 2 };

        void Press(WeddingGuestSpot spot, string name, int i = 0)
        {
            if (Phone) Hand.Tap(name); else Hand.Click(spot, i);
            Hand.Run(0.5);
        }

        public void Pick(int row) => Press(WeddingGuestSpot.Pick, "guest " + row, row);
        public void All() => Press(WeddingGuestSpot.All, "all");
        public void Add() => Press(WeddingGuestSpot.Add, "add");
        public void Tab(int i) => Press(WeddingGuestSpot.Tab, "tab " + i, i);
        public void Find(string name) { V.Line.SetText(name); Press(WeddingGuestSpot.Find, "find"); }
    }

    [GameData, Test]
    public void TheFriendsArePickedAndDropped([Values] bool phone)
    {
        var r = new Rig(phone);
        Assert.That((r.V.Tab, r.V.Rows.Count), Is.EqualTo((WeddingGuestView.Friend, 12)));
        string first = r.V.Rows[0].Guest.Name, second = r.V.Rows[1].Guest.Name;
        r.Pick(0);
        r.Pick(1);
        Assert.That(r.Picks, Is.EqualTo(new[] { first, second }.Order()));
        Assert.That(r.V.Counter, Is.EqualTo(r.C.CounterText));
        r.Pick(0);
        Assert.That(r.Picks, Is.EqualTo(new[] { second }));
        r.Add();
        Assert.That(r.Added.Select(g => g.Name), Is.EqualTo(new[] { second }));
        Assert.That((r.Closes, r.Sent.Count), Is.EqualTo((true, 0)), "nothing is sent by the list itself");
    }

    [GameData, Test]
    public void AllPicksThePageAndDropsItAgain([Values] bool phone)
    {
        var r = new Rig(phone);
        r.All();
        Assert.That((r.C.Guests.Count, r.V.AllOn()), Is.EqualTo((12, true)));
        r.Pick(1);
        Assert.That((r.C.Guests.Count, r.V.AllOn()), Is.EqualTo((11, true)), "the tick is the page's own");
        r.All();
        Assert.That((r.C.Guests.Count, r.V.AllOn()), Is.EqualTo((0, false)));
    }

    [GameData, Test]
    public void AllStopsAtTheLastInvitationAndSaysItOnce([Values] bool phone)
    {
        var one = new Rig(phone, most: 5);
        for (int i = 0; i < 7; i++) one.Pick(i);        // as many as the window shows without its bar
        int most = one.C.Guests.Count;
        Assert.That(most, Is.LessThan(7), "one by one the list ends too");
        var r = new Rig(phone, most: 5);
        r.All();
        Assert.That((r.C.Guests.Count, r.Errors.Count + r.Notices.Count), Is.EqualTo((most, 1)));
    }

    [GameData, Test]
    public void ANameIsLookedForOnceUntilItIsAnswered([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Tab(WeddingGuestView.Stranger);
        r.Find("Zed");
        r.V.Find();
        Assert.That(r.Sent.Select(a => (a.Mode, a.Name)), Is.EqualTo(new[] { (WeddingAction.FindGuest, "Zed") }));
        r.C.OnStrangerFound(31, 32, "Zed");
        r.Hand.Run(0.5);
        r.Pick(0);
        Assert.That(r.C.Guests, Is.EqualTo(new[] { new WeddingGuest(2, 31, 32, "Zed") }));
        r.Find("Nobody");
        r.C.OnStrangerFound(0, 0, "");
        Assert.That((r.V.Rows.Count, r.Notices.Count), Is.EqualTo((1, 1)));
        r.Find("Slow");
        r.Clock += 60_000;
        r.C.Tick();
        r.Find("Late");
        Assert.That(r.Sent.Select(a => a.Name), Is.EqualTo(new[] { "Zed", "Nobody", "Slow", "Late" }), "an answer that never comes gives the button back");
    }

    [GameData, Test]
    public void TheOtherFormKeepsThePicksAndThePage([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Pick(2);
        r.Tab(WeddingGuestView.Stranger);
        r.Find("Zed");
        r.Hand.Switch(!phone, () =>
        {
            r.C.Keep();
            r.C.OnCallback("onRemovePage", new object[] { WeddingGuestDialogController.Pages[WeddingGuestView.Stranger] });   // the original's window says so as it goes
        });
        Assert.That((r.Phone, r.V.Tab, r.C.Guests.Count, r.V.Waits()), Is.EqualTo((!phone, WeddingGuestView.Stranger, 1, true)));
        r.V.Find();
        Assert.That(r.Sent, Has.Count.EqualTo(1));
        r.C.Close();
        r.Hand.Run(1);
        r.Hand.Close();
        r.Hand.Reopen(phone);
        Assert.That((r.V.Tab, r.V.Waits()), Is.EqualTo((WeddingGuestView.Friend, true)), "closed for good it begins with the friends; the name is still looked for");
        r.C.OnStrangerFound(31, 32, "Zed");
        Assert.That(r.V.Waits(), Is.False);
    }

    [GameData, Test]
    public void EscapeLeavesTheNameFirst([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Tab(WeddingGuestView.Stranger);
        r.V.Line.Focus(true);
        r.Hand.Run(0.1);
        Assert.That(r.C.EscapeKey(), Is.True);
        Assert.That((r.V.Line.Focused, r.Closes), Is.EqualTo((false, false)));
        Assert.That(r.C.EscapeKey(), Is.True);
        Assert.That(r.Closes, Is.True);
    }

    [GameData, Test]
    public void APickLeavesTheListWhereItWasScrolledTo()
    {
        var r = new Rig(false, 20);
        var list = ((WeddingGuestWindow)r.Hand.Pc).People;
        list.Bar.MoveTo((int)(3 * WeddingGuestWindow.PersonStep));
        r.Pick(5);
        Assert.That((r.C.Guests.Count, list.Bar.First), Is.EqualTo((1, 3 * WeddingGuestWindow.PersonStep)));
        r.Tab(WeddingGuestView.Guild);
        r.Tab(WeddingGuestView.Friend);
        Assert.That(list.Bar.First, Is.Zero, "a page begins at its top");
    }

    /// <summary>On a large screen the window is whole above the talk's line; on a small one it stands over the talk, which comes back with its end.</summary>
    [GameData, Test]
    public void TheWindowIsWholeBesideTheTalk()
    {
        var r = new Rig(false, 20);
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
        Assert.That(r.V.Fit, Is.EqualTo(Math.Min(1, 720 / (597.0 + 8))).Within(.001), "as large as the stage lets it be");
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
        var r = new Rig(true, 20, screen: screen, text: text);
        r.Hand.PartsFit("the friends");
        r.All();
        r.Hand.PartsFit("with everyone picked");
        r.Tab(WeddingGuestView.Guild);
        r.Hand.PartsFit("without a guild");
        r.Tab(WeddingGuestView.Stranger);
        r.Hand.PartsFit("where a name is written");
        r.Find("Wwwwwwwwwwwwwww");
        r.C.OnStrangerFound(31, 32, "Wwwwwwwwwwwwwww");
        r.Hand.PartsFit("with a name found");
    }

    [GameData, Test]
    public void TheWindowRestsAndThePadGoesEverywhere([Values] bool phone)
    {
        var r = new Rig(phone);
        foreach (int tab in new[] { WeddingGuestView.Friend, WeddingGuestView.Stranger })
        {
            if (tab != r.V.Tab) r.Tab(tab);
            r.Hand.RestsForNothing();
            if (phone) continue;
            r.Hand.PadReachesAll();
            foreach (var l in r.Hand.Pc.Lists) l.Bar.MoveTo(0);
        }
        r.Find("Zed");
        r.Hand.RestsForNothing();
    }
}
