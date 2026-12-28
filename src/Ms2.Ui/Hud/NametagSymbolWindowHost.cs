namespace Ms2.Ui.Hud;

/// <summary>The name's symbols drawn by the engine, on the stage of the dialogs. What the window reports reaches its controller as the
/// movie's callbacks do.</summary>
public sealed class NametagSymbolWindowHost : PlacedWindowHost
{
    public readonly NametagSymbolWindow Window;
    const int TipBelow = 5;

    /// <param name="released">The controller lets go of the window's view.</param>
    public NametagSymbolWindowHost(UiController controller, NametagSymbolView view, Action released) : this(controller, new NametagSymbolWindow(view), released) { }

    NametagSymbolWindowHost(UiController controller, NametagSymbolWindow window, Action released) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, released);
        window.CloseAsked = window.View.Cancel;
    }

    protected override void ShowTooltip(in Place at)
    {
        if ((SymbolSpot)at.Part == SymbolSpot.Info && Window.View.Symbols[at.Index].Buff is { } text) TextTooltip(text, at.X, at.Y, at.Width, at.Height, TipBelow);
    }
}
