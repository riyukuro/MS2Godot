using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Shop;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The premium club of a member who has taken nothing today. The server lists what was taken ("lists 1": the first item) and
/// gives what was asked for ("gives 0").</summary>
public sealed class VipBehaviour : PlacedBehaviour
{
    const long Now = 1_700_000_000;
    long end;
    VipDialogController C => Field<VipDialogController>("vipDialog");
    VipState Club => Field<VipState>("offlineVip");
    public override MovieDialog Dialog => Field<MovieDialog>("vipMovie");
    public override IEnumerable<object> Askers => new object[] { C };
    public override ICollection<string> Done => new[] { "VipEndTime", "ServerTime" };
    public override ICollection<string> Ignored => new[] { "Unloaded" };
    protected override Type Spots => typeof(VipSpot);
    int Id(string n) => Tables.Vip.BenefitItems[Math.Min(int.Parse(n), Tables.Vip.BenefitItems.Count - 1)].Id;

    public override void Fresh() { end = Now + 12 * 86400; Club.ApplyClaimedList([]); }
    public override void Open()
    {
        Hud.OpenVip();
        (C.VipEndTime, C.ServerTime) = (() => end, static () => Now);
    }
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    public override IEnumerable<(string, string)> State() { yield return ("taken", string.Join(' ', Club.ClaimedIds.Order())); }

    public override void Server(string what)
    {
        switch (what.Split(' '))
        {
            case ["gives", var n]: Club.ApplyBenefitClaimed(Id(n)); break;
            case ["lists", var n]: Club.ApplyClaimedList(Tables.Vip.BenefitItems.Take(int.Parse(n)).Select(b => b.Id).ToList()); break;
            case ["ends"]: end = 0; break;
            case ["begins"]: end = Now + 3 * 86400; break;
            default: base.Server(what); break;
        }
    }

    public override string[] Script => new[]
    {
        "over effect 0; over card 0; over take 0; over buy 0; over close 0; out; click buy 0; out; reopen",
        "click take 0; out; server gives 0; over take 0; over card 0; out; click card 0; out; reopen",
        "server lists 1; over take 0; out; server ends; out; over any take 0; out; server begins; click buy 0; out",
        "press take 0; out; release; press buy 0; out; release; press close 0; out; release; key Escape",
        "pull title by 60,40; pull title by -900,0; over card 0; click close 0; reopen",
    };

    public override string Wander(Random r) => r.Next(8) switch
    {
        0 or 1 => "over any take " + r.Next(3),
        2 => "over " + Pick(r, "buy 0", "effect 0", "close 0", "card 0"),
        3 => "server lists " + r.Next(4),
        4 => Pick(r, "server ends", "server begins"),
        5 => "click buy 0",
        6 => "out",
        _ => Pick(r, "reopen", "press buy 0", "release"),
    };
}

/// <summary>The premium club's shop, with more goods than a page holds. "server sells": the answer to what was paid for.</summary>
public sealed class VipGoodsBehaviour : PlacedBehaviour
{
    VipTable own;
    int bought;
    VipGoodsShopDialogController C => Field<VipGoodsShopDialogController>("vipGoodsShop");
    VipState Club => Field<VipState>("offlineVip");
    public override MovieDialog Dialog => Field<MovieDialog>("vipGoodsShopMovie");
    public override IEnumerable<object> Askers => new object[] { C };
    public override ICollection<string> Done => new[] { "VipEndTime", "ServerTime", "VipPeriodLimitDays", "FormatPrice", "CanAfford", "WornFor" };
    public override ICollection<string> Ignored => new[] { "Unloaded" };
    protected override Type Spots => typeof(ClubShopSpot);

