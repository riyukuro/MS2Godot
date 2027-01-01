using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using Ms2.Ui.Shop;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>The bill of a purchase, of packs, of several goods at once, of a gift and of what goes in the basket.</summary>
sealed class BillCase : ProgressCase
{
    public override string MovieField => "marketBillMovie";
    public override string ControllerField => "marketBill";
    public override Type Page => typeof(PhoneMarketBillWindow);
    /// <summary>The movie stands half a pixel lower, so every line and edge of it is a little off: looked at beside each other.</summary>
    public override (double Far, int NearMost) Likeness => (43, 45);
    public override bool OwnMiddle => true;
    /// <summary>The prices of the second pack, the old one and the new one, and what it is cheaper by.</summary>
    public override IEnumerable<Rect2> SameHeight(string step) => step is "packs" or "many-packs" ? [new(299, 209, 51, 31), new(354, 209, 49, 31), new(168, 212, 96, 24)] : [];
    MarketBillDialogController C => (MarketBillDialogController)D.Controller;
    MarketBillView View => C.Native;
    readonly List<int> things = new();
    UiModel model;
    int bought, given;
    (string Name, string Message) gift;
    Func<MarketBillParam> next;

    public override void Prepare()
    {
        model = D.Field<UiModel>("hudModel");
        var tables = model.Tables;
        if (things.Count == 0) things.AddRange(tables.ItemNameIds().Order().Where(i => tables.Items.Get(i) is { SlotMax: > 1, IconPath.Length: > 0 }).Take(12));
        next = () => Bill(1, 1, true);
    }

    /// <summary>A bill of so many rows; <paramref name="packs"/>: the choices of each.</summary>
    MarketBillParam Bill(int rows, int type, bool canGift, int packs = 0)
    {
        var p = new MarketBillParam
        {
            Type = type, DialogId = 0x4ec1, Gift = canGift,
            Buy = (_, _) => bought++, GiftBuy = (_, _, name, message) => { given++; gift = (name, message); }, Tooltip = (_, _) => ItemTooltip.ById(model, 0x20, things[0], 1),
        };
        for (int i = 0; i < rows; i++)
        {
            var icon = new List<(string, object)>();
            ItemSlot.BuildById(icon, things[i], 1, 0, model);
            long price = i == 1 ? 123456789 : 150 * (i + 1);
            var r = new MarketBillRow { ItemId = things[i], Name = model.Tables.ItemName(things[i]), Icon = icon, Price = price, PayType = i == 2 ? 9 : 3, SerialId = 100 + i, EnableGift = i != 1 || rows == 1 };
            for (int k = 0; k < packs; k++)
                r.Options.Add(new MarketBillOption(200 + 10 * i + k, 10 * (k + 1) + " pcs", k == 0 ? "" : "10% off", price * (k == 0 ? 10 : 9 * (k + 1)), price * 10 * (k + 1), "", 0));
            if (packs > 0) (r.Option, r.Price, r.SelectedOption) = (r.Options[0].Id, r.Options[0].SalePrice, r.Options[0].Label);
            p.Rows.Add(r);
        }
        return p;
    }

    MessageBoxData box;
    public override void Open() { D.Call("OpenMarketBill", next()); if (C != null) C.ShowBox = b => box = b; }
    /// <summary>A gift asks once more before it goes.</summary>
    void Agree(string name)
    {
        D.Check(given == 0 && box != null && box.Msg.Contains(name), $"the gift asks first: {given}, {box?.Msg}");
        if (box != null) { box.Callback(0, box); box.Callback(0, box); }
    }

    async Task Now(Func<MarketBillParam> bill, double wait = 1.2)
    {
        next = bill;
        D.Controller?.CloseAtOnce();
        await D.Frames(3);
        Open();
        await D.Seconds(wait);
        D.StandAsTheMovie(Settings.OriginalInventory, ++opening);
    }
    int opening;
    void Gift() { if (View != null) View.PickGift(); else C.Host.Invoke(C.Host.Entity, "goGiftMode"); }

