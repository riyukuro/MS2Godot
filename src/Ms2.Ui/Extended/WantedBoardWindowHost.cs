using Ms2.Ui.Hud;

namespace Ms2.Ui.Extended;

/// <summary>The wanted board drawn by the engine, on the stage of the dialogs. What the window reports reaches
/// <see cref="WantedBoardDialogController"/> as the movie's callbacks do.</summary>
public sealed class WantedBoardWindowHost : PlacedWindowHost
{
    public readonly WantedBoardWindow Window;

    public WantedBoardWindowHost(WantedBoardDialogController controller) : this(controller, new WantedBoardWindow(new WantedBoardView())) { }

    WantedBoardWindowHost(WantedBoardDialogController controller, WantedBoardWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
    }

    protected override void ShowTooltip(in Place at)
    {
        if ((WantedSpot)at.Part != WantedSpot.Item) return;
        var (card, item) = WantedBoardWindow.ItemAt(at.Index);
        if (Window.View.TipOf(Window.View.Cards[card].Items[item]) is { } tip) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }
}
