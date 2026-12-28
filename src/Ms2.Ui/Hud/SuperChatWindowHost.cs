namespace Ms2.Ui.Hud;

/// <summary>The items for the world chat drawn by the engine, on the stage of the dialogs. What the window reports reaches its controller as
/// the movie's callbacks do.</summary>
public sealed class SuperChatWindowHost : PlacedWindowHost
{
    public readonly SuperChatWindow Window;

    /// <param name="released">The controller lets go of the window's view.</param>
    public SuperChatWindowHost(UiController controller, SuperChatView view, Action released) : this(controller, new SuperChatWindow(view), released) { }

    SuperChatWindowHost(UiController controller, SuperChatWindow window, Action released) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, released);
    }

    protected override void ShowTooltip(in Place at)
    {
        if ((SuperChatSpot)at.Part == SuperChatSpot.Item && Window.View.TipOf(Window.View.Items[at.Index]) is { } tip) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }
}
