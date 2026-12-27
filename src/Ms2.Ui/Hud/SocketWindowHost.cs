using Ms2.Avm2;
using Ms2.Formats.Options;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>The socket window drawn by the engine, a window of its own on the stage of the dialogs (<see cref="NativeWindowHost"/>).</summary>
public sealed partial class SocketWindowHost : NativeWindowHost
{
    public readonly SocketWindow Window;
    readonly ISocketController controller;

    public SocketWindowHost(ISocketController controller) : this(controller, new SocketWindow(controller)) { }

    SocketWindowHost(ISocketController controller, SocketWindow window)
        : base(controller.Movie, window, BagWindowHost.StageWidth, BagWindowHost.StageHeight)
    {
        this.controller = controller;
        Window = window;
        Window.Opening = Build;
        Window.SlotMembers = controller.SlotMembers;
        Window.ItemAt = ItemIn;
        Window.Hovered = OnHover;
        Window.Filled = CheckDragged;
        Window.SlotDrag = binding => StartSlotDrag(binding);
        for (int i = 0; i < SocketWindowState.MostLists; i++)
            Window.Scroll(i).ScrollSpeed = () => Host?.Model.EffectiveUiScrollSpeed ?? UiScrollOptions.DefaultStep;
        Window.WindowDrag = StartWindowDrag;
        Window.WindowDrop = StopWindowDrag;
        Window.CloseAsked = () => Send("onCloseDialog");
        controller.Native = Window;
    }

    protected override (double Width, double Height, double BarWidth, double BarHeight) Sizes =>
        (SocketWindow.Width, SocketWindow.Height, SocketWindow.Width, SocketWindow.BarHeight);
    protected override bool BarAt(double x, double y) => Window.HitTest(x, y).Part == SocketPart.Bar;

    protected override string SlotAt(double x, double y) => Window.BindingOf(Window.HitTest(x, y));
    protected override long ItemIn(string binding) => controller.ItemAt(binding)?.Uid ?? 0;

    protected override WindowLook? Finds(double x, double y)
    {
        var h = Window.HitTest(x, y);
        switch (h.Part)
        {
            case SocketPart.Item or SocketPart.Second:
                return new(FingerHit.Target, FingerSpot.Slot, Window.Scroll(h.Part == SocketPart.Item ? 0 : 1).Last > 0 ? SocketWindow.SlotStep : 0);
            case SocketPart.Chosen or SocketPart.Other or SocketPart.Equip or SocketPart.Line or SocketPart.Hole: return new(FingerHit.Target, FingerSpot.Slot);
            case SocketPart.Tab or SocketPart.Info: return new(FingerHit.Target, FingerSpot.Plain);
            // they spend or close: a finger beside them means something else
            case SocketPart.Submit or SocketPart.Take or SocketPart.Close: return new(FingerHit.Risky, FingerSpot.Plain);
            case (>= SocketPart.ItemUp and <= SocketPart.ItemTrack) or (>= SocketPart.SecondUp and <= SocketPart.SecondTrack):
                // a track with nothing to scroll does nothing, but only the arrows are disabled buttons
                var scroll = Window.Scroll(h.Part <= SocketPart.ItemTrack ? 0 : 1);
                return new(Window.Enabled(h) && scroll.Last > 0 ? FingerHit.Target : FingerHit.None, FingerSpot.Handle, Off: !Window.Enabled(h));
            default: return new(FingerHit.None, FingerSpot.Plain);
        }
    }

    void OnHover(SocketHit from, SocketHit to)
    {
        string name = Window.BindingOf(to);
        if (!NextTooltip(from == to, name != null ? ItemIn(name) : 0)) return;
        var (x, y) = Window.PlaceOf(to);
        if (to.Part == SocketPart.Info && Window.InfoKey(to.Index) is { } info)
            TextTooltip(Localize(info), x, y, SocketWindow.InfoSize, SocketWindow.InfoSize, 5);
        else if (to.Part == SocketPart.Tab && to.Index < Window.Tabs.Count)
            TextTooltip(Localize("$s_itemsocketsystem_tab_tooltip_" + SocketWindowState.PageNames[Window.Tabs[to.Index]]), x, y,
                SocketWindow.TabTipWidth, SocketWindow.TabTipHeight, 5);
        else if (name != null && controller.GetSlotTooltip(name) is { } tip)
            Tooltip(Host.ToAs(tip), x, y, SocketWindow.SlotSize, SocketWindow.SlotSize);
    }

    public override void Release()
    {
        if (controller.Native == Window) controller.Native = null;
    }
}
