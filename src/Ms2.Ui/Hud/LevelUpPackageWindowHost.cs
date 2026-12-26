namespace Ms2.Ui.Hud;

/// <summary>The level up package drawn by the engine, on the stage of the dialogs. What the window reports reaches
/// <see cref="LevelUpPackageController"/> as the movie's callbacks do.</summary>
public sealed class LevelUpPackageWindowHost : PlacedWindowHost
{
    public readonly LevelUpPackageWindow Window;

    public LevelUpPackageWindowHost(LevelUpPackageController controller) : this(controller, new LevelUpPackageWindow(new LevelUpPackageView())) { }

    LevelUpPackageWindowHost(LevelUpPackageController controller, LevelUpPackageWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
    }

    protected override void ShowTooltip(in Place at)
    {
        var view = Window.View;
        var tip = (PackageSpot)at.Part switch
        {
            PackageSpot.PathItem => view.TipOf(view.Path[at.Index].Reward),
            PackageSpot.Item => view.TipOf(view.Items[at.Index]),
            _ => null,
        };
        if (tip != null) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }
}
