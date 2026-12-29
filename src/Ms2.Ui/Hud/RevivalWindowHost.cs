using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>Puts the engine's revival dialog in the movie's place: the controller sees the same dialog, with the same calls.</summary>
public sealed partial class RevivalWindowHost : NativeWindowHost
{
    public readonly RevivalWindow Window;
    readonly RevivalDialogController controller;

    public RevivalWindowHost(RevivalDialogController controller) : this(controller, new RevivalWindow()) { }

    RevivalWindowHost(RevivalDialogController controller, RevivalWindow window) : base(controller.Movie, window, ChatWindowHost.StageWidth, ChatWindowHost.StageHeight)
    {
        this.controller = controller;
        Window = window;
        Window.Opening = Build;
        Window.Placed = (x, y) => { if (Entity != null) Rest = (x, y); };
        Window.HeightChanged = Grow;
        Window.WindowDrag = StartWindowDrag;
        Window.WindowDrop = StopWindowDrag;
        Connect(Window, controller, (name, args) => Send(name, args));
        controller.Native = Window;
    }

    /// <summary>What the dialog asks for goes the movie's way, for the window and for the phone's box alike.</summary>
    internal static void Connect(RevivalState state, RevivalDialogController controller, Action<string, object[]> send)
    {
        state.ReviveAsked = button =>
        {
            var before = MessageBoxQueue.Current();
            send("onRevival", [button]);
            // a button that asks first: the second press of a double click is not the answer
            if (MessageBoxQueue.Current() is { } asks && asks != before) MessageBoxQueue.Layer.StartInputGrace();
        };
        state.CouponAsked = controller.SetCouponSelected;
    }

    /// <summary>The dialog keeps its place, and the last of its buttons the screen.</summary>
    void Grow()
    {
        if (Entity == null) return;
        Resize();
        var (x, y) = Rest;
        if (Window.OnStage(y) is var on && on != y) Rest = (x, on);
    }

    protected override (double Width, double Height, double BarWidth, double BarHeight) Sizes => (RevivalWindow.Width, Window.WholeHeight, 0, 0);
    /// <summary>The whole dialog is the bar, in the movie too.</summary>
    protected override bool HasTitleBar => true;

    protected override bool BarAt(double x, double y) => Window.HitTest(x, y) == RevivalSpot.Body;

    /// <summary>A finger must meet a button itself, as with the movie: none is pressed from beside it.</summary>
    protected override WindowLook? Finds(double x, double y) => Window.HitTest(x, y) switch
    {
        (RevivalSpot.Free or RevivalSpot.Paid or RevivalSpot.Coupon) and var on when !Window.Enabled(on) => new(FingerHit.None, FingerSpot.Plain, Off: true),
        RevivalSpot.Free or RevivalSpot.Paid or RevivalSpot.Coupon => new(FingerHit.Risky, FingerSpot.Plain),
        _ => new(FingerHit.None, FingerSpot.Plain),
    };

    public override void Release()
    {
        if (controller.Native == Window) controller.Native = null;
    }
}