    public override async Task Pictures()
    {
        opening = 0;
        await D.Look("one");
        Gift();
        await D.Seconds(0.5);
        await D.Look("gift");
        await Now(() => Bill(1, 1, true, 3));
        await D.Look("packs");
        await Now(() => Bill(1, 3, false, 7));
        await D.Look("many-packs");
        await Now(() => Bill(3, 1, true, 2));
        await D.Look("three");
        Gift();
        await D.Seconds(0.5);
        await D.Look("three-gift");
        await Now(() => Bill(8, 3, false));
        await D.Look("eight");
        await Now(() => Bill(1, 4, false));
        await D.Look("basket");
        await Now(() => Bill(1, 1, true));
    }

    public override async Task Mouse(PlacedWindow window)
    {
        // a hand that presses twice buys once: the bill is gone with the first press
        await D.Click(BillSpot.Buy, 0, times: 3);
        D.Check(bought == 1, $"three presses buy once, not {bought} times");
        await D.Seconds(0.6);
        await Now(() => Bill(1, 1, true, 3));
        await D.Click(BillSpot.Option, 1);
        D.Check(C.Param.Rows[0].Option == 201, $"the second pack is picked: {C.Param.Rows[0].Option}");
        await Now(() => Bill(3, 1, true, 2));
        var w = (MarketBillWindow)D.Window;
        await D.Click(BillSpot.Pack, 0);
        await D.Look("pack-list");
        await D.Click(BillSpot.PackRow, 1);
        D.Check(C.Param.Rows[0].Option == 201, $"the list picks a pack: {C.Param.Rows[0].Option}");
        await D.Press(Key.Escape);
        await D.Seconds(0.6);
        D.Check(!D.IsOpen && bought == 1, "Esc closes the bill and buys nothing");
        await Now(() => Bill(1, 1, true));
        // the next price is pressed while a bill is still open, under the market it may be out of sight
        next = () => Bill(3, 3, false);
        Open();
        await D.Seconds(1.2);
        D.Check(D.IsOpen && C.Param.Rows.Count == 3 && View.Rows.Count == 3 && bought == 1, $"the next bill takes the place of an open one: {View?.Rows.Count} rows, {bought} bought");
        await Now(() => Bill(1, 1, true));
        w = (MarketBillWindow)D.Window;
        await D.Click(BillSpot.Gift);
        await D.Seconds(0.3);
        await D.Click(BillSpot.Name);
        await D.Type("someone");
        await D.Click(BillSpot.Message);
        await D.Type("for you");
        await D.Look("written");
        await D.Click(BillSpot.Give, 0, times: 2);
        Agree("someone");
        D.Check(given == 1 && gift == ("someone", "for you"), $"the gift goes once: {given}, {gift}");
        await D.Seconds(0.6);
        await Now(() => Bill(1, 1, true));
    }

    public override async Task Fingers(PhoneWindow window)
    {
        var page = (PhoneMarketBillWindow)window;
        await D.Tap(page.Side, "buy", 3);
        D.Check(bought == 1, $"three taps buy once, not {bought} times");
        D.Hud.CloseWorldMapLive();             // the taps after the bill closed fall on the menu below
        await D.Seconds(0.5);
        await Now(() => Bill(3, 1, true, 2));
        page = (PhoneMarketBillWindow)D.Page;
        await D.Tap(page.Goods, "pack 0");
        await D.Look("pack-menu");
        await D.Tap(page.Popup, "pack option 1");
        D.Check(C.Param.Rows[0].Option == 201, $"the list picks a pack: {C.Param.Rows[0].Option}");
        await Now(() => Bill(1, 1, true));
        page = (PhoneMarketBillWindow)D.Page;
        await D.Tap(page.Side, "gift");
        await D.Tap(page.Side, "name");
        await D.Type("someone");
        await D.Look("name-written");
        await D.Tap(page.Bar, "give");         // a second tap would fall on the map in the corner below
        Agree("someone");
        D.Check(given == 1 && gift.Name == "someone", $"the gift goes once: {given}, {gift}");
        await D.Seconds(0.5);
        await Now(() => Bill(1, 1, true));
    }
}
