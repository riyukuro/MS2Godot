using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>Dialogs whose model the HUD makes over its own local player (HudScene.NewModel(hudModel)): the minimap's riding
/// listener and the system lines' $MyPCName.</summary>
public partial class HudTests
{
    /// <summary>UpdatePlayerVisibility (uiminimapentity.cpp:2395-2408) on OnLoadComplete and on the riding status event
    /// (vfunc_oa0_20, :1695-1698): the HUD's ride-off reaches the minimap, whose model is made over the HUD's.</summary>
    [Test, GameData]
    public void TheMinimapHearsTheHudsRideOff()
    {
        var hud = Model();
        var model = new UiModel(hud.Tables, hud) { Keys = hud.Keys };      // HudScene.NewModel(hudModel)
        UiFixture.Apply(model);
        hud.HasLocalPlayer = true;
        hud.Player.Riding = true;
        hud.Player.Ridee = new RideeRow(99910090, 1, true, false, true, false, false);   // hidePCInfo 1
        var (c, h) = NpcMinimap(model: model);
        Assert.That(c.PlayersVisible, Is.False, "loaded while riding a mount that hides the player info");
        hud.Player.Riding = false;                          // HudScene.OnOwnRide(null): the HUD's model, then its event
        hud.Player.Ridee = null;
        hud.Notify(StatusEvent.Riding);
        Assert.That(c.PlayersVisible, Is.True, "the ride-off shows the players again");
        Assert.That(h.RT.Errors, Is.Empty);
    }
}
