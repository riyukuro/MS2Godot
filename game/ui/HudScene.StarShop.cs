namespace Ms2Godot.Ui;

/// <summary>
/// IsStarPointEventActive (meratmarketbasketinfo.cpp:2574) for the HUD movies: the player's star point flag follows the session's
/// star shop event (the token pocket and upper HUD star line, the npc shop's star products, the Meret Market's star shop button).
/// </summary>
public partial class HudScene
{
    Action unwatchStarShop;

    /// <summary>Once per scene: the flag now and at every star shop event change.</summary>
    void WatchStarShop()
    {
        if (unwatchStarShop != null || hudModel == null || Ms2Godot.Net.LiveSession.Instance is not { } live) return;
        var value = live.StarShop;
        Action changed = () => { if (hudModel != null) hudModel.Player.StarPointEvent = value.Active; };
        value.Changed += changed;
        unwatchStarShop = () => { value.Changed -= changed; unwatchStarShop = null; };
        changed();
    }
}
