namespace Ms2.Ui.Hud;

/// <summary>The look at an emote drawn by the engine, on the stage of the dialogs.</summary>
public sealed class SkillPreviewWindowHost : PlacedWindowHost
{
    public readonly SkillPreviewWindow Window;

    /// <param name="released">The controller lets go of the window's view.</param>
    public SkillPreviewWindowHost(UiController controller, SkillPreviewView view, Action released) : this(controller, new SkillPreviewWindow(view), released) { }

    SkillPreviewWindowHost(UiController controller, SkillPreviewWindow window, Action released) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, released);
    }
}
