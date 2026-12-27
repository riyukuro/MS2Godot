using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>The cash shop drawn by the engine, on the stage of the dialogs. What it reports reaches <see cref="CashShopDialogController"/> as
/// the movie's callbacks do.</summary>
public sealed class CashShopWindowHost : PlacedWindowHost
{
    public readonly CashShopWindow Window;
    readonly CashShopDialogController controller;

    public CashShopWindowHost(CashShopDialogController controller) : this(controller, new CashShopWindow(new CashShopView())) { }

    CashShopWindowHost(CashShopDialogController controller, CashShopWindow window) : base(controller.Movie, window)
    {
        (Window, this.controller) = (window, controller);
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
    }

    protected override bool Fits => true;

    protected override void ShowTooltip(in Place at)
    {
        if (TipOf(at) is { } tip) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }

    public IDictionary<string, object> TipOf(in Place at) => (CashSpot)at.Part switch
    {
        CashSpot.Slot => Window.View.Held(at.Index) is { } slot ? controller.GetSlotTooltip(slot.Name) : null,
        CashSpot.Product or CashSpot.Buy or CashSpot.Line => Window.RowOf(at.Index) is { } r ? controller.GetTooltip([r.Number]) : null,
        _ => null,
    };

    protected override void PadPress(in PadPart place, PadMenu menu)
    {
        if ((CashSpot)place.Kind == CashSpot.Slot) Window.Use(place.Index);
        else base.PadPress(place, menu);
    }
}