    public override void Fresh()
    {
        own ??= Tables.Vip;
        ClubGoods.Put(Tables, own, ClubGoods.Many(own));
        ClubGoods.Left(Club, Tables, 9);
        bought = 0;
    }
    public override void Open()
    {
        Hud.OpenVipGoodsShop();
        (C.VipEndTime, C.ServerTime) = (static () => 0, static () => ClubGoods.Now);
        C.RefreshGoodsList();
    }
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    public override IEnumerable<(string, string)> State() { yield return ("goods", C == null ? "" : string.Join(' ', C.VisibleGoods(ClubGoods.Now).Select(g => g.Id))); }

    public override void Server(string what)
    {
        switch (what)
        {
            case "sells": Club.ApplyGoodsPurchased(Tables.Vip.Goods[bought++ % 2].Id); break;
            case "sold out": ClubGoods.Left(Club, Tables, 0); break;
            case "stocks": ClubGoods.Left(Club, Tables, 9); break;
            default: base.Server(what); break;
        }
    }

    public override string[] Script => new[]
    {
        "over effect 0; over item 0; over item 3; over buy 0; over close 0; out; click buy 0; out; server sells; reopen",
        "over prev 0; over next 0; click next 0; out; over first 0; over buy 4; click buy 5; out; click next 0; click next 0; out; click prev 0; click first 0; out",
        "press buy 1; out; release; press next 0; out; release; press close 0; out; release; click next 0; server sold out; out; server stocks; key Escape",
        "over any buy 3; click any buy 3; out; over any track 0; click any buy 2; out; key Enter",
        "pull title by 60,40; pull title by -900,0; over buy 0; click close 0; reopen",
    };

    public override string Wander(Random r) => r.Next(8) switch
    {
        0 or 1 => "over any buy " + r.Next(9),
        2 => "over " + Pick(r, "effect 0", "close 0", "item 0"),
        3 => "click " + Pick(r, "next 0", "prev 0"),
        4 => Pick(r, "server sold out", "server stocks", "server sells"),
        5 => "click any buy " + r.Next(9),
        6 => "out",
        _ => Pick(r, "reopen", "press next 0", "release"),
    };
}

/// <summary>A limited offer. "server sold", "server bought", "server both" and "server over": it is opened with none left, bought as often as one may, both, or with its time over.</summary>
public sealed class LimitedOfferBehaviour : PlacedBehaviour
{
    AdPushEntityLimitedBundle offer;
    AdPushLimitedDialogController C => Hud.NewestLimitedOffer.C;
    public override MovieDialog Dialog => Hud.NewestLimitedOffer.Movie;
    public override IEnumerable<object> Askers => new object[] { C };
    public override ICollection<string> Done => new[] { "ServerTime", "SalePrice", "MinimizeToggled" };       // the last one closes the window
    public override ICollection<string> Ignored => new[] { "Unloaded" };
    protected override Type Spots => typeof(LimitedOfferSpot);

    public override void Fresh() => offer = new(1, LimitedOffers.Of(Tables, 1));
    public override void Open() => LimitedOffers.Open(Hud, offer);
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }
    public override IEnumerable<(string, string)> State() { yield return ("badge", offer.Minimized ? "yes" : "no"); }

    public override void Server(string what)
    {
        if (what is not ("sold" or "bought" or "both" or "over")) { base.Server(what); return; }
        offer = new(1, LimitedOffers.Of(Tables, 1, left: what is "sold" or "both" ? 0 : 5));
        var p = offer.Product.Premium;
        if (what is "bought" or "both") (p.BuyLimit, p.BuyLimitMax, p.BuyCount) = (1, 1, 1);
        if (what == "over") p.EndDate = 1_000_000_001;
        CloseAtOnce();
        Open();
    }

    public override string[] Script => new[]
    {
        "over goods 0; over buy 0; over close 0; out; click buy 0; out; click buy 0; out; reopen",
        "press buy 0; out; release; press close 0; out; release; key Enter; key Escape; reopen",
        "pull title by 60,40; over buy 0; pull title by -900,0; click close 0; reopen",
        "server sold; over goods 0; out; click @446,312; out; click close 0; reopen",
        "server bought; over goods 0; out; click @446,312; out; server both; click @446,312; out; server over; click @446,312; out; reopen",
    };

    public override string Wander(Random r) => r.Next(5) switch
    {
        0 => "over " + Pick(r, "goods 0", "buy 0", "close 0"),
        1 => "click buy 0",
        2 => "out",
        3 => Pick(r, "reopen", "press buy 0", "release"),
        _ => "pull title by " + Pick(r, "40,20", "-60,10"),
    };
}

