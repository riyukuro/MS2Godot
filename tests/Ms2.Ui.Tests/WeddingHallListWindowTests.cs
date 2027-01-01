using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

using Hand = WindowHand<PhoneProgressWindow, PhoneProgressHost>;

/// <summary>The list of weddings as the engine draws it for a mouse and as the page of a phone, over the real controller (needs MS2_DATA).</summary>
[DataFixture]
public class WeddingHallListWindowTests
{
    const long Now = 1_798_470_000;
    static readonly PhoneScreen[] Screens = { PhonePartsTests.Phone, new(2400, 1080, 400, Left: 110), new(1280, 720, 267, Left: 60), new(1280, 720, 320) };

    sealed class Rig
    {
        public readonly WeddingManagerState Manager = new() { GmGrade = () => 99 };
        public readonly WeddingHallListDialogController C;
        public readonly Hand Hand;
        public readonly List<ulong> Sent = new();
        public readonly List<int> Errors = new();
        public long Clock = 1000;
        public WeddingHallListView V => C.Native;
        public bool Phone => Hand.Page != null;

        public Rig(bool phone, int coming = 5, int running = 2, PhoneScreen? screen = null, double text = 1)
        {
            for (int i = 0; i < coming; i++) Invite(10 + i, 600 + i * 600);
            for (int i = 0; i < running; i++) Invite(50 + i, -60 - i * 60);
            C = new WeddingHallListDialogController
            {
                Manager = Manager, Halls = WeddingHallTable.Of((1, 1, new WeddingHallTable.Hall(62000001, 62000002, 10))), Now = () => Now, HallName = id => "Hall " + id,
                Send = p => Sent.Add(((WeddingAction)p).WeddingSn), ShowError = Errors.Add, Clock = () => Clock,
            };
            Hand = new Hand(C, ProgressData.Of.Model(50), phone, () => { var h = new WeddingHallListWindowHost(C); return (h, h.Window); },
                kit => { var p = new PhoneWeddingHallListWindow(kit); return (p, new PhoneWeddingHallListHost(C, p)); }, screen, text, PhoneWeddingHallListWindow.LayoutWidth);
        }

        public void Invite(long sn, int after) =>
            Manager.OnPacket(new WeddingPacket(0x18) { Id = sn, Ticket = new WeddingHallTicket(sn, 1, 1, Now + after, true, 5, 6, "Rosewhisper", "Thornfield", default, 0) });

        public void Enter(int list, int row)
        {
            if (Phone) Hand.Tap("enter " + V.Of(list)[row].Sn); else Hand.Click(WeddingHallListSpot.Enter, WeddingHallListWindow.IndexOf(list, row));
            Hand.Run(0.5);      // the next tap at the same place is a new one
        }
    }

    [GameData, Test]
    public void EachListHasItsWeddingsAndTheirHalls([Values] bool phone)
    {
        var r = new Rig(phone);
        Assert.That(r.V.Of(0).Select(x => x.Sn), Is.EqualTo(r.C.Open));
        Assert.That(r.V.Of(1).Select(x => x.Sn), Is.EqualTo(r.C.Progress));
        Assert.That((r.V.Of(0).Count, r.V.Of(1).Count), Is.EqualTo((5, 2)));
        Assert.That(r.V.Of(0)[0].Hall, Does.StartWith("Hall 6200000"));
    }

    [GameData, Test]
    public void OneWeddingIsAskedForAtATime([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Enter(1, 1);
        r.Enter(1, 1);
        r.Enter(0, 0);
        Assert.That(r.Sent, Is.EqualTo(new[] { r.V.Of(1)[1].Sn }));
        r.C.OnAnswered(0x18);
        r.Enter(0, 0);
        Assert.That(r.Sent, Has.Count.EqualTo(1), "a ticket is no answer");
        r.C.OnAnswered(2);
        r.Enter(0, 0);
        Assert.That(r.Sent, Has.Count.EqualTo(2), "a refusal gives the buttons back");
        r.Clock += 60_000;
        r.C.Tick();
        r.Enter(0, 1);
        Assert.That(r.Sent, Has.Count.EqualTo(3), "and so does an answer that never comes");
    }

    [GameData, Test]
    public void TheOtherFormStillWaitsUntilItIsClosed([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Enter(0, 0);
        r.Hand.Switch(!phone, r.C.Keep);
        r.Enter(0, 0);
        Assert.That((r.Phone, r.Sent.Count), Is.EqualTo((!phone, 1)));
        r.C.Close();
        r.Hand.Run(1);
        r.Hand.Close();
        r.Hand.Reopen(phone);
        r.Enter(0, 0);
        Assert.That(r.Sent, Has.Count.EqualTo(1), "opened again it still waits");
    }

    [GameData, Test]
    public void AWindowOpenedAgainWaitsForTheSameAnswer([Values] bool answered, [Values] bool phone)
    {
        var r = new Rig(phone);
        r.Enter(0, 0);
        r.C.Close();
        r.Hand.Run(1);
        Assert.That(r.C.IsClosed, Is.True);
        r.Hand.Close();
        if (answered) r.C.OnAnswered(2);
        r.Hand.Reopen(phone);
        r.Enter(0, 0);
        Assert.That(r.Sent, Has.Count.EqualTo(answered ? 2 : 1));
        r.Clock += 5_000;
        r.C.Tick();
        r.Enter(0, 0);
        Assert.That(r.Sent, Has.Count.EqualTo(answered ? 3 : 2), "the answer never came");
    }

    [GameData, Test]
    public void AWeddingCalledOffLeavesTheListWhereItWasScrolledTo()
    {
        var r = new Rig(false, 12);
        var list = ((WeddingHallListWindow)r.Hand.Pc).Lists[0];
        list.Bar.MoveTo((int)(2 * WeddingHallListWindow.RowStep));
        r.Manager.OnPacket(new WeddingPacket(0x19) { Id = (long)r.V.Of(0)[0].Sn });
        r.C.MarkRefresh();
        r.C.Tick();
        Assert.That((r.V.Of(0).Count, list.Bar.First), Is.EqualTo((11, 2 * WeddingHallListWindow.RowStep)));
    }

    [GameData, Test]
    public void ThreeWeddingsNeedNoBar()
    {
        var r = new Rig(false, 3, 4);
        var lists = ((WeddingHallListWindow)r.Hand.Pc).Lists;
        Assert.That((lists[0].Bar.Last, lists[1].Bar.Last), Is.EqualTo((0.0, 4 * WeddingHallListWindow.RowStep - WeddingHallListWindow.ListHigh)));
    }

    [GameData, Test]
    public void ThePageFitsEveryPhone([ValueSource(nameof(Screens))] PhoneScreen screen, [Values(1, 1.5)] double text)
    {
        var r = new Rig(true, 9, 4, screen, text);
        r.Hand.PartsFit("the lists");
        r.Enter(0, 0);
        r.Hand.PartsFit("while a wedding is asked for");
    }

    [GameData, Test]
    public void TheWindowRestsAndThePadGoesEverywhere([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Hand.RestsForNothing();
        if (!phone)
        {
            r.Hand.PadReachesAll();
            foreach (var l in r.Hand.Pc.Lists) l.Bar.MoveTo(0);
        }
        r.Enter(0, 0);
        r.Hand.RestsForNothing();
    }
}
