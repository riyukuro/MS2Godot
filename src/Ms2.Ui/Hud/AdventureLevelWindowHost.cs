namespace Ms2.Ui.Hud;

/// <summary>The adventure level drawn by the engine, on the stage of the dialogs. What the window reports reaches
/// <see cref="AdventureLevelController"/> as the movie's callbacks do.</summary>
public sealed class AdventureLevelWindowHost : PlacedWindowHost
{
    public readonly AdventureLevelWindow Window;

    public AdventureLevelWindowHost(AdventureLevelController controller) : this(controller, new AdventureLevelWindow(new AdventureLevelView())) { }

    AdventureLevelWindowHost(AdventureLevelController controller, AdventureLevelWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
    }

    protected override void ShowTooltip(in Place at)
    {
        var view = Window.View;
        var tip = (AdventureSpot)at.Part switch
        {
            AdventureSpot.PathItem => view.TipOf(view.Path[at.Index].Reward),
            AdventureSpot.Item => view.TipOf(view.Missions[at.Index].Reward),
            AdventureSpot.Ability => view.AbilityTip(view.Abilities[at.Index].Id),
            _ => null,
        };
        if (tip != null) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }
}
