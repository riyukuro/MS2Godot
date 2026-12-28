using Ms2.Avm2.Flash;
using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>The settings of a chat tab drawn by the engine, on the stage of the dialogs. What the window reports reaches its controller as
/// the movie's callbacks do.</summary>
public sealed class ChatTabWindowHost : PlacedWindowHost
{
    public readonly ChatTabWindow Window;

    /// <param name="released">The controller lets go of the window's view.</param>
    public ChatTabWindowHost(UiController controller, ChatTabView view, Action released) : this(controller, new ChatTabWindow(view), released) { }

    ChatTabWindowHost(UiController controller, ChatTabWindow window, Action released) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, released);
    }

    protected override void Built(AsMovieClip e)
    {
        AddField(e, "m_tab", ChatTabView.NameChars, 0, 0, 1, 1);
        Window.PlaceName();
        Window.View.TakeLine(Window.Field);
        Window.View.NameShown = () => { Window.Field.Focus(true); Window.Field.Select(0, Window.Field.Text.Length); };
    }

    const int TipOverLeft = 5;
    /// <summary>How wide the box of "apply to all" is with its words in the original.</summary>
    const double EntireWide = 345;
    protected override void ShowTooltip(in Place at)
    {
        if ((ChatTabSpot)at.Part == ChatTabSpot.Entire) TextTooltip(Localize(ChatTabView.EntireHint), at.X, at.Y + ChatTabWindow.CheckUp, EntireWide, at.Height, TipOverLeft);
    }

    protected override bool PadAdjusts(in PadPart p) => ChatTabWindow.IsSlider(new(p.Kind, p.Index));
    protected override bool PadAdjust(in PadPart p, int by)
    {
        if (!PadAdjusts(p)) return false;
        Window.Adjust(new(p.Kind, p.Index), by);
        return true;
    }
}
