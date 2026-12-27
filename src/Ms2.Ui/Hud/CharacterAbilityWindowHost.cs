namespace Ms2.Ui.Hud;

/// <summary>The abilities drawn by the engine, on the stage of the dialogs. What the window reports reaches
/// <see cref="CharacterAbilityController"/> as the movie's callbacks do.</summary>
public sealed class CharacterAbilityWindowHost : PlacedWindowHost
{
    public readonly CharacterAbilityWindow Window;

    public CharacterAbilityWindowHost(CharacterAbilityController controller) : this(controller, new CharacterAbilityWindow(new CharacterAbilityView())) { }

    CharacterAbilityWindowHost(CharacterAbilityController controller, CharacterAbilityWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
    }

    protected override void ShowTooltip(in Place at)
    {
        // the sign's words stand over its left edge, not over its middle (the movie's "topLeft"), and go after five seconds
        if ((TraitSpot)at.Part == TraitSpot.Info)
        {
            TextTooltip(Localize("$s_characterability_point_info"), at.X, at.Y, at.Width, at.Height, 5, 5000);
            return;
        }
        var tip = (TraitSpot)at.Part switch
        {
            TraitSpot.Trait => Window.View.Tip("ability", at.Index),
            TraitSpot.Kind => Window.View.Tip("CategoryIcon", at.Index),
            _ => null,
        };
        if (tip != null) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }
}