/// <summary>The offer that slides in. "server late": its time is over.</summary>
public sealed class OfferBehaviour : PlacedBehaviour
{
    uint now;
    SmartRecommendNotifyDialogController C => Field<SmartRecommendNotifyDialogController>("smartRecommendNotify");
    public override MovieDialog Dialog => Field<MovieDialog>("smartRecommendNotifyMovie");
    public override IEnumerable<object> Askers => new object[] { C };
    public override ICollection<string> Done => new[] { "ServerTick", "CloseDelayMs" };
    public override ICollection<string> Ignored => new[] { "Unloaded", "NativePlace" };
    protected override Type Spots => typeof(OfferSpot);
    public override Vector2 Corner => new(0, (float)OfferWindow.Over);

    public override void Fresh() => now = 0;
    public override void Open()
    {
        Hud.OpenSmartRecommendNotifyItem(new SmartRecommendItem(1, Tables.Vip.BenefitItems[0].ItemId, 1, 5, "Potions for a long fight", "Five potions at once", "Look", 0, 100, 0, 1, 0));
        C.ServerTick = () => now;
    }
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    public override void Server(string what)
    {
        if (what == "late") now = uint.MaxValue; else base.Server(what);
    }

    public override string[] Script => new[]
    {
        "over item 0; over buy 0; over next 0; out; click buy 0; out; click buy 0; out; click next 0; reopen",
        "press buy 0; out; release; press next 0; out; release; click next 0; reopen",
        "over buy 0; server late; out; reopen",
    };

    public override string Wander(Random r) => r.Next(6) switch
    {
        0 or 1 => "over " + Pick(r, "item 0", "buy 0", "next 0"),
        2 => "click buy 0",
        3 => Pick(r, "press buy 0", "press next 0", "release"),
        4 => "out",
        _ => "reopen",
    };
}

/// <summary>The bill of an offer, for mesos or ("server item") for another item. "server no" and "server yes" answer what was asked.</summary>
public sealed class SmartBillBehaviour : PlacedBehaviour
{
    SmartRecommendBillingDialogController C => Field<SmartRecommendBillingDialogController>("smartRecommendBilling");
    public override MovieDialog Dialog => Field<MovieDialog>("smartRecommendBillingMovie");
    public override IEnumerable<object> Askers => new object[] { C };
    public override ICollection<string> Done => new[] { "PlayerMesos", "HasRequiredItem" };
    public override ICollection<string> Ignored => new[] { "Unloaded" };
    protected override Type Spots => typeof(SmartBillSpot);
    bool mesos, poor;

    public override void Fresh() => (mesos, poor) = (true, false);
    public override void Open()
    {
        int item = Tables.Vip.BenefitItems[0].ItemId;
        Field<SmartBillAsks>("smartBillAsks").Clear();
        Hud.OpenSmartRecommendBilling(new SmartRecommendItem(1, item, 1, 5, "Potions for a long fight", "Five potions at once", "Look", 0, mesos ? 1000 : 0, mesos ? 0 : item, 1, mesos ? 0 : 3));
        (C.PlayerMesos, C.HasRequiredItem) = (() => poor ? 0 : 5000, (_, _, _) => !poor);
    }
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    public override void Server(string what)
    {
        switch (what)
        {
            case "item": mesos = false; break;
            case "poor": poor = true; break;
            case "no": C?.OnPacket(new Ms2.Net.Packets.SmartRecommendBillingReply(false)); break;
            case "yes": C?.OnPacket(new Ms2.Net.Packets.SmartRecommendBillingReply(true)); break;
            default: base.Server(what); break;
        }
    }

