using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The bill of an offer as the engine draws it for a mouse and as the page of a phone, over the real controller.</summary>
[DataFixture]
public class SmartBillWindowTests
{
    static readonly PhoneScreen[] Screens = [PhonePartsTests.Phone, new(2400, 1080, 400, Left: 110), new(1280, 720, 267, Left: 60), new(1280, 720, 320)];
    static readonly SmartRecommendBillingReply Yes = new(true), No = new(false);

    sealed class Rig
    {
        public readonly SmartRecommendBillingDialogController C;
        public readonly ProgressHand Hand;
        public readonly SmartBillAsks Asks;
        public readonly List<int> Sent = [], Notices = [], Bought = [];
        public long Mesos = 1_000_000;
        public bool HasItem = true;
        readonly bool phone;
        public SmartBillView View => C.Native;

        public Rig(bool phone, bool mesos = true, int code = 1, SmartBillAsks asks = null, PhoneScreen? screen = null, double text = 1, string about = "Five potions at once")
        {
            this.phone = phone;
            var model = ProgressData.Of.Model(50);
            int item = model.Tables.Vip.BenefitItems[0].ItemId;
            Asks = asks ?? new() { Now = () => (long)((Hand?.Now ?? 0) * 1000) };
            C = new()
            {
                Asks = Asks, Send = p => Sent.Add(((SmartRecommendBillingRequest)p).Code), PlayerMesos = () => Mesos, HasRequiredItem = (_, _, _) => HasItem,
                SystemNoticeId = Notices.Add, OnPurchaseAccepted = i => Bought.Add(i.Code),
            };
            C.SetItem(new SmartRecommendItem(code, item, 1, 5, "Potions for a long fight", about, "Look", 0, mesos ? 1000 : 0, mesos ? 0 : item, 1, mesos ? 0 : 3));
            Hand = new ProgressHand(C, model, phone, () => { var h = new SmartBillWindowHost(C); return (h, h.Window); },
                kit => { var page = new PhoneSmartBillWindow(kit); C.Native = page.View; return (page, new PhoneProgressHost(C, page, () => { if (C.Native == page.View) C.Native = null; })); }, screen, text)
            { Each = C.Tick };
        }

        public void Ok() { if (phone) Hand.Tap("ok"); else Hand.Click(SmartBillSpot.Ok); }
        public void Cancel() { if (phone) Hand.Tap("cancel"); else Hand.Click(SmartBillSpot.Cancel); }
    }

    [GameData]
    [Test]
    public void ItShowsWhatIsBought([Values] bool phone, [Values] bool mesos)
    {
        var r = new Rig(phone, mesos);
        List<(string Name, object Value)> members = [];
        Assert.That(r.View.Members(r.View.Item, members), Is.True, "the slot has its picture");
        Assert.That(members.Any(m => m.Name == "iconPath" && m.Value is string { Length: > 0 }), Is.True);
        Assert.That(r.View.TipOf(r.View.Item), Is.Not.Null.And.Not.Empty, "and its tooltip");
        Assert.That((r.View.Name.Length > 0, r.View.About, r.View.ByMesos), Is.EqualTo((true, "Five potions at once", mesos)));
    }

