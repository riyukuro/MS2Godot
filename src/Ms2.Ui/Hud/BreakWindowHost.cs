using Ms2.Formats.Options;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>The dismantle or the donation window drawn by the engine, on the stage of the dialogs (<see cref="NativeWindowHost"/>).</summary>
public sealed partial class BreakWindowHost : NativeWindowHost
{
    public readonly BreakWindow Window;
    readonly ItemBreakDialogController controller;

    public BreakWindowHost(ItemBreakDialogController controller) : this(controller, new BreakWindow(controller.Kind)) { }

    BreakWindowHost(ItemBreakDialogController controller, BreakWindow window)
        : base(controller.Movie, window, StoreWindowHost.StageWidth, StoreWindowHost.StageHeight)
    {
        this.controller = controller;
        Window = window;
        Window.Opening = Build;
        Wire(window, controller);
        Window.SetSlots(controller.SlotNames);
        Window.SlotMembers = controller.SlotMembers;
        Window.ItemAt = controller.ItemAt;
        Window.Hovered = OnHover;
        Window.Filled = CheckDragged;
        Window.SlotDrag = binding => StartSlotDrag(binding);
        Window.SlotUsed = binding => Send("notifySlotUse", binding, 1);
        Window.SlotLinked = binding => Send("notifySlotShiftClick", binding);
        Window.WindowDrag = StartWindowDrag;
        Window.WindowDrop = StopWindowDrag;
        Window.CloseAsked = controller.Close;
        Window.Fitted = () => { if (Entity != null) Entity.scaleX = Entity.scaleY = Window.Fit; };
        for (int i = 0; i < BreakWindow.Bars; i++) Window.Scroll(i).ScrollSpeed = () => Host?.Model.EffectiveUiScrollSpeed ?? UiScrollOptions.DefaultStep;
        controller.Native = Window;
    }

    /// <summary>What the rules ask of the controller, for every layout.</summary>
    internal static void Wire(BreakWindowState state, ItemBreakDialogController controller)
    {
        state.Break = controller.ClickBreak;
        state.SendStart = controller.SendStart;
        state.Leave = controller.LeaveResult;
        state.TypeChosen = controller.ChooseType;
        state.RankChosen = controller.ChooseRank;
        state.ListMany = controller.ListMany;
        state.Asked = () => controller.Asking;
        state.Label = controller.ButtonLabel;
    }

    protected override (double Width, double Height, double BarWidth, double BarHeight) Sizes => (BreakWindow.Width, Window.Height, BreakWindow.Width, BreakWindow.BarHeight);
    // what the window is dragged and kept on the stage by
    protected override (double Width, double Height)? OuterSize => (BreakWindow.Width * Window.Fit, Window.Height * Window.Fit);
    protected override double PartScale => Window.Fit;

    protected override string SlotAt(double x, double y) => Window.BindingOf(Window.HitTest(x, y));
    protected override bool BarAt(double x, double y) => Window.HitTest(x, y).Part == BreakPart.DragBar;
    protected override long ItemIn(string binding) => controller.ItemAt(binding);

    protected override WindowLook? Finds(double x, double y)
    {
        var h = Window.HitTest(x, y);
        switch (h.Part)
        {
            case BreakPart.Item:
                bool item = controller.ItemAt(Window.BindingOf(h)) != 0;
                return new(FingerHit.Target, FingerSpot.Slot, BreakWindow.SlotStep, item, item);
            case BreakPart.Result: return new(FingerHit.Target, FingerSpot.Slot, Window.Scroll(BreakWindow.ResultBar).Last > 0 ? BreakWindow.RowStep : 0);
            case BreakPart.Preview: return new(FingerHit.Target, FingerSpot.Slot, Window.Scroll(BreakWindow.PreviewBar).Last > 0 ? BreakWindow.RowStep : 0);
            // it takes the items apart: a finger beside it means something else
            case BreakPart.Submit: return new(Window.ButtonOn ? FingerHit.Risky : FingerHit.None, FingerSpot.Plain, Off: !Window.ButtonOn);
            case BreakPart.Close or BreakPart.Info or BreakPart.Type or BreakPart.Rank or BreakPart.Choice: return new(FingerHit.Target, FingerSpot.Plain);
            case BreakPart.Many: return new(Window.CanChange ? FingerHit.Target : FingerHit.None, FingerSpot.Plain, Off: !Window.CanChange);
            case BreakPart.BarUp or BreakPart.BarDown or BreakPart.BarThumb or BreakPart.BarTrack:
                // a track with nothing to scroll does nothing, but only the arrows are disabled buttons
                return new(Window.Enabled(h) && Window.Scroll(h.Index).Last > 0 ? FingerHit.Target : FingerHit.None, FingerSpot.Handle, Off: !Window.Enabled(h));
            default: return new(FingerHit.None, FingerSpot.Plain);
        }
    }

    /// <summary>Over the part, as the movie's mark has it.</summary>
    const int TooltipAbove = 1;

    void OnHover(BreakHit from, BreakHit to)
    {
        string name = Window.BindingOf(to);
        if (!NextTooltip(from == to, name != null ? ItemIn(name) : 0)) return;
        if (to.Part == BreakPart.Info)
        {
            var box = Window.BoxOf(BreakPart.Info);
            TextTooltip(Window.Tip, box.X, box.Y, box.Width, box.Height, TooltipAbove);
            return;
        }
        if (name == null || to.Part == BreakPart.Item && ItemIn(name) == 0 || controller.GetSlotTooltip(name) is not { } tip) return;
        var (x, y) = Window.PlaceOf(to);
        Tooltip(Host.ToAs(tip), x, y, BreakWindow.SlotSize, BreakWindow.SlotSize);
    }

    public override void Release()
    {
        if (controller.Native == Window) controller.Native = null;
    }
}