    public override string[] Script => new[]
    {
        "over item 0; over ok 0; over cancel 0; out; click cancel 0; reopen; click ok 0; server no; out; server yes; reopen",
        "press ok 0; out; release; press cancel 0; out; release; key Escape; reopen; key Enter",
        "server poor; click ok 0; out; click ok 0; server item; reopen; over item 0; out; click ok 0; reopen",
        "server item; reopen; click ok 0; out; server no; pull title by 60,40; click cancel 0",
    };

    public override string Wander(Random r) => r.Next(7) switch
    {
        0 or 1 => "over " + Pick(r, "item 0", "any ok 0", "cancel 0"),
        2 => "server no",
        3 => Pick(r, "press cancel 0", "release"),
        4 => "out",
        5 => "click cancel 0",
        _ => "reopen",
    };
}

/// <summary>The list of the three salons, in a town whose player may go at once.</summary>
public sealed class SalonsBehaviour : PlacedBehaviour
{
    BeautyListDialogController C => Field<BeautyListDialogController>("beautyList");
    public override MovieDialog Dialog => Field<MovieDialog>("beautyListMovie");
    public override IEnumerable<object> Askers => new object[] { C };
    public override ICollection<string> Done => new[] { "HasPlayer", "FieldId", "CanMoveFromHere" };
    public override ICollection<string> Ignored => new[] { "Unloaded" };
    protected override Type Spots => typeof(SalonsSpot);
    bool may;

    public override void Fresh() => may = true;
    public override void Open()
    {
        Call("ToggleBeautyList");
        (C.HasPlayer, C.FieldId, C.CanMoveFromHere) = (static () => true, static () => 0, () => may);
    }
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    public override void Server(string what)
    {
        switch (what) { case "holds": may = false; break; case "frees": may = true; break; default: base.Server(what); break; }
    }

    public override string[] Script => new[]
    {
        "over salon 0; over salon 1; over salon 2; over close 0; out; click salon 0; reopen",
        "click salon 1; reopen; click salon 2; reopen; server holds; click salon 0; reopen",
        "press salon 1; out; release; press close 0; out; release; key Escape; reopen",
        "pull title by 60,40; pull title by -900,0; over salon 2; click close 0; reopen",
    };

    public override string Wander(Random r) => r.Next(6) switch
    {
        0 or 1 => "over any salon " + r.Next(3),
        2 => Pick(r, "over any close 0", "out"),
        3 => "press any salon " + r.Next(3),
        4 => Pick(r, "server holds", "server frees"),
        _ => Pick(r, "reopen", "release"),
    };
}

/// <summary>The button that leaves a salon, over a scene in which no dialog is open.</summary>
public sealed class SceneExitBehaviour : PlacedBehaviour
{
    BeautyShopScene Scene => Field<BeautyShopScene>("beautyScene");
    public override MovieDialog Dialog => Field<MovieDialog>("beautySceneMovie");
    public override IEnumerable<object> Askers => new object[] { Scene };
    protected override Type Spots => typeof(SceneExitSpot);
    /// <summary>The movie is as large as the stage.</summary>
    public override Vector2 Corner
    {
        get
        {
            var root = (Ms2.Avm2.Flash.AsDisplayObject)Dialog.Host.Entity;
            return Dialog.Host.Child("m_exit") is Ms2.Avm2.Flash.AsDisplayObject b && Dialog.View.Native == null ? -new Vector2((float)b.x, (float)b.y) : -new Vector2((float)root.x, (float)root.y);
        }
    }

    public override void Fresh() => Ms2Godot.Ui.MovieLayerHost.Layers.EnterSubScene(SubSceneId.BeautyShop);
    public override void Open() => Call("ShowBeautySceneMovie");
    public override void CloseAtOnce() => Call("CloseBeautySceneMovie");

