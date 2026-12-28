namespace Ms2.Ui.Hud;

/// <summary>What is picked up by itself, drawn by the engine on the stage of the dialogs. What the window reports reaches its controller as
/// the movie's callbacks do.</summary>
public sealed class LootOptionWindowHost : PlacedWindowHost
{
    public readonly LootOptionWindow Window;

    /// <param name="released">The controller lets go of the window's view.</param>
    public LootOptionWindowHost(UiController controller, LootOptionView view, Action released) : this(controller, new LootOptionWindow(view), released) { }

    LootOptionWindowHost(UiController controller, LootOptionWindow window, Action released) : base(controller.Movie, window)
    {
        Window = window;
        window.Sized = Resize;
        Join(window.View, released);
    }
}
