using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Shop;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The premium club's shop as the engine draws it for a mouse and as the page of a phone, over the real controller.</summary>
[DataFixture]
public class VipGoodsShopWindowTests
{
    static readonly PhoneScreen[] Screens = [PhonePartsTests.Phone, new(2400, 1080, 400, Left: 110), new(1280, 720, 267, Left: 60), new(1280, 720, 320)];
    const long Now = 1_700_000_000, Day = 86400;

    /// <summary>Tables of this fixture's own, for its goods are not the data's.</summary>
    static readonly PerDataSet<Goods> sets = new();
    sealed class Goods
    {
        public readonly GameTables Tables = new(ProgressData.Of.Packs, "en");
        public readonly VipTable Own;
        public Goods() => Own = Tables.Vip;

        /// <summary>The data's goods, or two pages and one more: a reduced one of which one a day is left, one whose sale begins tomorrow, a free one.</summary>
        public void Put(bool many)
        {
            var goods = many ? Many() : Own.Goods;
            var table = new VipTable(goods, Own.BenefitItems, Own.BenefitEffects, goods.ToDictionary(g => g.Id, g => Own.GoodsName(g.Id) is { Length: > 0 } n ? n : "A membership of thirty days " + g.Id));
            typeof(GameTables).GetField("vip", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(Tables, new BalanceView<VipTable>(null, _ => table));
        }

        List<VipGoods> Many()
        {
            int item = Own.BenefitItems[0].ItemId, other = Own.BenefitItems[^1].ItemId;
            long zone = Ms2.Net.MsTime.CalcZoneOffset;
            VipGoods Card(int i, long price, long sale, int limit = 0, long from = 0, long to = 0, params int[] items) => new(9001 + i, from == 0 ? 0 : from - zone, to == 0 ? 0 : to - zone,
                (uint)(100 - i), 30 * Day, price, sale, i % 6, 0, limit, limit > 0 ? 1 : 0, items, items.Select(_ => 1).ToList(), items.Select((_, k) => k + 1).ToList(), items.Select(_ => 0L).ToList());
            return
            [
                Card(0, 1500, 1200, 3, 0, 0, item), Card(1, 990, 990, 0, 0, 0, item, other), Card(2, 12345678, 9999999, 0, Now - Day, Now + Day, item, other, item),
                Card(3, 300, 300, 0, Now + Day, Now + 3 * Day, item), Card(4, 500, 0), Card(5, 700, 700), Card(6, 800, 700), Card(7, 900, 900), Card(8, 1000, 1000, 0, 0, 0, other),
            ];
        }
    }

    sealed class Rig
    {
        public long End;
        public long Time = Now;
        public readonly VipState State;
        public readonly List<IOutPacket> Sent = [];
        public readonly List<MarketBillParam> Bills = [];
        public readonly List<string> Boxes = [], Bought = [];
        public int Lacks;
        public readonly VipGoodsShopDialogController C;
        public readonly ProgressHand Hand;
        public readonly UiModel Model;
        public readonly bool Phone;
        public VipGoodsView View => C.Native;

        public Rig(bool phone, bool many = true, PhoneScreen? screen = null, double text = 1, VipState state = null)
        {
            State = state ?? new();
            Phone = phone;
            var data = sets.Value ??= new();
            data.Put(many);
            Model = new UiModel(data.Tables) { HasLocalPlayer = true };
            Model.Player.Level = 50;
            (Model.Player.Merats, Model.Player.RedMerat) = (100_000_000, 100_000_000);
            State.ApplyGoodsRemaining(data.Tables.Vip.Goods.Where(g => g.HasBuyLimit).Select(g => (g.Id, g.BuyLimit)).ToList());
            C = new VipGoodsShopDialogController(State)
            {
                Send = Sent.Add, VipEndTime = () => End, ServerTime = () => Time, VipPeriodLimitDays = () => 90, OpenMarketBill = Bills.Add, ShowBox = Boxes.Add,
                ShowPurchasedBox = (_, m) => Bought.Add(m), ShowLackMeratAsk = () => Lacks++, SystemNotice = _ => Lacks++,
            };
            Hand = new ProgressHand(C, Model, phone, () => { var h = new VipGoodsShopWindowHost(C); return (h, h.Window); },
                kit => { var page = new PhoneVipGoodsShopWindow(kit); C.Native = page.View; return (page, new PhoneProgressHost(C, page, () => { if (C.Native == page.View) C.Native = null; })); }, screen, text)
            { Each = () => C.Tick((ulong)(Hand.Now * 1000)) };
            C.orders.Now = () => (long)(Hand.Now * 1000);
            Assert.That(Sent, Is.EqualTo(new IOutPacket[] { PremiumClubRequest.LoadGoods() }), "it asks once what is left");
            Sent.Clear();
        }