    public override string[] Script => new[] { "over exit 0; out; click exit 0; out; click exit 0; out; reopen", "press exit 0; out; release; over exit 0; press exit 0; release; out" };
    public override string Wander(Random r) => Pick(r, "over exit 0", "out", "click exit 0", "press exit 0", "release", "reopen");
}

/// <summary>The bill of the hair salon, with a coupon in the bag or without one, and the dye workshop's of three items. "sale 900": the
/// shop's price changes while the bill is open.</summary>
public sealed class ServiceBillBehaviour : PlacedBehaviour
{
    BillDialogController C => Field<BillDialogController>("billDialog");
    public override MovieDialog Dialog => Field<MovieDialog>("billMovie");
    public override IEnumerable<object> Askers => new object[] { C, said };
    public override ICollection<string> Done => new[] { "HasPlayer", "PlayerLevel", "ShopSale", "PriceText", "Wallet" };
    public override ICollection<string> Ignored => new[] { "Unloaded", "SumShown" };
    protected override Type Spots => typeof(ServiceBillSpot);
    sealed class Answers { public Action<int, bool> Answer; }
    readonly Answers said = new();
    uint price;
    int kind;
    bool coupon, has;

    public override void Fresh() { (price, kind, coupon, has) = (1200, 1, true, true); }
    public override void Open()
    {
        said.Answer = static (_, _) => { };
        Call("OpenServiceBill", new BillDialogController
        {
            Data = new BillData
            {
                Answer = (r, c) => said.Answer(r, c), Category = "Hair", ShopKind = kind, FeeType = 1, Price = 1200, CheckText = coupon ? "Use a hair coupon" : "", Checked = has, Warning = coupon ? "It is taken from the bag." : "",
                Rows = Enumerable.Range(0, kind == 0 ? 3 : 1).Select(i => ("- Red hair " + i + "\n", "400")).ToList(),
            },
            HasPlayer = static () => true, PlayerLevel = static () => 50, Wallet = static () => [100, 700, 5000, 0],
            ShopSale = (_, p, _) => price == 1200 ? (p, BeautyShopSales.NoSale) : (price, 1), PriceText = static (_, _, amount, _) => amount.ToString(),
        });
    }
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    public override void Server(string what)
    {
        switch (what.Split(' '))
        {
            case ["sale", var n]: price = uint.Parse(n); C.UpdatePrice(1200); break;
            case ["none"]: has = false; break;
            case ["free"]: coupon = false; break;
            case ["dye"]: (kind, coupon) = (0, false); break;
            default: base.Server(what); break;
        }
    }

    public override string[] Script => new[]
    {
        "over coupon 0; over ok 0; over cancel 0; out; click coupon 0; out; click coupon 0; out; click ok 0; reopen",
        "click coupon 0; click ok 0; reopen; click cancel 0; reopen; key Escape; reopen; key Enter",
        "server none; reopen; over coupon 0; click coupon 0; click ok 0",
        "server free; reopen; server sale 900; out; press ok 0; out; release; press cancel 0; out; release; click ok 0",
        "server dye; reopen; over ok 0; out; pull title by 60,40; pull title by -900,0; click cancel 0",
    };

    public override string Wander(Random r) => r.Next(6) switch
    {
        0 or 1 => "over " + Pick(r, "any coupon 0", "any ok 0", "any cancel 0"),
        2 => "click any coupon 0",
        3 => Pick(r, "press any ok 0", "press any cancel 0", "release"),
        4 => "out",
        _ => Pick(r, "reopen", "server sale 900", "server sale 1200"),
    };
}

