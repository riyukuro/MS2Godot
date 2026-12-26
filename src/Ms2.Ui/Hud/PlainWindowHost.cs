using Ms2.Formats.Options;
using Ms2.Ui.Pad;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>A <see cref="PlainWindow"/> drawn by the engine (<see cref="NativeWindowHost"/>) over its controller: opening and closing it,
/// dragging it, its item slots with their tooltips, a finger on it and the pad's focus in it.</summary>
public abstract class PlainWindowHost<TWindow, TModel> : NativeWindowHost where TWindow : PlainWindow<TModel> where TModel : PlainModel, new()
{
    public readonly TWindow Window;
    protected readonly PlainController<TModel> Controller;

    protected PlainWindowHost(PlainController<TModel> controller, TWindow window)
        : base(controller.Movie, window, GuildWindowHost.StageWidth, GuildWindowHost.StageHeight)
    {
        (Controller, Window) = (controller, window);
        window.Model.Opening = Build;
        window.Model.Fitted = TakeFit;
        PlainWindow plain = window;
        plain.CloseAsked = () => Send("onCloseDialog");
        plain.WindowDrag = StartWindowDrag;
        plain.WindowDrop = StopWindowDrag;
        plain.Hovered = OnHover;
        foreach (var s in new[] { window.Scroll, window.Second })
            if (s != null) s.ScrollSpeed = () => controller.Host?.Model.EffectiveUiScrollSpeed ?? UiScrollOptions.DefaultStep;
        controller.Native = window.Model;
    }

    /// <summary>The members of the item slot behind a binding, for the drawing; false = no item.</summary>
    public bool Members(string binding, List<(string Name, object Value)> members) => Controller.SlotMembers(binding, members);

    /// <summary>Without the window the controller is as after its movie's unload.</summary>
    public override void Release()
    {
        if (Controller.Native == Window.Model) Controller.Native = null;
    }

    protected override (double Width, double Height, double BarWidth, double BarHeight) Sizes =>
        (Window.Extent.Width, Window.Extent.Height, Window.BarExtent.Width, Window.BarExtent.Height);
    void TakeFit() { if (Entity != null) Entity.scaleX = Entity.scaleY = Window.Model.Fit; }
    protected override void Built(Ms2.Avm2.Flash.AsMovieClip entity) => TakeFit();
    // what the window is dragged, kept on the stage and put beside others by
    protected override (double Width, double Height)? OuterSize => (Window.Extent.Width * Window.Model.Fit, Window.Extent.Height * Window.Model.Fit);
    protected override double PartScale => Window.Model.Fit;
    protected override bool BarAt(double x, double y) => Window.HitTest(x, y).Part == PlainWindow.Bar;
    protected override string SlotAt(double x, double y) => Window.SlotOf(Window.HitTest(x, y));

    /// <summary>A part that pays or asks the server for something: a finger has to hit it itself.</summary>
    protected virtual bool Risky(PlainHit hit) => false;

    protected override WindowLook? Finds(double x, double y)
    {
        double row = Window.WheelRow(x, y);
        var hit = Window.HitTest(x, y);
        if (hit.Part <= PlainWindow.Bar) return new(FingerHit.None, FingerSpot.Plain, row);
        if (hit.Part is >= PlainWindow.ScrollUp and <= PlainWindow.ScrollTrack) return new(Window.Takes(hit) ? FingerHit.Target : FingerHit.None, FingerSpot.Handle);
        if (Window.SlotOf(hit) != null) return new(FingerHit.Target, FingerSpot.Slot, row);
        return new(Risky(hit) ? FingerHit.Risky : FingerHit.Target, FingerSpot.Plain, row);
    }

    // ---- the tooltips

    /// <summary>A tooltip of the controller's own making for a part and the box it stands beside; null for none.</summary>
    protected virtual (IDictionary<string, object> Data, ChatRect Box)? TipDataOf(PlainHit hit) => null;
    /// <summary>The words a part's tooltip says and the box it stands beside; null for none.</summary>
    protected virtual (string Text, ChatRect Box, int Align)? TipOf(PlainHit hit) => null;
    /// <summary>The box of a part with an item in it.</summary>
    protected virtual ChatRect SlotBox(PlainHit hit) => default;

    void OnHover(PlainHit from, PlainHit to)
    {
        string slot = Window.SlotOf(to);
        if (!NextTooltip(from == to, slot == null ? 0 : ItemIn(slot))) return;
        if (slot != null)
        {
            if (Controller.GetSlotTooltip(slot) is not { Count: > 0 } tip) return;
            var box = SlotBox(to);
            Tooltip(Host.ToAs(tip), box.X, box.Y, box.W, box.H);
        }
        else if (TipDataOf(to) is { Data.Count: > 0 } d) Tooltip(Host.ToAs(d.Data), d.Box.X, d.Box.Y, d.Box.W, d.Box.H);
        else if (TipOf(to) is { Text.Length: > 0 } t) TextTooltip(t.Text, t.Box.X, t.Box.Y, t.Box.W, t.Box.H, t.Align);
    }

    // ---- the pad

    static PlainHit HitOf(in PadPart p) => new(p.Kind, p.Index);
    protected override bool HasPadPlaces => true;
    protected override void PadPlaces(PadParts into) => Window.PadPlaces(into);
    protected override (int Kind, int Index) PadFirst => (Window.PadFirst.Part, Window.PadFirst.Index);
    protected override void PadLight(in PadPart place) => Window.Light(HitOf(place));
    protected override string PadItemSlot(in PadPart place) => Window.SlotOf(HitOf(place));
    protected override string PadWord(in PadPart place) =>
        !Window.PadTakes(HitOf(place)) ? null : place.Kind == PlainWindow.Close ? PadOwn("close") : base.PadWord(place);
    protected override void PadPress(in PadPart place, PadMenu menu) { if (Window.PadTakes(HitOf(place))) Window.Press(HitOf(place)); }
    protected override bool PadScroll(in PadPart place, int rows) => Window.Scroll is { Last: > 0 } s && s.MoveTo(s.First + rows);
}
