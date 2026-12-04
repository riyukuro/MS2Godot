
namespace Ms2Godot.Ui;

public partial class HudScene
{
    /// <summary>The scripted live run's game menu click (MS2_LIVE_COMBAT_STEP pvpmode:menuarena): the entry's name goes through the
    /// movie's callback, like a click on it. False when the menu is not built or has no such entry.</summary>
    public bool GameMenuClickScripted(string entryName) => gameMenu != null && gameMenu.OnCallback(entryName, System.Array.Empty<object>());

    /// <summary>Whether the game menu listed entry <paramref name="id"/> at its last build.</summary>
    public bool GameMenuListed(int id) => gameMenu != null && gameMenu.Listed.Contains(id);
}
