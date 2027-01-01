using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// UIBillDialog (0x4e7b, movie uibilldialog, uibeautyshopdialog.cpp:2282) opened by item colouring (0), beauty shop (1),
/// style shop (2) and wedding hall reservation (3): OpenDialog shows it, and the shop's sale event refreshes its total
/// (OnGameEventChanged @0x1418c9780).
/// </summary>
public partial class HudScene
{
    BillDialogController billDialog;
    MovieDialog billMovie;
    CanvasLayer billLayer;      // PopupModal (34) over the talk (28): a wedding planner's talk opens the bill through the booking window

    bool BillOpen => billMovie != null && billDialog?.IsClosed == false;

    /// <summary>The sale / price of the open shop (FUN_1418cda70 @0x1418cda70, uibeautyshopdialog.cpp:2438-2470:
    /// shop kind 0 = item colouring, 1 = beauty shop, 2 = style shop, 3 = wedding hall reservation).</summary>
    (uint Price, int Sale)? BeautyBillSale(int shopKind, uint price, int level) =>
        BillDialogController.ResolveShopSale(shopKind, price, level,
            itemColoringFlow.Current, beautyFlow.Current, beautyStyleFlow.Current, WeddingResvOpen ? weddingResv : null);

    void ShowBill(Ms2Godot.Net.LiveSession live, BillData data) => OpenServiceBill(new BillDialogController
    {
        Data = data,
        PlayerLevel = () => live.Me.User?.Level ?? 0,
        HasPlayer = () => live.Me.User != null,
        ShopSale = BeautyBillSale,
        PriceText = (type, item, price, icon) => ColoringShop(live).PriceText(type, item, price, icon),   // FUN_141349f30
    });

    /// <summary>The bill of a controller that knows its prices.</summary>
    void OpenServiceBill(BillDialogController c)
    {
        if (billMovie != null)
        {
            billMovie.Host.Unload();
            billMovie.QueueFree();
            billMovie = null;
        }
        billDialog = c;
        billMovie = NewServiceBillView(c);
        // the bill may have taken another form since, which has another dialog
        c.Unloaded += () =>
        {
            if (billDialog != c || billMovie is not { } m) return;
            m.Host.Unload();
            m.QueueFree();
            billMovie = null;
        };
        if (billLayer == null) AddChild(billLayer = new CanvasLayer { Name = "BillLayer", Layer = UiCanvasOrder.Dialogs });
        billLayer.AddChild(billMovie);
    }
}
