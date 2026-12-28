using Ms2.Formats.Options;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>The item merge window drawn by the engine, on the stage of the dialogs (<see cref="NativeWindowHost"/>).</summary>
public sealed partial class MergeWindowHost : NativeWindowHost
{
    public readonly MergeWindow Window;
    readonly ItemMergeOptionDialogController controller;

    public MergeWindowHost(ItemMergeOptionDialogController controller) : this(controller, new MergeWindow()) { }

    MergeWindowHost(ItemMergeOptionDialogController controller, MergeWindow window)
        : base(controller.Movie, window, StoreWindowHost.StageWidth, StoreWindowHost.StageHeight)
    {
        this.controller = controller;
        Window = window;
        Window.Opening = Build;
        Wire(window, controller);
        Window.PickedSlot = controller.PickedSlot;
        Window.SlotMembers = controller.SlotMembers;
        Window.ItemAt = controller.ItemAt;
        Window.MergedAt = controller.MergedAt;
        Window.Hovered = OnHover;
        Window.Filled = CheckDragged;
        Window.SlotDrag = StartSlotDrag;
        Window.SlotLinked = binding => Send("notifySlotShiftClick", binding);
        Window.Fitted = () => { if (Entity != null) Entity.scaleX = Entity.scaleY = Window.Fit; };
        for (int i = 0; i < MergeWindow.Bars; i++) Window.Scroll(i).ScrollSpeed = () => Host?.Model.EffectiveUiScrollSpeed ?? UiScrollOptions.DefaultStep;
        controller.Native = Window;
    }

    /// <summary>What the rules ask of the controller, for every layout.</summary>
    internal static void Wire(MergeWindowState state, ItemMergeOptionDialogController controller)
    {
        state.Merge = controller.ClickMerge;
        state.Decide = controller.Choose;
        state.Leave = controller.LeaveResult;
        state.Shown = controller.OutcomeShown;
        state.ItemPicked = controller.PickItem;
        state.CrystalPicked = controller.PickCrystal;
        state.Asked = () => controller.Asking;
    }

    protected override (double Width, double Height, double BarWidth, double BarHeight) Sizes => (MergeWindow.Width, MergeWindow.Height, 0, 0);
    protected override (double Width, double Height)? OuterSize => (MergeWindow.Width * Window.Fit, MergeWindow.Height * Window.Fit);
    protected override double PartScale => Window.Fit;

    protected override string SlotAt(double x, double y) => Window.BindingOf(Window.HitTest(x, y));
    protected override long ItemIn(string binding) => controller.ItemAt(binding);

    protected override WindowLook? Finds(double x, double y)
    {
        var h = Window.HitTest(x, y);
        switch (h.Part)
        {
            case MergePart.Item or MergePart.Crystal:
                return new(FingerHit.Target, FingerSpot.Slot, Window.Scroll(h.Part == MergePart.Item ? MergeWindow.ItemBar : MergeWindow.CrystalBar).Last > 0 ? MergeWindow.SlotStep : 0, Off: !Window.Enabled(h));
            case MergePart.Picked or MergePart.Need: return new(FingerHit.Target, FingerSpot.Slot);
            case MergePart.Info: return new(FingerHit.Target, FingerSpot.Plain);
            case MergePart.Value: return new(Window.CanDecide ? FingerHit.Target : FingerHit.None, FingerSpot.Plain, Off: !Window.CanDecide);
            // it costs the materials: a finger beside it means something else
            case MergePart.Submit: return new(Window.ButtonOn ? FingerHit.Risky : FingerHit.None, FingerSpot.Plain, Off: !Window.ButtonOn);
            case MergePart.BarUp or MergePart.BarDown or MergePart.BarThumb or MergePart.BarTrack:
                return new(Window.Enabled(h) && Window.Scroll(h.Index).Last > 0 ? FingerHit.Target : FingerHit.None, FingerSpot.Handle, Off: !Window.Enabled(h));
            default: return new(FingerHit.None, FingerSpot.Plain);
        }
    }

    /// <summary>Over the part, as the movie's mark has it.</summary>
    const int TooltipAbove = 1;

    void OnHover(MergeHit from, MergeHit to)
    {
        string name = Window.BindingOf(to);
        if (!NextTooltip(from == to, name != null ? ItemIn(name) : 0)) return;
        var box = Window.BoxOf(to);
        if (to.Part == MergePart.Info)
            TextTooltip(Localize(to.Index == 0 ? MergeWindowState.ItemsTip : MergeWindowState.CrystalsTip), box.X, box.Y, box.Width, box.Height, TooltipAbove);
        else if (name != null && controller.TipOf(name) is { } tip) Tooltip(Host.ToAs(tip), box.X, box.Y, box.Width, box.Height);
    }

    public override void Release()
    {
        if (controller.Native == Window) controller.Native = null;
    }
}
