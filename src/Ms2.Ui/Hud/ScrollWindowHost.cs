using Ms2.Avm2.Flash;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>A scroll's window drawn by the engine, on the stage of the dialogs (<see cref="NativeWindowHost"/>).</summary>
public sealed partial class ScrollWindowHost : NativeWindowHost
{
    public readonly ScrollWindow Window;
    readonly ScrollDialogController controller;

    public ScrollWindowHost(ScrollDialogController controller) : this(controller, new ScrollWindow(controller.Plan)) { }

    ScrollWindowHost(ScrollDialogController controller, ScrollWindow window)
        : base(controller.Movie, window, StoreWindowHost.StageWidth, StoreWindowHost.StageHeight)
    {
        this.controller = controller;
        Window = window;
        Window.Opening = Build;
        Window.Grown = Follow;
        Window.StageHigh = () => Player.StageH;
        Wire(window, controller);
        Window.SlotMembers = controller.SlotMembers;
        Window.ItemAt = controller.ItemAt;
        Window.Hovered = OnHover;
        Window.Filled = CheckDragged;
        Window.SlotDrag = StartSlotDrag;
        Window.SlotUsed = controller.TakeOut;
        Window.SlotLinked = binding => Send("notifySlotShiftClick", binding);
        Window.WindowDrag = StartWindowDrag;
        Window.WindowDrop = StopWindowDrag;
        Window.CloseAsked = () => Send("onCloseDialog");
        Window.ShiftDown = () => Player.ShiftKeyDown;
        controller.Native = Window;
    }

    protected override void Built(AsMovieClip e)
    {
        if (!Window.Plan.Counts) return;
        var at = Window.Plan.CountField;
        var field = new NativeTextField(Player, e, ScrollPlan.CountName, 10, "0-9");
        field.Place(at.X + ScrollWindow.NumberX, at.Y + ScrollWindow.NumberY, ScrollWindow.NumberWidth - 2 * MessageBoxWindow.TextInset, ScrollWindow.NumberHeight);
        Window.TakeField(field);
    }

    /// <summary>What the rules ask of the controller, for every layout.</summary>
    internal static void Wire(ScrollWindowState state, ScrollDialogController controller)
    {
        state.Submit = controller.Press;
        state.Picked = controller.Pick;
        state.Counted = controller.SetCount;
        state.Kept = controller.ToggleLock;
        state.Chose = controller.Choose;
        state.Asked = () => controller.Asking;
    }

    /// <summary>The window has another height: the mouse follows it, and its end with the button stays on the stage.</summary>
    void Follow()
    {
        if (Entity == null) return;
        Resize();
        double over = Rest.Y + Sizes.Height * Entity.scaleY - Player.StageH;
        if (over > 0) Rest = (Rest.X, Math.Max(0, Rest.Y - over));
    }

    public string Movie => controller.Movie;
    protected override (double Width, double Height, double BarWidth, double BarHeight) Sizes =>
        (Window.Plan.Width, Window.Plan.Height + Window.Taller, Window.Plan.Width, ScrollPlan.BarHeight);
    protected override bool BarAt(double x, double y) => Window.HitTest(x, y).Part == ItemScrollPart.Bar;

    protected override string SlotAt(double x, double y) => Window.BindingOf(Window.HitTest(x, y));
    protected override long ItemIn(string binding) => controller.ItemAt(binding);

    protected override WindowLook? Finds(double x, double y) => Window.HitTest(x, y) switch
    {
        { Part: ItemScrollPart.Slot } => new(FingerHit.Target, FingerSpot.Slot),
        // they spend or close: a finger beside them means something else
        { Part: ItemScrollPart.Submit } => new(Window.ButtonOn ? FingerHit.Risky : FingerHit.None, FingerSpot.Plain, Off: !Window.ButtonOn),
        { Part: ItemScrollPart.Count or ItemScrollPart.CountStep } => new(Window.CanCount ? FingerHit.Target : FingerHit.None, FingerSpot.Plain, Off: !Window.CanCount),
        { Part: ItemScrollPart.Keep or ItemScrollPart.Set } => new(Window.CanChange ? FingerHit.Target : FingerHit.None, FingerSpot.Plain, Off: !Window.CanChange),
        { Part: ItemScrollPart.Close } => new(FingerHit.Risky, FingerSpot.Plain),
        _ => new(FingerHit.None, FingerSpot.Plain),
    };

    void OnHover(ScrollHit from, ScrollHit to)
    {
        string name = Window.BindingOf(to);
        if (!NextTooltip(from == to, name != null ? ItemIn(name) : 0)) return;
        var box = Window.BoxOf(to);
        if (name != null && controller.TipOf(name) is { } tip) Tooltip(Host.ToAs(tip), box.X, box.Y, box.Width, box.Height);
        else if (Window.TextIn(to) is { Length: > 0 } text && Window.TextBox(to) is var over) TextTooltip(text, over.X, over.Y, over.Width, over.Height, 1);
    }

    public override void Release()
    {
        if (controller.Native == Window) controller.Native = null;
    }
}
