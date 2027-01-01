using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Shop;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>A limited offer as the engine draws it for a mouse and as the page of a phone, over the real controller.</summary>
[DataFixture]
public class AdPushLimitedWindowTests
{
    static readonly PhoneScreen[] Screens = [PhonePartsTests.Phone, new(2400, 1080, 400, Left: 110), new(1280, 720, 267, Left: 60), new(1280, 720, 320)];
    const long Now = 1_700_000_000, Day = 86400;
    static readonly MeratKey Key = new(77, 0);

    sealed class Rig
    {
        public readonly AdPushLimitedDialogController C;
        public readonly AdPushEntityLimitedBundle Offer;
        public readonly ProgressHand Hand;
        public readonly UiModel Model = new(ProgressData.Of.Tables) { HasLocalPlayer = true };
        public readonly List<(MeratKey Key, int? Money)> Bought = [];
        public int Minimized;
        public LimitedOfferView View => C.Native;

        public Rig(bool phone, Action<MeratPremiumProduct> also = null, PhoneScreen? screen = null, double text = 1)
        {
            var product = new MeratProduct
            {
                Kind = 0, Key = Key,
                Premium = new MeratPremiumProduct
                {
                    Id = 77, Type = 3, Name = "A package that is sold for a while", Price = 1500, SalePrice = 990, Currency = 1, Value104 = 3600, LimitCount = 5, BannerTag = 1, ValueF4 = 1,
                    StartDate = Now - Day, EndDate = Now + Day,
                    LimitProducts = { new() { ItemId = Model.Tables.Vip.BenefitItems[0].ItemId, Grade = 1, Quantity = 3 }, new() { ItemId = Model.Tables.Vip.BenefitItems[^1].ItemId, Grade = 1, Quantity = 1 } },
                },
            };
            also?.Invoke(product.Premium);
            Offer = new AdPushEntityLimitedBundle(1, product);
            C = new AdPushLimitedDialogController { ServerTime = static () => Now };
            C.SetOwner(Offer);
            C.BuyClick += (_, key, money) => Bought.Add((key, money));
            C.MinimizeToggled += (_, on) => { if (on) Minimized++; };
            Hand = new ProgressHand(C, Model, phone, () => { var h = new AdPushLimitedWindowHost(C); return (h, h.Window); },
                kit => { var page = new PhoneAdPushLimitedWindow(kit); C.Native = page.View; return (page, new PhoneProgressHost(C, page, () => { if (C.Native == page.View) C.Native = null; })); }, screen, text);
        }

        public void Buy(bool second = false)
        {
            if (Hand.Page != null) Hand.Tap(second ? "buy 2" : "buy"); else Hand.Click(second ? LimitedOfferSpot.Buy2 : LimitedOfferSpot.Buy);
        }
        public bool Lit(bool second = false) => Hand.Page != null ? !Hand.Part(second ? "buy 2" : "buy").Off : Hand.Lit(second ? LimitedOfferSpot.Buy2 : LimitedOfferSpot.Buy, 0);
        public void Shut() { if (Hand.Page != null) Hand.Page.Back(); else Hand.Click(LimitedOfferSpot.Close); Hand.Run(0.5); }
    }

    [GameData]
    [Test]
    public void ItSaysWhatIsSold([Values] bool phone)
    {
        var r = new Rig(phone);
        Assert.That(r.View.Row.Name, Is.EqualTo("A package that is sold for a while"));
        Assert.That(r.View.Row.SalePrice, Does.Contain("990"));
        Assert.That(r.View.Row.Price, Does.Contain("1,500"));
        Assert.That(r.View.Row.TwoPrices, Is.False);
        Assert.That(r.View.GoodsTip(), Is.Not.Null.And.Not.Empty);
        Assert.That(r.View.Title, Is.Not.Empty);
        r.Hand.Run(1);
        Assert.That(r.Lit(), Is.True);
        Assert.That(r.Hand.Errors, Is.Empty);
    }

