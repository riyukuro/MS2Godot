using Godot;

namespace Ms2Godot.Ui;

/// <summary>State reads for the live harness's trigger step (MS2_LIVE_COMBAT_STEP trigger:); nothing here changes the game.</summary>
public partial class HudScene
{
    /// <summary>Whether the minimap shows the trigger mark of <paramref name="id"/>; null without the minimap, or without such a mark.</summary>
    public bool? MinimapTriggerMarkScripted(int id) => minimapSide?.TriggerMarkShown(id);
}
