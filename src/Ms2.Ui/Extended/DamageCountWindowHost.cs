using Ms2.Ui.Hud;

namespace Ms2.Ui.Extended;

/// <summary>Holds <see cref="DamageCountWindow"/> for its controller.</summary>
public sealed class DamageCountWindowHost : PlacedWindowHost
{
    public readonly DamageCountWindow Window;

    public DamageCountWindowHost(DamageCountDialogController controller) : this(controller, new DamageCountWindow(new DamageCountView())) { }
    DamageCountWindowHost(DamageCountDialogController controller, DamageCountWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
    }
}
