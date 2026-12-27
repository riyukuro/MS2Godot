using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>The small npc talk drawn by the engine, on the stage of the dialogs (<see cref="NativeWindowHost"/>). A click reaches
/// <see cref="PopupNpcTalkController"/> as the movie's callback does.</summary>
public sealed partial class PopupTalkHost : NativeWindowHost
{
    public readonly PopupTalkWindow Window;
    readonly PopupNpcTalkController controller;

    public PopupTalkHost(PopupNpcTalkController controller) : this(controller, new PopupTalkWindow()) { }

    PopupTalkHost(PopupNpcTalkController controller, PopupTalkWindow window) : base(controller.Movie, window, 1024, 600)
    {
        (this.controller, Window) = (controller, window);
        window.Opening = Build;
        window.Report = name => Send(name);
        controller.Native = window;
    }

    public override void Release()
    {
        if (controller.Native == Window) controller.Native = null;
    }

    protected override (double Width, double Height, double BarWidth, double BarHeight) Sizes => (PopupTalkWindow.Width, Window.ShownHeight, 0, 0);

    /// <summary>Gives the window the form for fingers or for the mouse, also while it is open.</summary>
    public void SetFingers(bool on)
    {
        if (Window.Fingers == on) return;
        Window.Fingers = on;
        if (Entity != null) Resize();
    }

    /// <summary>The window's box on its stage where it stands when it does not move.</summary>
    public (double X, double Y, double Width, double Height) RestBox => (Rest.X, Rest.Y, PopupTalkWindow.Width, Window.ShownHeight);

    protected override double? SlidesFrom => 66;

    protected override WindowLook? Finds(double x, double y) =>
        new(Window.HitTest(x, y) is PopupTalkSpot.End or PopupTalkSpot.Next ? FingerHit.Target : FingerHit.None, FingerSpot.Plain);
}