    [GameData]
    [Test]
    public void APressOnThePriceBuysOnce([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Buy();
        Assert.That(r.Bought, Is.Empty, "a tap that came with the window is not meant for it");
        r.Hand.Run(1);
        r.Buy();
        r.Buy();
        Assert.That(r.Bought, Is.EqualTo(new[] { (Key, (int?)1) }), "a double press is one order");
        r.Hand.Run(1);
        r.Buy();
        Assert.That(r.Bought, Has.Count.EqualTo(2), "the bill was shut: it can be asked again");
        Assert.That(r.Minimized, Is.Zero);
    }

    [GameData]
    [Test]
    public void WhatCostsNothingIsReceivedAndNotBoughtForZero([Values] bool phone)
    {
        var r = new Rig(phone, p => (p.Price, p.SalePrice, p.Currency) = (0, 0, 3));
        Assert.That((r.View.Row.Free, r.View.Row.TwoPrices), Is.EqualTo((true, false)));
        r.Hand.Run(1);
        if (phone) PhoneSays(r.Hand.Part("buy"));
        r.Buy();
        Assert.That(r.Bought, Is.EqualTo(new[] { (Key, (int?)1) }));
    }

    /// <summary>The button of an offer that costs nothing: the client's word for it, with no number and no coin.</summary>
    internal static void PhoneSays(PhonePart button)
    {
        Assert.That(string.Concat(button.Texts.Select(static t => t.Text)), Is.EqualTo(MarketRow.Receive.TrimStart('$')));
        Assert.That(button.Icons, Is.Empty);
    }

    [GameData]
    [Test]
    public void EachOfTwoPricesAsksForItsOwnMoney([Values] bool phone)
    {
        var r = new Rig(phone, p => p.Currency = 3);
        Assert.That(r.View.Row.TwoPrices, Is.True);
        r.Hand.Run(1);
        r.Buy();
        r.Hand.Run(1);
        r.Buy(second: true);
        Assert.That(r.Bought.Select(b => b.Money), Is.EqualTo(new int?[] { r.View.Row.PriceType, r.View.Row.PriceType2 }));
        Assert.That(r.View.Row.PriceType, Is.Not.EqualTo(r.View.Row.PriceType2));
    }

    [GameData]
    [Test]
    public void WhatIsGoneIsNotSold([Values] bool phone, [Values("sold", "limit", "over")] string why)
    {
        var r = new Rig(phone, p =>
        {
            if (why == "sold") p.SoldCount = 5;
            else if (why == "over") p.EndDate = Now - 60;
            else (p.BuyLimit, p.BuyLimitMax, p.BuyCount) = (1, 1, 1);
        });
        r.Hand.Run(1);
        Assert.That(r.View.Row.Gone, Is.True);
        Assert.That(r.View.CanBuy, Is.False);
        if (phone) { Assert.That(r.Hand.Part("buy").Off, Is.True); r.Buy(); }
        else Assert.That(r.Hand.Pc.PlaceOf(new((int)LimitedOfferSpot.Buy, 0)), Is.Null, "the card shows no price button");
        r.View.PickBuy(false);
        Assert.That(r.Bought, Is.Empty);
    }

    /// <summary>With none left or its time over the global movie covers the card, the price still under it; the older one writes in the price's place.</summary>
    [GameData]
    [Test]
    public void TheGlobalWindowCoversTheCardWhenNoneIsLeft([Values] bool phone, [Values("", "sold", "limit", "both", "over")] string why)
    {
        var r = new Rig(phone, p =>
        {
            if (why is "sold" or "both") p.SoldCount = 5;
            if (why is "limit" or "both") (p.BuyLimit, p.BuyLimitMax, p.BuyCount) = (1, 1, 1);
            if (why == "over") p.EndDate = Now - 60;
        });
        bool global = r.Model.Tables.Global;
        Assert.That(r.View.Covered, Is.EqualTo(global && (why is "sold" or "both" or "over")));
        Assert.That(r.View.InsteadOfPrice, Is.EqualTo(why switch
        {
            "" => null,
            "limit" or "both" when global => AdPushLimitedWindow.NotAgain,
            _ when global => null,
            "over" => AdPushLimitedWindow.Expired,
            _ => AdPushLimitedWindow.SoldOut,
        }));
        Assert.That(r.Hand.Errors, Is.Empty);
    }

    [GameData]
    [Test]
    public void ClosingItLeavesItsBadge([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Hand.Run(1);
        r.Shut();
        Assert.That(r.Minimized, Is.EqualTo(1));
        Assert.That(r.Offer.Minimized, Is.True);
        Assert.That(r.Bought, Is.Empty);
    }

    [GameData]
    [Test]
    public void EscapeLeavesItsBadge()
    {
        var r = new Rig(false);
        r.Hand.Run(1);
        r.C.EscapeKey();
        r.Hand.Run(0.5);
        Assert.That(r.Bought, Is.Empty);
        Assert.That((r.Minimized, r.Offer.Minimized), Is.EqualTo((1, true)));
    }

    [GameData]
    [Test]
    public void ItIsWholeOnEveryPhone([Values(0, 1, 2, 3)] int screen, [Values(1, 1.5)] double text)
    {
        foreach (byte money in new byte[] { 1, 3 })
        {
            var r = new Rig(true, p => { p.Currency = money; (p.Price, p.SalePrice) = (12_345_678, 9_999_999); }, Screens[screen], text);
            r.Hand.Run(1);
            r.Hand.PartsFit("offer in money " + money);
            Assert.That(r.Hand.Errors, Is.Empty);
        }
    }

    [GameData]
    [Test]
    public void ItStaysWholeOnEveryStage()
    {
        var r = new Rig(false);
        r.Hand.Run(1);
        r.Hand.StaysWhole(r.View.Above, () => r.View.Fit, LimitedOfferSpot.Buy);
    }

    [GameData]
    [Test]
    public void ItGoesOverToThePhoneAndBack([Values] bool phone)
    {
        var r = new Rig(phone);
        r.Hand.Run(1);
        r.Buy();
        r.Hand.Switch(!phone, null);
        Assert.That(r.View.Row.Name, Is.EqualTo("A package that is sold for a while"));
        r.Buy();
        Assert.That(r.Bought, Has.Count.EqualTo(1), "the new form was not seen yet");
        r.Hand.Run(1);
        r.Buy();
        Assert.That(r.Bought, Has.Count.EqualTo(2));
        Assert.That(r.Minimized, Is.Zero);
    }

    [GameData]
    [Test]
    public void APadReachesEveryPlaceAndRestingCostsNothing([Values] bool phone)
    {
        var r = new Rig(phone, p => p.Currency = 3);
        r.Hand.Run(1);
        if (!phone) r.Hand.PadReachesAll();
        r.Hand.RestsForNothing();
    }
}
