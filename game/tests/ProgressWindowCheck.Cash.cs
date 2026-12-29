using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>The Korean cash shop with products and a storage of the check's own.</summary>
sealed class CashCase : ProgressCase
{
    public override string MovieField => "cashShopMovie";
    public override string ControllerField => "cashShop";
    public override Type Page => typeof(PhoneCashShopWindow);
    /// <summary>The storage has all its thirty cells here; the movie leaves the empty ones out.</summary>
    public override Rect2? Unlike => new Rect2((float)CashShopWindow.StorageX, (float)CashShopWindow.StorageY, (float)(CashShopWindow.SlotX * CashShopWindow.SlotColumns), (float)(CashShopWindow.SlotY * CashShopWindow.SlotRows));
    /// <summary>The button for more cash is grey on Korean data, as in the movie of the last Korean version, which sold no more. An earlier version's
    /// movie has it lit, so only there it is left out: on the global data both are lit and are compared.</summary>
    public override IEnumerable<Rect2> OwnParts => D.GlobalData ? []
        : [new((float)CashShopWindow.ChargeX, (float)CashShopWindow.ChargeY, (float)CashShopWindow.ChargeWidth, (float)CashShopWindow.ChargeHeight)];
    /// <summary>Its place is rounded to the other pixel, and its texts have the lines the movie cuts off: looked at beside each other.</summary>
    public override (double Far, int NearMost) Likeness => (50, 80);
    CashShopDialogController C => (CashShopDialogController)D.Controller;
    CashShopView View => C.Native;
    readonly List<int> things = new();
    int bills, asked;

    public override void Prepare()
    {
        var tables = D.Field<UiModel>("hudModel").Tables;
        if (things.Count == 0)
            things.AddRange(tables.ItemNameIds().Order().Where(i => i >= 11300000 && tables.Items.Get(i) is { IsEquipItem: true, IconPath.Length: > 0 }).Take(12));
    }

    static CashProductData Data(int item, int slot, int page, long price, byte tag = 0, bool gone = false, byte gift = 1) =>
        new(1000 + 10 * page + slot, "", item, 1, price, price, tag, 1, 1, slot, page, gift, 0, 0, 0, 0, (byte)(gone ? 3 : 0), 1, gone ? 1 : 0);
    static CashPacket Packet(CashPacketKind kind, IReadOnlyList<CashSaleProduct> sale = null, IReadOnlyList<CashInventoryProduct> held = null, int cash = 0, int page = 0) =>
        new(kind, 0, 1, cash, page, false, 0, "", sale ?? [], held ?? [], []);

    void Answer()
    {
        var sale = new List<CashSaleProduct>();
        for (int page = 1; page <= 2; page++)
            for (int i = 0; i < (page == 1 ? 5 : 3); i++)
            {
                long price = i == 2 ? 2000 : 1200;
                int id = 1000 + 10 * page + i;     // the movie's number of a product is its id
                sale.Add(new CashSaleProduct(id, 1200, Data(things[page * 5 - 5 + i], i, page, price, (byte)i, gone: page == 1 && i == 3)));
            }
        C.State.Apply(Packet(CashPacketKind.SaleList, sale));
        C.State.Apply(Packet(CashPacketKind.Balance, cash: 123456));
        C.State.Apply(Packet(CashPacketKind.InventoryPage, held: Enumerable.Range(0, 8).Select(i => new CashInventoryProduct(i, 700 + i, 1, 1, 1, "", "", Data(things[i], i, 1, 100))).ToList(), page: 1));
    }

    public override void Open() { D.Hud.OpenCashShop(); if (C != null) { C.OpenMarketBill = _ => bills++; C.ShowBox = _ => asked++; } }
    // the products, the balance and the first page of the storage
    public override bool AsksWhenMade(object sent) => sent is CashRequest { Mode: 0 or 1 or 5, Arg0: 0 or 1 };
    public override void Listen() { C.Send = D.Sent.Add; Answer(); }

    Task Tab(bool basket) => D.On(CashShopWindow.HomeX + 110, (basket ? CashShopWindow.BasketY : CashShopWindow.HomeY) + 40, true);

    public override async Task Pictures()
    {
        await D.Seconds(0.5);
        await D.Look("home");
        if (D.Page == null)
        {
            // what lies where: a tile, its basket and a slot of the storage under the mouse
            await D.On(16 + 152 + 60, 260 + 60);
            await D.Seconds(0.8);
            await D.Look("tile-tip", aside: false);
            await D.On(952 + 30, 482 + 30);
            await D.Seconds(0.8);
            await D.Look("slot-tip", aside: false);
        }
        foreach (int id in new[] { 1010, 1012, 1020, 1021, 1022 }) if (!C.State.Basket.Contains(id)) C.State.Basket.Add(id);
        C.RefreshBasket();
        if (D.Page != null) View.PickTab(true); else await Tab(true);
        await D.Seconds(0.5);
        await D.Look("basket");
        if (D.Page == null)
        {
            await D.On(16 + 598 + 12, 260 + 22 + 12, true);
            await D.Seconds(0.4);
            await D.Look("basket-all");
        }
        if (D.Page != null) View.PickTab(false); else await Tab(false);
        await D.Seconds(0.3);
        D.Sent.Clear();
    }

    public override async Task Mouse(PlacedWindow window)
    {
        var w = (CashShopWindow)window;
        (bills, asked) = (0, 0);
        await D.Click(CashSpot.Buy, 1);
        D.Check(bills == 1, $"a press on a price opens one bill, not {bills}");
        await D.Click(CashSpot.ToBasket, 2);
        D.Check(asked == 1, $"the basket asks once, not {asked} times");
        D.Nothing("buying asks for nothing before the bill");
        if (w.View.Storage.Count > 0)      // the global version never fills its storage
        {
            // the two presses are some frames apart, which on a large screen without a graphics card is longer than a double click
            var time = w.Now;
            w.Now = static () => 1000;
            await D.Click(CashSpot.Slot, 0, times: 2);
            w.Now = time;
            D.Check(asked == 2, $"a double click asks to take a thing out of the storage: {asked}");
        }
        await D.Click(CashSpot.Basket);
        await D.Seconds(0.3);
        bills = 0;
        if (!w.View.AllTicked) await D.Click(CashSpot.All);
        D.Check(w.View.Ticked == w.View.Basket.Count, $"all rows are ticked: {w.View.Ticked} of {w.View.Basket.Count}");
        await D.Click(CashSpot.BuyTicked);
        D.Check(bills == 1, $"one bill for all, not {bills}");
        int rows = w.View.Basket.Count;
        await D.Click(CashSpot.Remove, 0);
        D.Check(w.View.Basket.Count == rows - 1, "the cross takes a row out");
        await D.Click(CashSpot.Home);
        D.Nothing("the basket asks for nothing");
    }

    public override async Task Fingers(PhoneWindow window)
    {
        var page = (PhoneCashShopWindow)window;
        (bills, asked) = (0, 0);
        await D.Tap(page.Goods, "product 1011");
        D.Check(bills == 0, "a tap on a product buys nothing");
        await D.Look("chosen");
        await D.Tap(page.Side, "buy", 2);
        D.Check(bills >= 1, "its button opens the bill");
        await D.Tap(page.Side, "to basket");
        D.Check(asked == 1, "the basket asks");
        await D.Tap(page.Tabs, "tab storage");
        await D.Look("storage");
        await D.Tap(page.Tabs, "tab basket");
        await D.Look("basket-side");
        D.Nothing("looking asks for nothing");
    }
}
