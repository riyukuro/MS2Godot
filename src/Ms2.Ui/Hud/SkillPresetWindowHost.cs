namespace Ms2.Ui.Hud;

/// <summary>The ready ways to spend the skill points, drawn by the engine on the stage of the dialogs. What the window reports reaches its
/// controller as the movie's callbacks do.</summary>
public sealed class SkillPresetWindowHost : PlacedWindowHost
{
    public readonly SkillPresetWindow Window;

    /// <param name="released">The controller lets go of the window's view.</param>
    public SkillPresetWindowHost(UiController controller, SkillPresetView view, Action released) : this(controller, new SkillPresetWindow(view), released) { }

    SkillPresetWindowHost(UiController controller, SkillPresetWindow window, Action released) : base(controller.Movie, window)
    {
        Window = window;
        window.Sized = Resize;
        Join(window.View, released);
    }

    protected override void ShowTooltip(in Place at)
    {
        if ((SkillPresetSpot)at.Part == SkillPresetSpot.Preset && Window.View.Presets[at.Index].About is { Length: > 0 } about) TextTooltip(about, at.X, at.Y, at.Width, at.Height, 4);
    }
}
