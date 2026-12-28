using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>What the pet uses by itself, drawn by the engine on the stage of the dialogs. Its rows are slots under the names of the movie's,
/// so an item of the bag or of the pet is dropped on them the same way.</summary>
public sealed class PetUseWindowHost : PlacedWindowHost
{
    public readonly PetUseWindow Window;

    /// <param name="released">The controller lets go of the window's view.</param>
    public PetUseWindowHost(UiController controller, PetUseView view, Action released) : this(controller, new PetUseWindow(view), released) { }

    PetUseWindowHost(UiController controller, PetUseWindow window, Action released) : base(controller.Movie, window)
    {
        Window = window;
        window.ItemDrag = row => StartSlotDrag(ItemAutoUseOptionController.SlotName(row));
        Join(window.View, released);
    }

    protected override void ShowTooltip(in Place at)
    {
        if ((PetUseSpot)at.Part == PetUseSpot.Slot && Window.View.Enabled(at.Index) && Window.View.TipOf(Window.View.Item(at.Index)) is { } tip) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }

    protected override bool PadHasLines(in PadPart p) => (PetUseSpot)p.Kind == PetUseSpot.Slot && Window.View.Item(p.Index) != null;
    protected override void PadLines(in PadPart p, PadMenu menu)
    {
        if (!PadHasLines(p)) return;
        int row = p.Index;
        menu.Title = Window.View.NameOf(Window.View.Item(row));
        menu.Add(Localize(PetUseView.TakeLabel), () => Window.View.Take(row));
    }

    protected override string SlotAt(double x, double y) => Window.HitTest(x, y) is { Part: (int)PetUseSpot.Slot } h ? ItemAutoUseOptionController.SlotName(h.Index) : null;
    protected override long ItemIn(string binding)
    {
        for (int i = 0; i < PetUseView.Rows; i++) if (binding == ItemAutoUseOptionController.SlotName(i)) return Window.View.Enabled(i) ? Window.View.Item(i)?.Item.ItemId ?? 0 : 0;
        return 0;
    }
}