        public ClubGoodsRow Row(int i) => View.Rows[i];
        public void Buy(int i) { if (Hand.Page != null) Hand.Tap("buy " + Row(i).Id); else Hand.Click(ClubShopSpot.Buy, i); }
        public bool Lit(int i) => Hand.Page != null ? !Hand.Part("buy " + Row(i).Id).Off : Hand.Lit(ClubShopSpot.Buy, i);
        /// <summary>OK on a bill, as the bill's own window reports it.</summary>
        public void Confirm(MarketBillParam bill) => bill.Buy(bill, new Dictionary<int, long> { [bill.Currency] = bill.Rows[0].Price });
        public IOutPacket[] Orders(params int[] ids) => ids.Select(id => (IOutPacket)PremiumClubRequest.PurchaseGoods(id)).ToArray();
    }

    sealed class SavedPlace(string text) : ICharacterFolder
    {
        public string Read(string file) => text;
        public void Write(string file, string to) { }
    }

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
        Assert.That(r.View.Fit, Is.LessThan(0.9));
        var (x, y) = r.C.Position();
        Assert.That(x, Is.EqualTo(200).Within(1));
        Assert.That(y, Is.EqualTo(60).Within(1));
    }

    [GameData]
    [Test]
    public void TheBenefitsBarHasOneLength()
    {
        var win = (VipGoodsShopWindow)new Rig(false).Hand.Pc;
        double track = VipGoodsShopWindow.AboutBarHigh - 2 * VipGoodsShopWindow.Arrow;
        win.SetAbout(5 * 18, 18);
        Assert.That(win.About.Bar.ThumbHeight, Is.Zero, "they fit");
        win.SetAbout(10 * 18 + 4, 18);
        Assert.That(win.About.Bar.ThumbHeight, Is.EqualTo(track / 2).Within(0.01), "half its track, as the movie's");
        win.SetAbout(30 * 18 + 4, 18);
        Assert.That(win.About.Bar.ThumbHeight, Is.EqualTo(track / 2).Within(0.01), "for a longer text too");
    }

    [Test]
    public void ThePageButtonsSayWhatTheyDo()
    {
        foreach (var spot in System.Enum.GetValues<ClubShopSpot>())
            Assert.That(VipGoodsShopWindow.PageTip(spot) != null, Is.EqualTo(spot is ClubShopSpot.First or ClubShopSpot.Prev or ClubShopSpot.Next), $"{spot}");
    }

    [GameData]
    [Test]
    public void ItStaysWholeOnEveryStage()
    {
        var r = new Rig(false);
        r.Hand.StaysWhole(0, () => r.View.Fit, ClubShopSpot.Effect);
    }

    [GameData]
    [Test]
    public void ItShowsWhatTheDataSells([Values] bool phone, [Values] bool many)
    {
        var r = new Rig(phone, many);
        var goods = r.C.VisibleGoods(Now);
        Assert.That(goods, Is.Not.Empty);
        Assert.That(r.View.Rows.Select(x => x.Id), Is.EqualTo(goods.Select(g => g.Id)));
        Assert.That(r.View.Rows.All(x => x.Name.Length > 0 && x.PriceText.Length > 0), Is.True);
        Assert.That(r.View.EffectIcon, Is.Not.Empty);
        Assert.That(r.View.EffectTip(), Is.Not.Null.And.Not.Empty);
        if (!many) return;
        List<(string Name, object Value)> members = [];
        var item = r.Row(1).Items[1];
        Assert.That(r.View.Members(item.Slot, members), Is.True, "the slot has its picture");
        Assert.That(members.Any(m => m.Name == "iconPath" && m.Value is string { Length: > 0 }), Is.True);
        Assert.That(r.View.ItemTip(r.Row(1).Id, item.Place), Is.Not.Null.And.Not.Empty, "and its tooltip");
        Assert.That((r.Row(0).OldPrice, r.Row(1).OldPrice, r.Row(0).Limit.Length > 0, r.Row(2).Period.Length > 0, r.Row(3).Later), Is.EqualTo((1500L, 0L, true, true, true)));
    }