/// <summary>The salon with a player of the check's own. "server page 2 1": another page and shop. "server choice": the random hair is
/// there, and the old one or the new one is chosen.</summary>
public sealed class SalonBehaviour : PlacedBehaviour
{
    BeautyShopFlow Flow => Field<BeautyShopFlow>("beautyFlow");
    BeautyShopDialogController C => Flow.Current;
    public override MovieDialog Dialog => Field<MovieDialog>("beautyMovie");
    public override IEnumerable<object> Askers => new object[] { C };
    // what is tried on is seen in the worn item; the bill, the box that asks and the packets are only written down
    public override ICollection<string> Done => new[] { "EquipPreview", "EquipKept", "SelectId", "ApplyPalette", "SetColors", "ApplyCapPreview" };
    public override ICollection<string> Ignored => new[] { "Unloaded", "CameraEnable", "Closed", "CloseBill" };
    protected override Type Spots => typeof(BeautySpot);
    SalonGuest guest;
    (int Page, int Kind) now;
    readonly Dictionary<(int, int), (Vector2 Corner, Rect2 Area, Rect2 Film)> places = new();

    // the light of the title and the film run by themselves
    protected override bool Turns(string part) => part is "film" or "head" or "sign";
    protected override IEnumerable<(string Name, int Index, Rect2 Box)> Shown()
    {
        if (Native is not BeautyWindow w) yield break;
        if (w.View.Page != 0)
        {
            var (x, y) = w.PanelAt;
            float left = (float)(w.GuideAt.X - 4), top = (float)y - 20;
            places[now] = (new((float)x, (float)y), new Rect2(left, top, (float)(x + BeautyWindow.PanelWidth) + 6 - left, (float)Math.Min(w.Height - top, Math.Max(w.PanelHeight, BeautyWindow.GuideHeight + 260) + 30)),
                new Rect2((float)(w.GuideAt.X + BeautyWindow.FilmX), (float)(w.GuideAt.Y + BeautyWindow.FilmY), (float)BeautyWindow.FilmWidth, (float)BeautyWindow.FilmHeight));
        }
        foreach (var p in base.Shown()) if (p.Name != "title") yield return p;
        if (!places.TryGetValue(now, out var at)) yield break;
        if (w.HasGuide) yield return ("film", 0, at.Film);
        yield return ("head", 0, new Rect2(at.Corner, (float)BeautyWindow.PanelWidth - 60, 60));
        if (w.View.Special) yield return ("sign", 0, new Rect2(at.Corner + new Vector2((float)BeautyWindow.PartX, (float)BeautyWindow.PartY), 90, 88));
    }
    public override Vector2 Corner => places.TryGetValue(now, out var at) ? at.Corner : default;
    public override Rect2 Area => places.TryGetValue(now, out var at) ? at.Area : new(0, 0, 900, 900);

    public override void Fresh()
    {
        guest ??= new SalonGuest(Field<UiModel>("hudModel"), (name, args) => Call(name, args), Flow, static _ => { });
        guest.Dress();
        now = (1, 1);
    }
    public override void Open() => guest.Enter(now.Page, now.Kind);
    public override void CloseAtOnce() => Flow.Current?.CloseAtOnce();

    public override IEnumerable<(string, string)> State()
    {
        yield return ("worn", string.Join(' ', guest.Live.Me.Equips.Select(e => $"{e.Id}:{e.Color.Primary}:{e.Color.Secondary}:{e.Color.PaletteId}:{string.Join(',', (e.Appearance ?? []).Select(a => a.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)))}")));
        yield return ("edited", C?.Customize?.EditItemId.ToString() ?? "none");
    }

    public override void Server(string what)
    {
        switch (what.Split(' '))
        {
            case ["page", var page, var kind]: now = (int.Parse(page), int.Parse(kind)); break;
            case ["choice"]: var hairs = C.Items.Take(2).Select(i => i.ItemId).ToArray(); C.OpenStyleSelectDialog(hairs[0], hairs[1]); break;
            default: base.Server(what); break;
        }
    }

