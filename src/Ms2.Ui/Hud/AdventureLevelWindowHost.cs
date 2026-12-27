namespace Ms2.Ui.Hud;

/// <summary>The adventure level drawn by the engine, on the stage of the dialogs. What the window reports reaches
/// <see cref="AdventureLevelController"/> as the movie's callbacks do.</summary>
public sealed class AdventureLevelWindowHost : PlacedWindowHost
{
    const double AbilityWidth = 80;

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
        // the movie's ability is wider than its picture (its level's words, its share), and the box stands over the middle of all of it
        double width = (AdventureSpot)at.Part == AdventureSpot.Ability ? AbilityWidth : at.Width;
        if (tip != null) Tooltip(Host.ToAs(tip), at.X, at.Y, width, at.Height);
    }
}
