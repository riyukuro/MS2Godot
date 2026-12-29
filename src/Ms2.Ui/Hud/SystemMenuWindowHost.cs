using Ms2.Formats.Options;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>Puts the engine's Esc menu in the movie's place: the controller sees the same dialog, with the same calls.</summary>
public sealed partial class SystemMenuWindowHost : NativeWindowHost
{
    public readonly SystemMenuWindow Window;
    readonly SystemMenuController controller;

    public SystemMenuWindowHost(SystemMenuController controller) : this(controller, new SystemMenuWindow()) { }

    SystemMenuWindowHost(SystemMenuController controller, SystemMenuWindow window) : base(controller.Movie, window, StoreWindowHost.StageWidth, StoreWindowHost.StageHeight)
    {
        this.controller = controller;
        Window = window;
        Window.Opening = Build;
        Window.HeightChanged = () => { Resize(); if (Entity != null) controller.LayoutAndClear(Player.StageW, Player.StageH); };
        Connect(Window, controller, (name, args) => Send(name, args));
        Window.Scroll.ScrollSpeed = () => Host?.Model.EffectiveUiScrollSpeed ?? UiScrollOptions.DefaultStep;
        controller.Native = Window;
    }

    /// <summary>What the menu asks for goes the movie's way, for the window and for the phone's page alike.</summary>
    internal static void Connect(SystemMenuState state, SystemMenuController controller, Action<string, object[]> send)
    {
        state.EntryAsked = entry =>
        {
            var before = MessageBoxQueue.Current();
            if (entry == SystemMenuEntry.Leave) controller.Leave();
            else if (SystemMenuState.CallOf(entry) is { } call)
            {
                send(call, []);
                if (entry == SystemMenuEntry.Exit) send("onCloseDialog", []);      // the box asks alone; no is back in the game
            }
            // the line asks first: the second press of a double click is not the answer
            if (MessageBoxQueue.Current() is { } asks && asks != before) MessageBoxQueue.Layer.StartInputGrace();
        };
        state.ChannelAsked = id => send("OnChangeChannel", [id]);
    }

    protected override (double Width, double Height, double BarWidth, double BarHeight) Sizes => (SystemMenuWindow.Width, Window.Height, 0, 0);

    protected override WindowLook? Finds(double x, double y)
    {
        var h = Window.HitTest(x, y);
        double row = Window.WheelRow(x, y);
        return h.Part switch
        {
            SystemMenuSpot.None or SystemMenuSpot.Body => new(FingerHit.None, FingerSpot.Plain, row),
            >= SystemMenuSpot.ListUp => new(FingerHit.Target, FingerSpot.Handle),
            SystemMenuSpot.Entry when Window.Entries[h.Index] is SystemMenuEntry.Leave or SystemMenuEntry.Character or SystemMenuEntry.Exit => new(FingerHit.Risky, FingerSpot.Plain),
            _ => new(FingerHit.Target, FingerSpot.Plain, row),
        };
    }

    public override void Release()
    {
        if (controller.Native == Window) controller.Native = null;
    }
}
