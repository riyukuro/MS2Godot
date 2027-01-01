using System;
using System.Collections.Generic;
using System.Linq;
using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Shop;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The limited offers from the bytes of the market's ad list (mode 0x67, meratmarketman.cpp:2129) on to the cards and the windows, with
/// values no honest server sends: no server at hand sends this list, so nothing but these tests runs it.</summary>
[DataFixture]
public class AdOffersFromPacketsTests
{
    const long Now = 1_800_000_000, Day = 86400;
    const uint Full = AdPushDialogController.AllReadyFlags;

    /// <summary>One offer as it is sent; the fields a test does not name are those of a plain one.</summary>
    sealed record Ad(int Id)
    {
        public string Name = "Pack", Icon = "", Banner = "";
        public long Price = 1000, Sale = 500, Start = Now - Day, End = Now + Day;
        public byte Currency = 1, Limit, Type = 3;
        public int LimitMax, LimitCount = 5, Sold, Bought, Seconds = 3600, Achieve, Rank, BannerTag = 1, Goods = 1, GoodsItem = 20000001, GoodsCount = 1;
        public short MinLevel, MaxLevel;
    }

    /// <summary>CDBPremiumProduct::Read, the order of <see cref="MeratPremiumProduct.ReadBase"/>.</summary>
    static void Base(ByteWriter w, bool gms, Ad a, byte type, int item, int count)
    {
        w.WriteInt(a.Id); w.WriteByte(0); w.WriteUnicodeString(a.Name); w.WriteByte(type);
        w.WriteInt(0); w.WriteInt(0); w.WriteInt(0); w.WriteByte(1); w.WriteByte(0); w.WriteByte(a.Currency);
        w.WriteLong(a.Price); w.WriteLong(a.Sale); w.WriteByte(0); w.WriteLong(a.Start); w.WriteLong(a.End);
        w.WriteInt(0); w.WriteInt(0); w.WriteByte(a.Limit); w.WriteInt(a.LimitMax); w.WriteByte(0);
        w.WriteShort(a.MinLevel); w.WriteShort(a.MaxLevel); w.WriteInt(-1); w.WriteInt(item); w.WriteByte(1);
        w.WriteInt(count); w.WriteInt(0); w.WriteInt(0); w.WriteInt(0); w.WriteInt(a.LimitCount);
        w.WriteByte(0); w.WriteInt(a.BannerTag); w.WriteString(a.Banner); w.WriteString(a.Icon);
        w.WriteBool(false); w.WriteByte(1); w.WriteInt(a.Seconds); w.WriteBool(false); w.WriteInt(a.Achieve); w.WriteInt(a.Rank); w.WriteInt(0); w.WriteByte(0);
        w.WriteBool(false); w.WriteInt(0);
        w.WriteBool(false);
        w.WriteByte(0);
        if (!gms) w.WriteUnicodeString("");
        w.WriteBool(false);
    }

    static byte[] Bytes(bool gms, params Ad[] ads)
    {
        var w = new ByteWriter();
        w.WriteByte(0x67);
        w.WriteByte((byte)ads.Length);
        foreach (var a in ads)
        {
            w.WriteByte(1); w.WriteByte(0); w.WriteInt(a.Id); w.WriteLong(0);
            Base(w, gms, a, a.Type, 0, 1);
            w.WriteInt(a.Bought);
            if (a.Type != 3) continue;
            w.WriteInt(a.Sold);
            w.WriteByte((byte)a.Goods);
            for (int i = 0; i < a.Goods; i++) { w.WriteByte(1); Base(w, gms, a, 0, a.GoodsItem, a.GoodsCount); }
        }
        return w.ToArray();
    }

    /// <summary>The list's whole way: the reader, the held products, the offers, and the last one's window in the form asked for.</summary>
    sealed class Rig
    {
        public readonly bool Gms = DataSets.Dir().Contains("GMS2");
        public readonly UiModel Model = new(ProgressData.Of.Tables) { HasLocalPlayer = true };
        public readonly MeratHeldProducts Held = new();
        public readonly AdPushCoordinator Flow;
        public AdPushDialogController Cards;
        public long Time = Now;
        public readonly List<MeratKey> Bought = [];

