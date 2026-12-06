using System.Linq;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>The scripted live run's view of the beauty shop (MS2_LIVE_COMBAT_STEP beautyshop:): what is open and the dialog's own callbacks, as the movie raises them.</summary>
public partial class HudScene
{
    public bool BeautyShopScripted => beautyFlow.IsOpen;
    public bool BeautyBillScripted => BillOpen;

    /// <summary>One line: page, item count, whether the page is built, the fee line and the item ids listed.</summary>
    public string BeautyShopLine()
    {
        if (beautyFlow.Current is not { } c) return "closed";
        return $"open kind {c.ShopKind} page {c.Page} loaded {c.Loaded} items {c.Items.Count} [{string.Join(",", c.Items.Take(8).Select(i => i.ItemId))}] bill {BillOpen} inputOff {c.InputOff}";
    }

    public int BeautyShopItemId(int index) => beautyFlow.Current is { } c && index >= 0 && index < c.Items.Count ? c.Items[index].ItemId : 0;

    /// <summary>A callback the movie raises (onchangeitem, onclicksave, onclickclose); false when no shop is open or the shop refused it.</summary>
    public bool BeautyShopCallback(string name, params object[] args) => beautyFlow.Current is { } c && c.OnCallback(name, args);

    /// <summary>The open bill's OnSubmit (result, check box) as the movie raises it: result 0 buys, any other answers the bill without a purchase; false when no bill is open.</summary>
    public bool BeautyBillSubmit(int result) => BillOpen && billDialog.OnCallback("OnSubmit", new object[] { result, false });

    /// <summary>The camera edit dialog (0x4ef2) as the live run sees it: open, m_bEnable, the drag, the last turn and the own player's facing.</summary>
    public string CameraEditLine() => cameraEdit == null ? "none"
        : $"open {!cameraEdit.IsClosed} enable {cameraEdit.Enable} dragging {cameraEdit.Dragging} lastTurn {cameraEdit.LastTurn:0.#} facing {OwnPlayer()?.FacingRotZ:0.#}";

    public bool CameraEditOpenScripted => cameraEdit?.IsClosed == false;
    public float? OwnFacingScripted => OwnPlayer()?.FacingRotZ;
}