    public override string[] Script => new[]
    {
        "over look 1; over look 4; out; click look 1; out; click look 1; click look 4; out; click save 0; click reset 0; out; reopen",
        "click look 1; over fee 0; over any slider 0; click any slider 0; out; click basic 0; click swatch 3; out; click swatch 3; click swatch 12; click save 0; out; click reset 0; out",
        "click look 2; click own 0; click table 0; out; click channel 1; click table 0; click shade 0; out; click red 0; type 77; key Enter; out; click green 0; type 300; key Enter; out; key Escape",
        "click down 0; click down 0; click up 0; wheel look 7 1; out; over fee 0; out; press save 0; out; release; press close 0; out; release; click close 0; reopen",
        "server page 1 2; reopen; click look 1; out; click look 3; out; click save 0; click reset 0; out; server page 1 3; reopen; click look 2; out; click basic 0; click swatch 4; out",
        "server page 3 4; reopen; over swatch 4; click swatch 4; out; click swatch 11; out; click save 0; click reset 0; out; server page 4 1; reopen; click basic 0; click swatch 5; out; click reset 0; out",
        "server page 2 1; reopen; click look 1; out; click reset 0; out; click save 0; server choice; out; over choice 0; click choice 0; out; click choice 0; click choice 1; key Escape; out; click take 0; out",
    };

    public override string Wander(Random r) => r.Next(8) switch
    {
        0 or 1 => "click any look " + r.Next(12),
        2 => "over " + Pick(r, "any look 3", "any save 0", "any reset 0", "any fee 0", "any swatch 4"),
        3 => Pick(r, "click any basic 0", "click any own 0"),
        4 => Pick(r, "click any swatch 3", "click any swatch 9", "click any table 0", "click any shade 0", "click any channel 1"),
        5 => Pick(r, "click any reset 0", "click any save 0"),
        6 => "out",
        _ => Pick(r, "reopen", "press any save 0", "release", "click any slider 0"),
    };
}

/// <summary>The wardrobe with a look whose things are partly gone, an empty one and one with things that cannot be worn.</summary>
public sealed class WardrobeBehaviour : PlacedHudBehaviour
{
    protected override string MovieField => "closetMovie";
    protected override string ControllerField => "closet";
    protected override Type Spots => typeof(ClosetSpot);
    ClosetDialogController C => (ClosetDialogController)Controller;
    WardrobeLooks looks;

    public override void Fresh() { base.Fresh(); looks = new WardrobeLooks(Model); }
    protected override void Show()
    {
        Call("ToggleCloset");
        if (C != null) looks.Give(C, C.Send);
    }
    public override IEnumerable<(string, string)> State()
    {
        yield return ("tab", $"{C.Selected} kind {C.Layer}");
        yield return ("looks", string.Join("; ", looks.Store.All.Where(t => t.HasInfo).Select(t => $"{t.Name} {t.Layer} {t.Slots.Count}")));
    }

    public override string[] Script => new[]
    {
        "over tab 0; over tab 1; over add; over help; over layer; over key; over item 0; over item 2; over clear; over put on; over save; over close; over title; out",
        "click tab 1; out; click tab 1; click tab 2; over item 5; over item 9; over item 1; out; click tab 0; out; reopen",
        "click tab 1; click layer; over layer row 0; over layer row 1; click layer row 1; out; click layer; click title; out; click layer; key Escape; out",
        "click tab 1; click put on; out; click tab 1; click save; out",
        "click put on; out; click clear; out; click save; out",
        "right tab 1; over rename; out; click title; out; right tab 2; out; key Escape",
        "right tab 2; click rename; out",
        "click key; key F10; out; click key; key F10; click tab 1; click key; key F10; out",
        "click key; out; click title; out; click key; click tab 1; out; click key; key Escape",
        "click item 0; right item 0; double item 1; out; press put on; out; release; press tab 1; out; release; press clear; out; release",
        "click add; out",
        "pull title by 60,40; pull title by -900,0; click tab 1; click close; reopen; key Escape",
    };
    protected override string[] Habits => new[] { "click tab 0", "click tab 1", "click tab 2", "click layer", "click any layer row 1", "click key", "key F10", "key Escape", "right tab 1", "click put on" };
}
