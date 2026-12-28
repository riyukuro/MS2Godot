namespace Ms2.Ui.Hud;

/// <summary>The chat's emoticons drawn by the engine, on the stage of the dialogs. What the window reports reaches its controller as the
/// movie's callbacks do.</summary>
public sealed class EmoticonWindowHost : PlacedWindowHost
{
    public readonly EmoticonWindow Window;

    /// <param name="released">The controller lets go of the window's view.</param>
    public EmoticonWindowHost(UiController controller, EmoticonView view, Action released) : this(controller, new EmoticonWindow(view), released) { }

    EmoticonWindowHost(UiController controller, EmoticonWindow window, Action released) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, released);
    }

    /// <summary>An emoticon under the mouse has grown with its light: its tooltip stands beside that.</summary>
    const double LitWide = 75, LitHigh = 73;
    protected override void ShowTooltip(in Place at)
    {
        if (Window.On(at.Hit) is { } e && Window.View.Tip(e.Id) is { } tip) Tooltip(Host.ToAs(tip), at.X, at.Y, LitWide, LitHigh);
    }
}
