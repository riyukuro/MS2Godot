using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Shop;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The premium club as the engine draws it for a mouse and as the page of a phone, over the real controller (needs MS2_DATA).</summary>
[DataFixture]
public class VipWindowTests
{
    static readonly PhoneScreen[] Screens = [PhonePartsTests.Phone, new(2400, 1080, 400, Left: 110), new(1280, 720, 267, Left: 60), new(1280, 720, 320), new(3120, 1440, 510, Left: 130, Right: 130, Bottom: 60)];

    sealed class Rig
    {
        const long Now = 1_700_000_000;
        public long End = Now + 5 * 86400;
        public readonly VipState State = new();
        public readonly List<IOutPacket> Sent = [];
        public readonly List<int> Boxes = [];
        public int Shops;
        public readonly VipDialogController C;
        public readonly ProgressHand Hand;
        public readonly UiModel Model = ProgressData.Of.Model(50);
        readonly bool phone;

        public Rig(bool phone, PhoneScreen? screen = null, double text = 1)
        {
            this.phone = phone;
            C = new VipDialogController(State) { Send = Sent.Add, VipEndTime = () => End, ServerTime = () => Now, ToggleGoodsShop = () => Shops++, ShowClaimedBox = b => Boxes.Add(b.Id) };
            Hand = new ProgressHand(C, Model, phone, () => { var h = new VipWindowHost(C); return (h, h.Window); },
                kit => { var page = new PhoneVipWindow(kit); C.Native = page.View; return (page, new PhoneProgressHost(C, page, () => { if (C.Native == page.View) C.Native = null; })); }, screen, text)
            { Each = C.Tick };
            C.claims.Now = () => (long)(Hand.Now * 1000);
            Assert.That(Sent, Is.EqualTo(new IOutPacket[] { PremiumClubRequest.LoadClaimedItems() }), "it asks once what was taken");
            Sent.Clear();
        }

        public int First => Model.Tables.Vip.BenefitItems[0].Id;
        public void Take() { if (phone) Hand.Tap("take " + First); else Hand.Click(VipSpot.Take); }
        public bool Lit => phone ? !Hand.Part("take " + First).Off : Hand.Lit(VipSpot.Take);
        public void Buy() { if (phone) Hand.Tap("buy"); else Hand.Click(VipSpot.Buy); }
    }

    sealed class SavedPlace(string text) : ICharacterFolder
    {
        public string Read(string file) => text;
        public void Write(string file, string to) { }
    }

    /// <summary>On a small stage the club is drawn smaller: the place the player left it at is measured against that size.</summary>
    [GameData]
    [Test]
    public void OnASmallStageItOpensWhereItWasLeft()
    {
        const double W = 1280 / 1.5, H = 480;
        var r = new Rig(false);
        var saved = new DialogSettings(r.C.TypeName);
        DialogTransform.Write(saved, 200, 60, false, W, H);
        var host = r.C.Host;
        host.Folder = new SavedPlace(saved.ToString());
        (host.ClientStageW, host.ClientStageH) = (W, H);
        (r.Hand.PcHost.Player.StageW, r.Hand.PcHost.Player.StageH) = (W, H);
        r.C.LoadTransform();
        r.C.Layout(W, H);
        Assert.That(r.C.Native.Fit, Is.LessThan(0.9));
        var (x, y) = r.C.Position();
        Assert.That(x, Is.EqualTo(200).Within(1));
        Assert.That(y, Is.EqualTo(60).Within(1));
    }

    [GameData]
    [Test]
    public void AnItemIsAskedForOnceAndTakenWithTheAnswer([Values] bool phone)
    {
        var r = new Rig(phone);
        Assert.That(r.Lit, Is.True, "a member may take it");
        r.Take();
        r.Take();
        Assert.That(r.Sent, Is.EqualTo(new IOutPacket[] { PremiumClubRequest.ClaimItem(r.First) }), "two presses, one request");
        Assert.That(r.Lit, Is.False, "it waits");
        r.Hand.Redraws("the answer", () => r.State.ApplyBenefitClaimed(r.First));
        Assert.That(r.Boxes, Is.EqualTo(new[] { r.First }));
        r.Hand.Run(6);
        Assert.That(r.Lit, Is.False, "taken for today");
        r.Take();
        Assert.That(r.Sent, Has.Count.EqualTo(1));
    }

