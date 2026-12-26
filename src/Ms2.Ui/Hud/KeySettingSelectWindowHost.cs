using Ms2.Formats.Options;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>The control presets drawn by the engine (<see cref="NativeWindowHost"/>), over <see cref="KeySettingSelectController"/>.</summary>
public sealed partial class KeySettingSelectWindowHost : NativeWindowHost
{
    public readonly KeySettingSelectWindow Window;
    readonly KeySettingSelectController controller;

    public KeySettingSelectWindowHost(KeySettingSelectController controller) : this(controller, new KeySettingSelectWindow()) { }

    KeySettingSelectWindowHost(KeySettingSelectController controller, KeySettingSelectWindow window)
        : base(controller.Movie, window, GuildWindowHost.StageWidth, GuildWindowHost.StageHeight)
    {
        (this.controller, Window) = (controller, window);
        window.Model.Opening = Build;
        window.WindowDrag = StartWindowDrag;
        window.WindowDrop = StopWindowDrag;
        controller.Native = window.Model;
    }

    public override void Release()
    {
        if (controller.Native == Window.Model) controller.Native = null;
    }

    protected override (double Width, double Height, double BarWidth, double BarHeight) Sizes =>
        (KeySettingSelectWindow.Width, KeySettingSelectWindow.Height, KeySettingSelectWindow.OuterWidth, KeySettingSelectWindow.BarHeight);
    protected override bool BarAt(double x, double y) => Window.HitTest(x, y).Part == KeySettingSelectPart.Bar;

    protected override WindowLook? Finds(double x, double y) =>
        new(Window.HitTest(x, y).Part == KeySettingSelectPart.Button ? FingerHit.Target : FingerHit.None, FingerSpot.Plain);
}
