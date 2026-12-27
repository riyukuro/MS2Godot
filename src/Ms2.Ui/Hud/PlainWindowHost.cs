using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>A <see cref="PlainWindow{TModel}"/> over its controller: its item slots by their names, and the tooltips the controller makes.</summary>
public abstract class PlainWindowHost<TWindow, TModel> : PlacedWindowHost where TWindow : PlainWindow<TModel> where TModel : PlainModel, new()
{
    public readonly TWindow Window;
    protected readonly PlainController<TModel> Controller;

    protected PlainWindowHost(PlainController<TModel> controller, TWindow window) : base(controller.Movie, window)
    {
        (Controller, Window) = (controller, window);
        // without the window the controller is as after its movie's unload
        Join(window.Model, () => { if (controller.Native == window.Model) controller.Native = null; });
        controller.Native = window.Model;
    }

    /// <summary>The members of the item slot behind a binding, for the drawing; false = no item.</summary>
    public bool Members(string binding, List<(string Name, object Value)> members) => Controller.SlotMembers(binding, members);

    protected override bool Fits => true;
    protected override string SlotAt(double x, double y) => Window.SlotOf(Window.HitTest(x, y));
    protected override string PadItemSlot(in PadPart place) => Window.SlotOf(new(place.Kind, place.Index));

    // ---- the tooltips

    /// <summary>A tooltip of the controller's own making for a part; null for none.</summary>
    protected virtual IDictionary<string, object> TipDataOf(PlaceHit hit) => null;
    /// <summary>The words a part's tooltip says; null for none.</summary>
    protected virtual string TipOf(PlaceHit hit) => null;
    /// <summary>How far to the right of its part a tooltip counts it.</summary>
    protected virtual double TipShift(PlaceHit hit) => 0;

    protected override void ShowTooltip(in Place at)
    {
        var hit = at.Hit;
        if ((Window.SlotOf(hit) is { } slot ? Controller.GetSlotTooltip(slot) : TipDataOf(hit)) is { Count: > 0 } tip)
            Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
        else if (TipOf(hit) is { Length: > 0 } words) TextTooltip(words, at.X + TipShift(hit), at.Y, at.Width, at.Height, 1);
    }
}