    [GameData]
    [Test]
    public void WithoutAnAnswerTheButtonComesBack([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Take();
        r.Hand.Run(6);
        Assert.That(r.Lit, Is.True, "five seconds without an answer");
        r.Take();
        Assert.That(r.Sent, Has.Count.EqualTo(2));
        r.State.ApplyBenefitClaimed(r.First);
        Assert.That(r.Lit, Is.False);
        r.State.ApplyClaimedList([]);        // the next day
        Assert.That(r.Lit, Is.True);
    }

    [GameData]
    [Test]
    public void WithoutTheMembershipNothingIsTaken([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Hand.Redraws("the membership ends", () => { r.End = 0; r.C.Tick(); });
        Assert.That(r.Lit, Is.False);
        r.Take();
        Assert.That(r.Sent, Is.Empty);
        r.Buy();
        Assert.That(r.Shops, Is.EqualTo(1), "the goods open");
        r.End = long.MaxValue / 2;
        r.C.Tick();
        Assert.That(r.Lit, Is.True, "bought while it is open");
    }

    /// <summary>What is asked for stays asked for when the option or a plugged mouse changes the form of the window.</summary>
    [GameData]
    [Test]
    public void TheOtherFormWaitsToo([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Take();
        r.Hand.Switch(!phone, () => r.C.Native = null);
        Assert.That(phone ? r.Hand.Lit(VipSpot.Take) : !r.Hand.Part("take " + r.First).Off, Is.False);
    }

    [GameData]
    [Test]
    public void AWaitingWindowCloses([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Take();
        Assert.That(r.C.EscapeKey(), Is.True);
        r.Hand.Run(1);
        Assert.That(r.C.IsClosed, Is.True);
        Assert.DoesNotThrow(() => r.State.ApplyBenefitClaimed(r.First), "the answer comes after it");
        Assert.That(r.Boxes, Is.Empty);
    }

    [GameData]
    [Test]
    public void AGamepadReachesAll() => new Rig(false).Hand.PadReachesAll();

    [GameData]
    [Test]
    public void AtRestItCostsNothing([Values] bool phone) => new Rig(phone).Hand.RestsForNothing();

    [GameData]
    [Test]
    public void ThePartsFit([ValueSource(nameof(Screens))] PhoneScreen screen, [Values(1, 1.5, 2)] double text)
    {
        var r = new Rig(true, screen, text);
        r.Hand.PartsFit("a member");
        r.End = 0;
        r.C.Tick();
        r.Hand.PartsFit("without it");
        r.Hand.Tap("card " + r.First);
        Assert.That(r.Hand.Page.Popup.Hidden, Is.False, "what the item is");
        r.Hand.PartsFit("an item");
    }
}

/// <summary>The offer that slides in, and the list of the salons, as the engine draws them (needs MS2_DATA).</summary>
[DataFixture]
public class OfferAndSalonsTests
{
    static readonly PhoneScreen[] Screens = [PhonePartsTests.Phone, new(2400, 1080, 400, Left: 110), new(1280, 720, 267, Left: 60), new(1280, 720, 320), new(3120, 1440, 510, Left: 130, Right: 130, Bottom: 60)];

    sealed class OfferRig
    {
        public readonly SmartRecommendNotifyDialogController C;
        public readonly ProgressHand Hand;
        public readonly List<SmartRecommendItem> Bills = [];
        public readonly List<string> Heard = [];
        readonly bool phone;
        public OfferView View => C.Native;

        public OfferRig(bool phone, PhoneScreen? screen = null, double text = 1)
        {
            this.phone = phone;
            var model = ProgressData.Of.Model(50);
            C = new() { OpenBilling = Bills.Add, PlaySound = Heard.Add, ServerTick = () => 1 + (uint)((Hand?.Now ?? 0) * 1000) };
            C.SetItem(new SmartRecommendItem(1, model.Tables.Vip.BenefitItems[0].ItemId, 1, 5, "Potions for a long fight", "Five potions at once", "Look", 0, 100, 0, 1, 0));
            Hand = new ProgressHand(C, model, phone, () => { var h = new OfferWindowHost(C); return (h, h.Window); },
                kit => { var page = new PhoneOfferWindow(kit); C.Native = page.View; return (page, new PhoneProgressHost(C, page, () => { if (C.Native == page.View) C.Native = null; })); }, screen, text)
            { Each = C.Tick };
        }

        public void Buy() { if (phone) Hand.Tap("buy"); else Hand.Click(OfferSpot.Buy); }
        public void Next() { if (phone) Hand.Tap("next"); else Hand.Click(OfferSpot.Next); }
    }

    /// <summary>The option, a plugged mouse or a turned screen gives the open offer another form: it goes on, with the time it has left.</summary>
    [GameData]
    [Test]
    public void TheOfferGoesOnInItsOtherForm([Values] bool phone)
    {
        var r = new OfferRig(phone);
        r.Hand.Run(6);
        r.Hand.Switch(!phone, () => r.C.Native = null);
        Assert.That(r.Heard, Has.Count.EqualTo(1), "it is heard when it comes");
        Assert.That((r.View.CanPress, r.View.Moves), Is.EqualTo((true, false)), "it does not come in again");
        r.Hand.Run(3);
        Assert.That(r.C.IsClosed, Is.False);
        r.Hand.Run(3);
        Assert.That(r.C.IsClosed, Is.True, "ten seconds in all");
    }

    [GameData]
    [Test]
    public void TheOfferComesOpensItsBillAndGoesWithNext([Values] bool phone)
    {
        var r = new OfferRig(phone);
        if (!phone)
        {
            Assert.That(r.Hand.Lit(OfferSpot.Buy), Is.False, "it still comes in");
            r.View.Buy();
            Assert.That(r.Bills, Is.Empty);
        }
        r.Hand.Run(1);
        r.Buy();
        Assert.That(r.Bills, Has.Count.EqualTo(1));
        Assert.That(r.C.IsClosed, Is.False, "it stays beside its bill");
        r.Next();
        r.View?.Hide();
        r.View?.Buy();
        r.Hand.Run(1);
        Assert.That(r.C.IsClosed, Is.True);
        Assert.That(r.Bills, Has.Count.EqualTo(1), "while it goes it takes no press");
    }

    [GameData]
    [Test]
    public void TheOfferGoesWhenItsTimeIsOver([Values] bool phone)
    {
        var r = new OfferRig(phone);
        r.Hand.Run(9);
        Assert.That(r.C.IsClosed, Is.False);
        r.Hand.Run(2);
        Assert.That(r.C.IsClosed, Is.True);
    }

    [GameData]
    [Test]
    public void TheOfferRests([Values] bool phone)
    {
        var r = new OfferRig(phone);
        r.Hand.Run(1);
        r.C.CloseDelayMs = static () => 0;
        r.Hand.RestsForNothing();
    }

    [GameData]
    [Test]
    public void TheOfferFits([ValueSource(nameof(Screens))] PhoneScreen screen, [Values(1, 1.5, 2)] double text)
    {
        var r = new OfferRig(true, screen, text);
        r.Hand.PartsFit("the offer");
        var page = r.Hand.Page as PhoneOfferWindow;
        Assert.That(page.Touched, Is.EqualTo(page.Offer.Box), "beside the card the taps are the game's");
        page.PutAtFoot(1);
        Assert.That(page.Offer.Box.Y, Is.GreaterThan(0), "it stays on the screen");
        r.Hand.PartsFit("elsewhere");
        page.PutAtFoot(screen.Height);
        Assert.That(page.Offer.Box.Bottom, Is.InRange(page.M.SafeBottom - 2 * page.M.Gap, page.M.SafeBottom), "over the bar at the foot of some screens");
        r.Hand.PartsFit("at the foot");
        var (wide, high) = PhoneOfferWindow.SizeOn(page.M, narrow: true);
        page.PutAt(new(page.M.SafeLeft + page.M.Gap, page.M.SafeTop + page.M.Gap, wide, high));
        Assert.That(page.Touched, Is.EqualTo(page.Offer.Box));
        r.Hand.PartsFit("narrow");
    }

    sealed class SalonsRig
    {
        public readonly BeautyListDialogController C;
        public readonly ProgressHand Hand;
        public readonly List<IOutPacket> Sent = [];
        public readonly List<MessageBoxData> Boxes = [];
        public bool May = true, Player = true;
        readonly bool phone;

        public SalonsRig(bool phone, PhoneScreen? screen = null, double text = 1)
        {
            this.phone = phone;
            C = new() { Send = Sent.Add, ShowBox = Boxes.Add, HasPlayer = () => Player, CanMoveFromHere = () => May };
            Hand = new ProgressHand(C, ProgressData.Of.Model(50), phone, () => { var h = new SalonsWindowHost(C); return (h, h.Window); },
                kit => { var page = new PhoneSalonsWindow(kit); C.Native = page.View; return (page, new PhoneProgressHost(C, page, () => { if (C.Native == page.View) C.Native = null; })); }, screen, text);
        }

        public void Go(int salon) { if (phone) Hand.Tap("salon " + salon); else Hand.Click(SalonsSpot.Salon, salon); }
    }

    [GameData]
    [Test]
    public void ASalonIsAskedForOnce([Values] bool phone, [Values(0, 1, 2)] int salon)
    {
        var r = new SalonsRig(phone);
        var view = r.C.Native;
        r.Go(salon);
        view.Go(salon);
        short kind = new short[] { BeautyListDialogController.KindHair, BeautyListDialogController.KindColoring, BeautyListDialogController.KindFace }[salon];
        Assert.That(r.Sent, Is.EqualTo(new IOutPacket[] { new BeautyListRequest(kind) }));
        r.Hand.Run(1);
        Assert.That(r.C.IsClosed, Is.True);
    }

    [GameData]
    [Test]
    public void FromAPlaceThatIsLeftForGoodItAsksFirst([Values] bool phone, [Values(0, 1)] int answer)
    {
        var r = new SalonsRig(phone) { May = false };
        var view = r.C.Native;
        r.Go(2);
        view.Go(2);
        Assert.That(r.Sent, Is.Empty);
        Assert.That(r.Boxes, Has.Count.EqualTo(1));
        r.Boxes[0].Callback(answer, r.Boxes[0]);
        Assert.That(r.Sent, Has.Count.EqualTo(answer == 0 ? 1 : 0));
    }

    [GameData]
    [Test]
    public void WithoutAPlayerTheListStays([Values] bool phone)
    {
        var r = new SalonsRig(phone) { Player = false };
        r.Go(0);
        r.Hand.Run(1);
        Assert.That(r.Sent, Is.Empty);
        Assert.That(r.C.IsClosed, Is.False);
        Assert.That(r.C.EscapeKey(), Is.True);
    }

    [GameData]
    [Test]
    public void AGamepadReachesAll() => new SalonsRig(false).Hand.PadReachesAll();

    [GameData]
    [Test]
    public void TheListRests([Values] bool phone) => new SalonsRig(phone).Hand.RestsForNothing();

    [GameData]
    [Test]
    public void TheListFits([ValueSource(nameof(Screens))] PhoneScreen screen, [Values(1, 1.5, 2)] double text) => new SalonsRig(true, screen, text).Hand.PartsFit("the salons");
}

/// <summary>The bill of the salons as the engine draws it for a mouse and as the page of a phone, over the real controller.</summary>
[DataFixture]
public class ServiceBillWindowTests
{
    static readonly PhoneScreen[] Screens = [PhonePartsTests.Phone, new(2400, 1080, 400, Left: 110), new(1280, 720, 267, Left: 60), new(1280, 720, 320), new(3120, 1440, 510, Left: 130, Right: 130, Bottom: 60)];

    sealed class Rig
    {
        public readonly BillDialogController C;
        public readonly BillData Data;
        public readonly ProgressHand Hand;
        public readonly List<(int Result, bool Coupon)> Answers = [];
        readonly bool phone;
        public ServiceBillView View => C.Native;

        public Rig(bool phone, string coupon = "", bool has = true, int kind = 1, int fee = 1, int rows = 1, bool sale = false, PhoneScreen? screen = null, double text = 1)
        {
            this.phone = phone;
            var model = ProgressData.Of.Model(50);
            Data = new BillData
            {
                Answer = (r, c) => Answers.Add((r, c)), Category = "Hair", ShopKind = kind, FeeType = fee, Price = 1000, CheckText = coupon, Checked = has,
                Warning = coupon.Length > 0 && !has ? "There is no coupon in the bag." : "",
                Rows = Enumerable.Range(0, rows).Select(i => ($"- A new look number {i}\n", "1,000")).ToList(),
            };
            C = new BillDialogController
            {
                Data = Data, HasPlayer = () => true, PriceText = (_, _, a, _) => a.ToString(), Wallet = () => [300, 200, 600, 0],
                ShopSale = (_, p, _) => sale ? (p / 2, 1) : (p, BeautyShopSales.NoSale),
            };
            Hand = new ProgressHand(C, model, phone, () => { var h = new ServiceBillWindowHost(C); return (h, h.Window); },
                kit => { var page = new PhoneServiceBillWindow(kit); C.Native = page.View; return (page, new PhoneProgressHost(C, page, () => { if (C.Native == page.View) C.Native = null; })); }, screen, text);
        }

        public void Ok() { if (phone) Hand.Tap("ok"); else Hand.Click(ServiceBillSpot.Ok); }
        public void Cancel() { if (phone) Hand.Tap("cancel"); else Hand.Click(ServiceBillSpot.Cancel); }
        public void Coupon() { if (phone) Hand.Tap("coupon"); else Hand.Click(ServiceBillSpot.Coupon); }
    }

    [GameData]
    [Test]
    public void ItPaysOnceAndNotBeforeThePriceWasSeen([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Ok();
        Assert.That(r.Answers, Is.Empty, "the press that opened it does not pay");
        r.Hand.Run(1);
        var view = r.View;
        r.Ok();
        view.PickOk();
        view.PickCancel();
        r.C.OnCallback("OnSubmit", [0.0, false]);
        Assert.That(r.Answers, Is.EqualTo(new[] { (0, false) }), "one answer");
        Assert.That(r.C.Data, Is.Null);
    }

    [GameData]
    [Test]
    public void QuickPressesNeverPay([Values] bool phone)
    {
        var r = new Rig(phone);
        for (int i = 0; i < 12; i++) { r.Ok(); r.Hand.Run(0.15); }
        Assert.That(r.Answers, Is.Empty);
        r.Hand.Run(1);
        r.Ok();
        Assert.That(r.Answers, Has.Count.EqualTo(1));
    }

    [GameData]
    [Test]
    public void NoAndEscapePayNothing([Values] bool phone, [Values] bool escape)
    {
        var r = new Rig(phone);
        if (escape) { if (!r.C.EscapeKey()) r.C.Close(); }
        else r.Cancel();
        r.View?.PickOk();
        r.Hand.Run(1);
        Assert.That(r.Answers.Any(a => a.Result == 0), Is.False);
        Assert.That(r.C.Data, Is.Null, "gone at once, also while a press does not count yet");
    }

    [GameData]
    [Test]
    public void TheCouponGoesFirstAndThePlayerMayKeepIt([Values] bool phone)
    {
        var r = new Rig(phone, "Use a hair coupon");
        Assert.That(r.View.UsesCoupon, Is.True);
        r.Hand.Run(1);
        r.Hand.Redraws("the tick", r.Coupon);
        Assert.That(r.View.UsesCoupon, Is.False);
        r.Ok();
        Assert.That(r.Answers, Is.Empty, "a quick press after the tick does not pay");
        r.Hand.Run(1);
        r.Hand.Switch(!phone);
        Assert.That(r.View.UsesCoupon, Is.False, "in its other form the bill still keeps the coupon");
    }

    [GameData]
    [Test]
    public void TheTickedCouponReachesTheShop([Values] bool phone, [Values] bool ticked)
    {
        var r = new Rig(phone, "Use a hair coupon");
        r.Hand.Run(1);
        if (!ticked) { r.Coupon(); r.Hand.Run(1); }
        r.Ok();
        Assert.That(r.Answers, Is.EqualTo(new[] { (0, ticked) }));
    }

    [GameData]
    [Test]
    public void WithoutTheCouponTheTickStaysOff([Values] bool phone)
    {
        var r = new Rig(phone, "Use a hair coupon", has: false);
        r.Hand.Run(1);
        r.Coupon();
        r.View.PickCoupon();
        Assert.That(r.View.UsesCoupon, Is.False);
        r.Hand.Run(1);
        r.Ok();
        Assert.That(r.Answers, Is.EqualTo(new[] { (0, false) }));
    }

    [GameData]
    [Test]
    public void AnotherPriceHasToBeSeenAgain([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Hand.Run(1);
        r.Hand.Redraws("the price", () => r.C.UpdatePrice(2000));
        r.Ok();
        Assert.That(r.Answers, Is.Empty);
        Assert.That(r.View.Sum, Is.EqualTo("2000"));
        r.Hand.Run(1);
        r.Ok();
        Assert.That(r.Answers, Has.Count.EqualTo(1));
    }

    [GameData]
    [Test]
    public void APriceThatComesUnderAPressIsNotPaid([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Hand.Run(1);
        r.Hand.HoldWhile("ok", ServiceBillSpot.Ok, 0, () => r.C.UpdatePrice(2000));
        Assert.That(r.Answers, Is.Empty);
    }

    [GameData]
    [Test]
    public void TwoMoneysStandWithTheirNames([Values] bool phone)
    {
        var r = new Rig(phone, fee: 4);
        int names = r.View.SumNames.Split('\n').Length;
        Assert.That(names, Is.GreaterThan(1));
        Assert.That(r.View.Sum.Split('\n').Length, Is.GreaterThanOrEqualTo(names));
        if (phone) foreach (var name in r.View.SumNames.Split('\n')) Assert.That(r.Hand.Says(), Does.Contain(PhoneMarkup.Text(name)));
    }

    [GameData]
    [Test]
    public void ASaleShowsThePriceBefore([Values] bool phone)
    {
        var r = new Rig(phone, sale: true);
        Assert.That((r.View.Sum, r.View.Before, r.View.OfCafe), Is.EqualTo(("500", "1,000", false)));
        if (phone) Assert.That(r.Hand.Says(), Does.Contain("1,000"));
    }

    [GameData]
    [Test]
    public void TheBillRests([Values] bool phone) => new Rig(phone, "Use a hair coupon").Hand.RestsForNothing();

    [GameData]
    [Test]
    public void AGamepadReachesAll() => new Rig(false, "Use a hair coupon").Hand.PadReachesAll();

    [GameData]
    [Test]
    public void TheBillFits([ValueSource(nameof(Screens))] PhoneScreen screen, [Values(1, 1.5, 2)] double text)
    {
        foreach (var (kind, rows) in new[] { (1, 1), (0, 9), (2, 3) })
            foreach (bool has in new[] { true, false })
                new Rig(true, "Use a hair coupon from the bag", has, kind, 4, rows, true, screen, text).Hand.PartsFit($"kind {kind}, {rows} rows");
    }
}
