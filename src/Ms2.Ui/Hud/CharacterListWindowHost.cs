using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>The character list drawn by the engine, on the stage of the lobby. It fades in and out where it stands.</summary>
public sealed class CharacterListWindowHost : PlacedWindowHost
{
    public readonly CharacterListWindow Window;
    AsSprite corner, burning, health;

    public CharacterListWindowHost(CharacterListController controller) : this(controller, new CharacterListWindow(new CharacterListView())) { }

    CharacterListWindowHost(CharacterListController controller, CharacterListWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
        window.StageMoved = PlaceCorners;
    }

    protected override (double Open, double Close)? FadeOnly => (0.25, 0.2);

    /// <summary>The mouse finds the parts outside of the panel by boxes of their own.</summary>
    protected override void Built(AsMovieClip e)
    {
        corner = Box(e, "m_btns", 3 * CharacterListWindow.CornerStep, CharacterListWindow.CornerSize);
        burning = Box(e, "m_burning", CharacterListWindow.BurningWidth, CharacterListWindow.BurningHeight);
        health = Box(e, "m_health", 208, 205);
        var move = Box(e, "m_move", -CharacterListWindow.MoveX, CharacterListWindow.ListHeight);
        (move.x, move.y) = (CharacterListWindow.ListX + CharacterListWindow.MoveX, CharacterListWindow.ListY);
        PlaceCorners();
    }

    void PlaceCorners()
    {
        if (corner == null) return;
        (corner.x, corner.y) = Window.Corner(0);
        (burning.x, burning.y, burning.visible) = (CharacterListWindow.BurningX, Window.BurningY, Window.View.Burning);
        (health.x, health.y, health.visible) = (Window.HealthAt.X, Window.HealthAt.Y, Window.View.Health);
    }

    protected override void ShowTooltip(in Place at)
    {
        string tip = (CharacterListSpot)at.Part switch
        {
            CharacterListSpot.Row when Window.View.IsLocked(at.Index) => "$s_charselect_lock_tooltip",
            CharacterListSpot.Delete => "$s_charselect_delete_char",
            CharacterListSpot.ServerList => "$s_charselect_select_server",
            _ => null,
        };
        if (tip != null) Tooltip(Host.ToAs(AsTooltip.Text(Localize(tip))), at.X, at.Y, at.Width, at.Height);
    }
}