    /// <summary>The grey price of a sale that has not begun clicks as the movie's does, and asks for nothing.</summary>
    [GameData]
    [Test]
    public void ASaleThatHasNotBegunOnlyClicks()
    {
        var r = new Rig(false);
        Assert.That((r.Row(3).Later, r.Lit(3)), Is.EqualTo((true, false)));
        var at = r.Hand.Pc.PlaceOf(new((int)ClubShopSpot.Buy, 3)).Value;
        Assert.That(r.Hand.Pc.PressSound(at.X + at.Width / 2, at.Y + at.Height / 2), Is.EqualTo(UiSound.ButtonClick));
        r.Buy(3);
        Assert.That((r.Bills.Count, r.Sent.Count), Is.EqualTo((0, 0)));
    }

    [GameData]
    [Test]
    public void AMembershipIsPaidForOnce([Values] bool phone)
    {
        var r = new Rig(phone);
        int id = r.Row(1).Id;
        r.Buy(1);
        Assert.That(r.Bills, Has.Count.EqualTo(1), "a press opens its bill");
        Assert.That((r.Bills[0].Rows[0].ItemId, r.Bills[0].Rows[0].Price), Is.EqualTo((id, 990L)));
        Assert.That(r.Sent, Is.Empty, "and pays nothing yet");
        r.Hand.Redraws("the bill's OK", () => r.Confirm(r.Bills[0]));
        r.Confirm(r.Bills[0]);
        Assert.That(r.Sent, Is.EqualTo(r.Orders(id)), "two presses, one request");
        Assert.That((r.Lit(1), r.Lit(0)), Is.EqualTo((false, true)), "this one waits, the others do not");
        r.Buy(1);
        r.View.Buy(1);
        Assert.That(r.Bills, Has.Count.EqualTo(1));
        r.Hand.Redraws("the answer", () => r.State.ApplyGoodsPurchased(id));
        Assert.That(r.Bought, Has.Count.EqualTo(1), "what was bought is said once");
        Assert.That(r.Lit(1), Is.True);
        r.Hand.Run(6);
        Assert.That((r.Bought.Count, r.Sent.Count), Is.EqualTo((1, 1)));
    }