    [GameData]
    [Test]
    public void ItAsksOnceAndNotBeforeThePriceWasSeen([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Ok();
        Assert.That(r.Sent, Is.Empty, "the press that opened it does not pay");
        r.Hand.Run(1);
        r.Ok();
        r.Ok();
        r.View.PickOk();
        r.C.OnCallback("OnConfirm", []);
        Assert.That(r.Sent, Is.EqualTo(new[] { 1 }), "one request");
        Assert.That(r.View.Waits, Is.True);
        r.C.OnPacket(Yes);
        r.C.OnPacket(Yes);
        Assert.That(r.Bought, Is.EqualTo(new[] { 1 }), "one notice");
        Assert.That(r.C.IsClosed, Is.True);
    }

    [GameData]
    [Test]
    public void QuickPressesNeverPay([Values] bool phone)
    {
        var r = new Rig(phone);
        for (int i = 0; i < 12; i++) { r.Ok(); r.Hand.Run(0.15); }
        Assert.That(r.Sent, Is.Empty);
        r.Hand.Run(1);
        r.Ok();
        Assert.That(r.Sent, Has.Count.EqualTo(1));
    }

    [GameData]
    [Test]
    public void NoAndEscapeAskForNothing([Values] bool phone, [Values] bool escape)
    {
        var r = new Rig(phone);
        if (escape) { if (!r.C.EscapeKey()) r.C.Close(); }
        else r.Cancel();
        r.View?.PickOk();
        r.Hand.Run(1);
        Assert.That(r.Sent, Is.Empty);
        Assert.That(r.C.IsClosed, Is.True, "gone also while a press does not count yet");
    }

    [GameData]
    [Test]
    public void WhatThePlayerLacksIsSaidAndNothingIsAsked([Values] bool phone, [Values] bool mesos)
    {
        var r = new Rig(phone, mesos) { Mesos = 999, HasItem = false };
        r.Hand.Run(1);
        r.Ok();
        Assert.That(r.Sent, Is.Empty);
        Assert.That(r.Notices, Is.EqualTo(new[] { mesos ? SmartRecommendBillingDialogController.LackMesoNoticeId : SmartRecommendBillingDialogController.LackItemNoticeId }));
        (r.Mesos, r.HasItem) = (1000, true);
        r.Hand.Run(1);
        r.Ok();
        Assert.That(r.Sent, Has.Count.EqualTo(1), "with it the same bill pays");
    }

    [GameData]
    [Test]
    public void ARefusalLeavesTheBillAndItCanBeAskedAgain([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Hand.Run(1);
        r.Ok();
        r.Hand.Redraws("the button", () => r.C.OnPacket(No));
        Assert.That((r.C.IsClosed, r.View.Waits), Is.EqualTo((false, false)));
        Assert.That(r.Bought, Is.Empty);
        r.Hand.Run(1);
        r.Ok();
        Assert.That(r.Sent, Has.Count.EqualTo(2));
    }

    [GameData]
    [Test]
    public void WithoutAnAnswerTheButtonComesBack([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Hand.Run(1);
        r.Ok();
        r.Hand.Run(4);
        r.Ok();
        Assert.That(r.Sent, Has.Count.EqualTo(1));
        r.Hand.Run(2);
        Assert.That(r.View.Waits, Is.False);
        r.C.OnPacket(Yes);
        Assert.That(r.Bought, Is.EqualTo(new[] { 1 }), "a late answer is still this one's");
        Assert.That(r.C.IsClosed, Is.True);
    }

    /// <summary>The answer does not name its offer.</summary>
    [GameData]
    [Test]
    public void ALateAnswerIsNotTakenForAnotherOffer([Values] bool phone)
    {
        var first = new Rig(phone);
        first.Hand.Run(1);
        first.Ok();
        first.Cancel();
        var other = new Rig(phone, code: 2, asks: first.Asks);
        other.Hand.Run(1);
        other.C.OnPacket(Yes);
        Assert.That(other.Bought, Is.EqualTo(new[] { 1 }), "what was asked for");
        Assert.That(other.C.IsClosed, Is.False, "the other bill stays");
        other.Ok();
        Assert.That(other.Sent, Is.EqualTo(new[] { 2 }));
        other.C.OnPacket(No);
        Assert.That(other.Bought, Has.Count.EqualTo(1));
    }

    [GameData]
    [Test]
    public void TheSameOfferOpenedAgainWaitsForItsAnswer([Values] bool phone)
    {
        var first = new Rig(phone);
        first.Hand.Run(1);
        first.Ok();
        first.Cancel();
        var again = new Rig(phone, asks: first.Asks);
        again.Hand.Run(1);
        again.Ok();
        Assert.That(again.Sent, Is.Empty);
        Assert.That(again.View.Waits, Is.True);
        again.C.OnPacket(Yes);
        Assert.That(again.C.IsClosed, Is.True);
    }

    [Test]
    public void AnAnswerToNothingBuysNothing()
    {
        long now = 0;
        var asks = new SmartBillAsks { Now = () => now };
        var item = new SmartRecommendItem(1, 1, 1, 1, "", "", "", 0, 1, 0, 1, 0);
        Assert.That(asks.Bought(Yes), Is.Null);
        Assert.That((asks.Begin(item), asks.Begin(item)), Is.EqualTo((true, false)));
        now = (long)(SmartBillAsks.Keeps * 1000) + 1;
        Assert.That(asks.Bought(Yes), Is.Null, "too late to be sure");
        asks.Clear();
        Assert.That(asks.Begin(item), Is.True);
        asks.Clear();
        Assert.That((asks.Out(item), asks.Bought(Yes)), Is.EqualTo((false, (SmartRecommendItem)null)), "another character");
    }

    [GameData]
    [Test]
    public void ItGoesOnInItsOtherForm([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Hand.Run(1);
        r.Ok();
        r.Hand.Switch(!phone);
        r.Hand.Run(1);
        r.View.PickOk();
        Assert.That(r.Sent, Has.Count.EqualTo(1), "it still waits");
        r.C.OnPacket(Yes);
        Assert.That((r.C.IsClosed, r.Bought.Count), Is.EqualTo((true, 1)));
    }

    [GameData]
    [Test]
    public void TheBillRests([Values] bool phone, [Values] bool waits)
    {
        var r = new Rig(phone);
        r.Hand.Run(1);
        if (waits) { r.Asks.Now = static () => 0; r.Ok(); r.Hand.Run(0.5); }
        r.Hand.RestsForNothing();
    }

    [GameData]
    [Test]
    public void ThePageFits([ValueSource(nameof(Screens))] PhoneScreen screen, [Values(1, 1.5, 2)] double text, [Values] bool mesos) =>
        new Rig(true, mesos, screen: screen, text: text, about: string.Join(' ', Enumerable.Repeat("Five potions at once for a long fight.", 6))).Hand.PartsFit("the bill of an offer");

    [GameData]
    [Test]
    public void ThePageLiesOnTheWholeScreen() => new Rig(true).Hand.LiesOnTheWholeScreen();
}
