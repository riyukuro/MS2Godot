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
        0 or 1 => "over salon " + r.Next(3),
        2 => Pick(r, "over close 0", "out"),
        3 => "press salon " + r.Next(3),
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
                Rows = Enumerable.Range(0, kind == 0 ? 3 : 1).Select(i => ("Red hair " + i, "400")).ToList(),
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
        0 or 1 => "over " + Pick(r, "any coupon 0", "ok 0", "cancel 0"),
        2 => "click any coupon 0",
        3 => Pick(r, "press ok 0", "press cancel 0", "release"),
        4 => "out",
        _ => Pick(r, "reopen", "server sale 900", "server sale 1200"),
    };
}