    [GameData]
    [Test]
    public void ABillThatIsShutPaysNothing([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Buy(0);
        r.Hand.Run(6);
        Assert.That((r.Sent.Count, r.Lit(0)), Is.EqualTo((0, true)));
        r.Buy(0);
        Assert.That(r.Bills, Has.Count.EqualTo(2), "it can be asked for again");
    }

    [GameData]
    [Test]
    public void TwoBillsOfOneMembershipPayOnce([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Buy(1);
        r.Buy(1);
        foreach (var b in r.Bills) r.Confirm(b);
        Assert.That(r.Sent, Is.EqualTo(r.Orders(r.Row(1).Id)));
    }

    [GameData]
    [Test]
    public void WithoutAnAnswerTheButtonComesBack([Values] bool phone)
    {
        var r = new Rig(phone);
        int id = r.Row(1).Id;
        r.Buy(1);
        r.Confirm(r.Bills[0]);
        r.Hand.Run(4);
        Assert.That(r.Lit(1), Is.False);
        r.Hand.Redraws("five seconds without an answer", () => r.Hand.Run(2));
        Assert.That(r.Lit(1), Is.True);
        r.State.ApplyGoodsPurchased(id);
        Assert.That((r.Bought.Count, r.Lit(1)), Is.EqualTo((1, true)), "the late answer is still said");
    }

    [GameData]
    [Test]
    public void ALateAnswerAfterItOpenedAgainIsSaidOnce([Values] bool phone)
    {
        var r = new Rig(phone);
        int id = r.Row(1).Id;
        r.Buy(1);
        r.Confirm(r.Bills[0]);
        r.C.CloseAtOnce();
        r.Hand.Reopen(phone);
        r.State.ApplyGoodsPurchased(id);
        r.Hand.Run(1);
        Assert.That((r.Bought.Count, r.Lit(1)), Is.EqualTo((1, true)));
        Assert.That(r.Sent, Is.EqualTo(new[] { r.Orders(id)[0], PremiumClubRequest.LoadGoods() }), "it asks what is left again, and pays for nothing");
    }

    /// <summary>The HUD makes the shop anew at every opening; what is out belongs to the player.</summary>
    [GameData]
    [Test]
    public void AShopOpenedAnewKnowsWhatIsOut([Values] bool phone)
    {
        var first = new Rig(phone);
        int id = first.Row(1).Id;
        first.Buy(1);
        first.Confirm(first.Bills[0]);
        first.C.CloseAtOnce();
        var r = new Rig(phone, state: first.State);
        Assert.That((r.Lit(1), r.Lit(0)), Is.EqualTo((false, true)), "its answer is still out");
        r.Buy(1);
        Assert.That(r.Bills, Is.Empty);
        r.State.ApplyGoodsPurchased(id);
        Assert.That((r.Lit(1), r.Bought.Count, first.Bought.Count), Is.EqualTo((true, 1, 0)));
        r.Hand.Run(1);      // a quick second tap at the same place is none
        r.Buy(1);
        r.Confirm(r.Bills[0]);
        r.C.CloseAtOnce();
        r.State.ApplyGoodsPurchased(id);
        Assert.That(new Rig(phone, state: first.State).Lit(1), Is.True, "answered while no shop was open");
    }

    [GameData]
    [Test]
    public void ABillThatOutlastsItsShopPaysOnce([Values] bool phone)
    {
        var first = new Rig(phone);
        int id = first.Row(1).Id;
        first.Buy(1);
        first.C.CloseAtOnce();
        var r = new Rig(phone, state: first.State);
        r.Buy(1);
        first.Confirm(first.Bills[0]);
        r.Confirm(r.Bills[0]);
        Assert.That(first.Sent.Concat(r.Sent), Is.EqualTo(r.Orders(id)));
    }

    [GameData]
    [Test]
    public void AnotherLoginHasNothingOut()
    {
        var first = new Rig(false);
        first.Buy(1);
        first.Confirm(first.Bills[0]);
        first.C.CloseAtOnce();
        first.State.Reset();
        Assert.That(first.State.GoodsOrders.Any, Is.False);
    }

    [GameData]
    [Test]
    public void WhoHasEnoughDaysIsTold([Values] bool phone)
    {
        var r = new Rig(phone) { End = Now + 91 * Day };
        r.Buy(1);
        Assert.That((r.Boxes.Count, r.Bills.Count, r.Sent.Count), Is.EqualTo((1, 0, 0)));
        r.End = Now + 90 * Day;
        r.Hand.Run(1);
        r.Buy(1);
        Assert.That((r.Boxes.Count, r.Bills.Count), Is.EqualTo((1, 1)));
    }

    [GameData]
    [Test]
    public void WhatThePlayerLacksIsSaidAndNothingIsAsked([Values] bool phone)
    {
        var r = new Rig(phone);
        (r.Model.Player.Merats, r.Model.Player.RedMerat) = (989, 989);
        r.Buy(1);
        r.Confirm(r.Bills[0]);
        Assert.That((r.Lacks, r.Sent.Count, r.Lit(1)), Is.EqualTo((1, 0, true)));
        (r.Model.Player.Merats, r.Model.Player.RedMerat) = (990, 990);
        r.Confirm(r.Bills[0]);
        Assert.That(r.Sent, Has.Count.EqualTo(1), "with it the same bill pays");
    }

    [GameData]
    [Test]
    public void OneWhoseSaleHasNotBegunIsNotSold([Values] bool phone)
    {
        var r = new Rig(phone);
        Assert.That(r.Lit(3), Is.False);
        r.Buy(3);
        r.View.Buy(3);
        Assert.That(r.Bills, Is.Empty);
    }

    [GameData]
    [Test]
    public void WhatIsSoldOutGoes([Values] bool phone)
    {
        var r = new Rig(phone);
        int id = r.Row(0).Id, count = r.View.Rows.Count;
        for (int i = 0; i < 2 && !phone; i++) r.Hand.Click(ClubShopSpot.Next);
        r.Hand.Redraws("the server's list", () => r.State.ApplyGoodsRemaining([(id, 0)]));
        Assert.That((r.View.Rows.Count, r.View.Page), Is.EqualTo((count - 1, phone ? 0 : 1)), "the last page went with it, the one before shows");
        r.Hand.Redraws("more again", () => r.State.ApplyGoodsRemaining([(id, 1)]));
        Assert.That((r.View.Rows.Count, r.View.Page), Is.EqualTo((count, phone ? 0 : 1)), "the page stays");
        r.State.ApplyGoodsRemaining([(id, 0)]);
        Assert.That(r.View.Rows.Any(x => x.Id == id), Is.False);
    }

    [GameData]
    [Test]
    public void OneWhoseSaleEndsGoesWithinASecond([Values] bool phone)
    {
        var r = new Rig(phone);
        int id = r.Row(2).Id;
        r.Hand.Run(1.1);
        r.Time = Now + Day + 1;
        r.Hand.Run(1.1);
        Assert.That(r.View.Rows.Any(x => x.Id == id), Is.False);
    }

    [GameData]
    [Test]
    public void ItTurnsItsPages()
    {
        var r = new Rig(false);
        int[] Shown() => Enumerable.Range(0, r.View.Rows.Count).Where(i => r.Hand.Pc.PlaceOf(new((int)ClubShopSpot.Buy, i)) != null).ToArray();
        Assert.That(Shown(), Is.EqualTo(new[] { 0, 1, 2, 3 }));
        Assert.That((r.Hand.Lit(ClubShopSpot.Prev), r.Hand.Lit(ClubShopSpot.Next), r.Hand.Pc.PlaceOf(new((int)ClubShopSpot.First, 0)) == null), Is.EqualTo((false, true, true)));
        r.Hand.Redraws("a page", () => r.Hand.Click(ClubShopSpot.Next));
        Assert.That(Shown(), Is.EqualTo(new[] { 4, 5, 6, 7 }));
        r.Buy(5);
        Assert.That(r.Bills[0].Rows[0].ItemId, Is.EqualTo(r.Row(5).Id), "the card that is seen is the one that is bought");
        r.Hand.Click(ClubShopSpot.Next);
        r.Hand.Click(ClubShopSpot.Next);
        Assert.That((Shown().Length, r.View.Page, r.Hand.Lit(ClubShopSpot.Next)), Is.EqualTo((1, 2, false)));
        r.Hand.Click(ClubShopSpot.Prev);
        Assert.That(r.View.Page, Is.EqualTo(1));
        r.Hand.Click(ClubShopSpot.First);
        Assert.That(r.View.Page, Is.EqualTo(0));
    }

    [GameData]
    [Test]
    public void ItGoesOnInItsOtherForm([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Buy(1);
        r.Confirm(r.Bills[0]);
        r.Hand.Switch(!phone, () => r.C.Native = null);
        Assert.That(r.Lit(1), Is.False, "it still waits");
        r.State.ApplyGoodsPurchased(r.Row(1).Id);
        Assert.That((r.Lit(1), r.Bought.Count), Is.EqualTo((true, 1)));
    }

    [GameData]
    [Test]
    public void EscapeAsksForNothing([Values] bool phone)
    {
        var r = new Rig(phone);
        if (!r.C.EscapeKey()) r.C.Close();
        r.Hand.Run(1);
        Assert.That((r.C.IsClosed, r.Sent.Count, r.Bills.Count), Is.EqualTo((true, 0, 0)));
    }

    [GameData]
    [Test]
    public void APadReachesEverything() => new Rig(false).Hand.PadReachesAll();

    [GameData]
    [Test]
    public void ThePageRests([Values] bool waits)
    {
        var r = new Rig(true);
        if (waits) { r.C.orders.Now = static () => 0; r.Buy(1); r.Confirm(r.Bills[0]); }
        r.Hand.RestsForNothing();
    }

    [GameData]
    [Test]
    public void TheWindowRests([Values] bool waits)
    {
        var r = new Rig(false);
        if (waits) { r.C.orders.Now = static () => 0; r.Buy(1); r.Confirm(r.Bills[0]); }
        r.Hand.RestsForNothing();
    }

    [GameData]
    [Test]
    public void ThePageFits([ValueSource(nameof(Screens))] PhoneScreen screen, [Values(1, 1.5, 2)] double text) =>
        new Rig(true, screen: screen, text: text).Hand.PartsFit("the premium club's shop");
}
