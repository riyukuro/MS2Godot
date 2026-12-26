using Ms2.Formats.Options;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>The limit break or the transfer window drawn by the engine, on the stage of the dialogs (<see cref="NativeWindowHost"/>).
/// It stands and goes with the talk.</summary>
public sealed partial class BoardWindowHost : NativeWindowHost
{
    public readonly BoardWindow Window;
    readonly IBoardController controller;

    public BoardWindowHost(IBoardController controller) : this(controller, new BoardWindow(controller.Board)) { }

    BoardWindowHost(IBoardController controller, BoardWindow window)
        : base(controller.Movie, window, StoreWindowHost.StageWidth, StoreWindowHost.StageHeight)
    {
        this.controller = controller;
        Window = window;
        Window.Opening = Build;
        Wire(window, controller);
        Window.SlotMembers = controller.SlotMembers;
        Window.ItemAt = ItemIn;
        Window.Hovered = OnHover;
        Window.Filled = CheckDragged;
        Window.SlotDrag = binding => StartSlotDrag(binding);
        Window.ItemScroll.ScrollSpeed = () => Host?.Model.EffectiveUiScrollSpeed ?? UiScrollOptions.DefaultStep;
        controller.Native = Window;
    }

    /// <summary>What the rules ask of the controller, for every layout.</summary>
    internal static void Wire(BoardWindowState state, IBoardController controller)
    {
        state.Choose = controller.ChooseItem;
        state.Pay = controller.PayFor;
        state.Again = controller.NextAfter;
        state.Label = controller.ButtonLabel;
        state.Wait = () => controller.Waits;
    }

    protected override (double Width, double Height, double BarWidth, double BarHeight) Sizes => (BoardWindow.Width, BoardWindow.Height, 0, 0);

    protected override string SlotAt(double x, double y) => Window.BindingOf(Window.HitTest(x, y));
    protected override long ItemIn(string binding) => controller.ItemAt(binding);

    protected override WindowLook? Finds(double x, double y)
    {
        var h = Window.HitTest(x, y);
        switch (h.Part)
        {
            case BoardPart.Item: return new(FingerHit.Target, FingerSpot.Slot, Window.ItemScroll.Last > 0 ? BoardWindow.SlotStep : 0);
            case BoardPart.Chosen or BoardPart.Result or BoardPart.Line: return new(FingerHit.Target, FingerSpot.Slot);
            // it spends what it shows: a finger beside it means something else
            case BoardPart.Submit: return new(FingerHit.Risky, FingerSpot.Plain);
            case >= BoardPart.ItemUp and <= BoardPart.ItemTrack:
                // a track with nothing to scroll does nothing, but only the arrows are disabled buttons
                return new(Window.Enabled(h) && Window.ItemScroll.Last > 0 ? FingerHit.Target : FingerHit.None, FingerSpot.Handle, Off: !Window.Enabled(h));
            default: return new(FingerHit.None, FingerSpot.Plain);
        }
    }

    void OnHover(BoardHit from, BoardHit to)
    {
        string name = Window.BindingOf(to);
        if (!NextTooltip(from == to, name != null ? ItemIn(name) : 0)) return;
        if (name == null || controller.GetSlotTooltip(name) is not { } tip) return;
        var (x, y) = Window.PlaceOf(to);
        Tooltip(Host.ToAs(tip), x, y, BoardWindow.SlotSize, BoardWindow.SlotSize);
    }

    public override void Release()
    {
        if (controller.Native == Window) controller.Native = null;
    }
}
