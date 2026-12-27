using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>The dictionary drawn by the engine, on the stage of the dialogs. What the window reports reaches
/// <see cref="GameDictionaryController"/> as the movie's callbacks do.</summary>
public sealed class GameDictionaryWindowHost : PlacedWindowHost
{
    public readonly GameDictionaryWindow Window;

    public GameDictionaryWindowHost(GameDictionaryController controller) : this(controller, new GameDictionaryWindow(new GameDictionaryView())) { }

    GameDictionaryWindowHost(GameDictionaryController controller, GameDictionaryWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
    }

    protected override void Built(AsMovieClip e)
    {
        AddField(e, "m_inputSearch", GameDictionaryView.SearchChars, GameDictionaryWindow.SearchX + GameDictionaryWindow.TextX, GameDictionaryWindow.SearchY + GameDictionaryWindow.TextY,
            GameDictionaryWindow.GoX - 4 - GameDictionaryWindow.SearchX - GameDictionaryWindow.TextX, 22);
        Window.View.TakeLine(Window.Field);
    }

    protected override bool LinkAt(double x, double y) => Window.HitTest(x, y).Part == (int)DictionarySpot.Link;
}
