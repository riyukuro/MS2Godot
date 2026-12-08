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

    bool BillOpen => billMovie != null && billDialog?.IsClosed == false;

    /// <summary>The sale / price of the open shop (FUN_1418cda70 @0x1418cda70, uibeautyshopdialog.cpp:2438-2470:
    /// shop kind 0 = item colouring, 1 = beauty shop, 2 = style shop, 3 = wedding hall reservation).</summary>
    (uint Price, int Sale)? BeautyBillSale(int shopKind, uint price, int level) =>
        BillDialogController.ResolveShopSale(shopKind, price, level,
            itemColoringFlow.Current, beautyFlow.Current, beautyStyleFlow.Current, WeddingResvOpen ? weddingResv : null);

    void ShowBill(Ms2Godot.Net.LiveSession live, BillData data)
    {
        if (billMovie != null)
        {
            billMovie.Host.Unload();
            billMovie.QueueFree();
            billMovie = null;
        }
        var c = billDialog = new BillDialogController
        {
            Data = data,
            PlayerLevel = () => live.Me.User?.Level ?? 0,
            HasPlayer = () => live.Me.User != null,
            ShopSale = BeautyBillSale,
            PriceText = (type, item, price, icon) => ColoringShop(live).PriceText(type, item, price, icon),   // FUN_141349f30
        };
        var m = billMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        // AS3 Modal.popUp -> PopUpManager.showModal moves UIBillDialog to DEPTH_LAYER_POPUPMODAL (34),
        // keeping it visible while SubSceneId.BeautyShop hides CommonDepth.Dialog (25).
        m.DepthLayer = Ms2.Ui.CommonDepth.PopupModal;
        c.Unloaded += () =>
        {
            m.Host.Unload();
            m.QueueFree();
            if (billMovie == m) billMovie = null;
        };
        uiRoot.AddChild(m);
    }
}