        public Rig()
        {
            var buyer = new MeratBuyer { Level = () => 50, ServerTime = () => Time };
            Flow = new AdPushCoordinator { Held = Held, Buyer = buyer, ActiveDialog = () => Cards, EnsureDialog = () => Cards };
            Held.AdProductsArrived += flags => Flow.OnAdProducts(flags);
            Cards = new AdPushDialogController { ServerTime = () => Time, LocalPlayerReady = () => true, CanPush = p => MeratProductRules.IsPushable(p, buyer) };
            NativeAdPushBadges.NewHost(Cards);
            var host = new UiHost(Cards.PartHost.Player, Cards, Model);
            Assert.That(host.Load(), Is.True);
            Cards.Refresh(Full);
        }

        public void Take(byte[] bytes)
        {
            Held.RequestAds(1);
            var r = new ByteReader(bytes);
            var list = MeretMarketBrowse.Read(r, Gms ? ProtocolProfile.Gms2 : ProtocolProfile.Kms2525);
            Assert.That(r.Available, Is.Zero, "the list is read to its end");
            Held.Apply(list);
        }

        public void Take(params Ad[] ads) => Take(Bytes(Gms, ads));

        public (AdPushLimitedDialogController C, ProgressHand Hand) Window(AdPushEntityLimitedBundle of, bool phone, double text = 1)
        {
            var c = new AdPushLimitedDialogController { ServerTime = () => Time };
            c.SetOwner(of);
            c.BuyClick += (_, key, _) => Bought.Add(key);
            var hand = new ProgressHand(c, Model, phone, () => { var h = new AdPushLimitedWindowHost(c); return (h, h.Window); },
                kit => { var page = new PhoneAdPushLimitedWindow(kit); c.Native = page.View; return (page, new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; })); },
                null, text);
            return (c, hand);
        }
    }

    static readonly string Long = string.Join(" ", Enumerable.Repeat("An endless name of a package", 40));

    static IEnumerable<TestCaseData> Odd()
    {
        TestCaseData C(string name, Ad ad) => new TestCaseData(ad).SetArgDisplayNames(name);
        yield return C("highest prices", new Ad(1) { Price = long.MaxValue, Sale = long.MaxValue - 1 });
        yield return C("below nothing", new Ad(1) { Price = long.MinValue, Sale = -1 });
        yield return C("sale above the price", new Ad(1) { Price = 1, Sale = 9_999_999 });
        yield return C("free", new Ad(1) { Sale = 0 });
        yield return C("no name", new Ad(1) { Name = "" });
        yield return C("endless name", new Ad(1) { Name = Long });
        yield return C("one endless word", new Ad(1) { Name = new string('W', 2000) });
        yield return C("marks in the name", new Ad(1) { Name = "<font size='90'>&amp;<b>{0}%s$s_nothing\n\n\t</font" });
        yield return C("unknown money", new Ad(1) { Currency = 255 });
        yield return C("no goods", new Ad(1) { Goods = 0 });
        yield return C("unknown goods", new Ad(1) { GoodsItem = -1, GoodsCount = int.MinValue });
        yield return C("255 goods", new Ad(1) { Goods = 255, GoodsCount = int.MaxValue });
        yield return C("unknown picture", new Ad(1) { Banner = "../../x", Icon = "./nothing/../nothing.png", BannerTag = int.MaxValue });
        yield return C("no end", new Ad(1) { Seconds = 0, End = long.MaxValue, Start = 0 });
        yield return C("longest time", new Ad(1) { Seconds = int.MaxValue });
        yield return C("time below nothing", new Ad(1) { Seconds = int.MinValue });
        yield return C("most pieces", new Ad(1) { LimitCount = int.MaxValue, Sold = int.MinValue });
    }

    [GameData]
    [TestCaseSource(nameof(Odd))]
    public void AnOddOfferIsShownWholeAndBuysOnlyItself(object odd)
    {
        foreach (bool phone in new[] { false, true })
        {
            var r = new Rig();
            r.Take((Ad)odd);
            Assert.That(r.Cards.Entities, Has.Count.EqualTo(1));
            var of = r.Cards.Entities.Values.Single();
            of.SetMinimized(true);
            r.Cards.Tick(5000);
            Assert.That(r.Cards.Native.Shown, Has.Count.EqualTo(1));
            Assert.DoesNotThrow(() => r.Cards.GetTooltip([(double)of.Id]));
            var (c, hand) = r.Window(of, phone);
            hand.Run(1);
            if (phone) hand.PartsFit("the offer"); else hand.StaysWhole(c.Native.Above, () => c.Native.Fit, LimitedOfferSpot.Close);
            Assert.DoesNotThrow(() => c.Native.GoodsTip());
            hand.Run(1);
            c.Native.PickBuy(false);
            c.Native.PickBuy(false);
            Assert.That(r.Bought, Is.EqualTo(c.Native.CanBuy ? new[] { new MeratKey(1, 0) } : []));
            Assert.That(hand.Errors, Is.Empty);
        }
    }

    /// <summary>A list that is cut anywhere is refused as a whole by its reader: what was held before stays.</summary>
    [GameData]
    [Test]
    public void ACutListChangesNothing()
    {
        var r = new Rig();
        r.Take(new Ad(7));
        var whole = Bytes(r.Gms, new Ad(8), new Ad(9) { Goods = 2 });
        for (int n = 1; n < whole.Length; n++)
        {
            var cut = whole[..n];
            Assert.That(() => MeretMarketBrowse.Read(new ByteReader(cut), r.Gms ? ProtocolProfile.Gms2 : ProtocolProfile.Kms2525), Throws.Exception, n + " bytes");
        }
        Assert.That(r.Held.AdProducts.Select(p => p.Premium.Id), Is.EqualTo(new[] { 7 }));
        Assert.That(r.Cards.Entities, Has.Count.EqualTo(1));
    }

    /// <summary>As many as the list can carry, the same one twice and the list sent again: each offer has one card.</summary>
    [GameData]
    [Test]
    public void EveryOfferHasOneCard()
    {
        var r = new Rig();
        var many = Enumerable.Range(1, 254).Select(i => new Ad(i) { Sale = i % 3 == 0 ? 0 : 500 }).Append(new Ad(1)).ToArray();
        r.Take(many);
        r.Take(many);
        Assert.That(r.Cards.Entities.Values.Select(e => e.Product.Premium.Id), Is.EquivalentTo(Enumerable.Range(1, 254)));
        foreach (var e in r.Cards.Entities.Values.ToArray()) e.SetMinimized(true);
        r.Cards.LayoutAndClear(1920, 1080);
        Assert.That(r.Cards.Native.Shown, Has.Count.EqualTo(254));
        Assert.That(r.Cards.Native.Root.LocalToGlobal(-r.Cards.Native.Row, 0).Item1, Is.GreaterThanOrEqualTo(0), "the first card is on the screen");
    }

    /// <summary>What is sold out, over, not begun or for another level is no offer; neither is a product that is not limited.</summary>
    [GameData]
    [Test]
    public void WhatCannotBeBoughtIsNoOffer()
    {
        var r = new Rig();
        r.Take(new Ad(1) { Sold = 5 }, new Ad(2) { Sold = int.MaxValue }, new Ad(3) { End = Now - 1 }, new Ad(4) { Start = Now + 1 }, new Ad(5) { MinLevel = 51 },
            new Ad(6) { MaxLevel = 49 }, new Ad(7) { Limit = 1, LimitMax = 1, Bought = 1 }, new Ad(8) { Achieve = 1, Rank = 1 }, new Ad(9) { Type = 0 }, new Ad(10));
        Assert.That(r.Cards.Entities.Values.Select(e => e.Product.Premium.Id), Is.EqualTo(new[] { 10 }));
    }

    /// <summary>Its time runs out: the card goes at the second after 0:00:00, also under the mouse, and its window with it.</summary>
    [GameData]
    [Test]
    public void AnOfferEndsWithItsTime()
    {
        var r = new Rig();
        r.Take(new Ad(1) { Seconds = 2 }, new Ad(2) { Seconds = 400 * 3600 });
        var gone = new List<int>();
        r.Cards.BundleRemoved += e => gone.Add(e.Product.Premium.Id);
        foreach (var e in r.Cards.Entities.Values.ToArray()) e.SetMinimized(true);
        Assert.That(r.Cards.Native.Shown.Select(b => b.Time), Is.EqualTo(new[] { "00:00:02", "400:00:00" }));
        r.Time += 2;
        r.Cards.Tick(5000);
        Assert.That(r.Cards.Native.Shown[0].Time, Is.EqualTo("00:00:00"));
        r.Time++;
        r.Cards.Tick(6000);
        Assert.That(gone, Is.EqualTo(new[] { 1 }));
        Assert.That(r.Cards.Native.Shown.Select(b => b.Time), Is.EqualTo(new[] { "399:59:57" }));
        r.Time += 1000 * 3600;
        r.Cards.Tick(7000);
        Assert.That(r.Cards.Native.Shown, Is.Empty);
    }
}
