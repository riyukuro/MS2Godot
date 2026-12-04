using Godot;
using Ms2.Formats.World;

namespace Ms2Godot.Ui;

// The camera modes' zoom actions read as held keys (CTargetCameraMode::vfunc_9 targetcameramode.cpp:322-325 and
// CHomeCameraMode::vfunc_9 homecameramode.cpp:321-324: Unk_PCMove::IsActionKeyDown(300008 / 300009)).
public partial class HudScene
{
    /// <summary>
    /// Each frame: the keys the key table binds to the zoom in and zoom out actions, read like any own key (IsActionKeyDown gives
    /// nothing while a text field has the focus or under a field move's loading screen, <see cref="CompactActionDown"/>), handed to
    /// the field's camera, which takes them with the wheel as one axis. 0 B/frame.
    /// </summary>
    void TickCameraZoomKeys()
    {
        var f = field ?? Field.Active;
        if (hudModel == null || f == null || !IsInstanceValid(f)) return;
        f.HoldZoom(CompactActionDown(CameraZoomInput.ZoomInAction), CompactActionDown(CameraZoomInput.ZoomOutAction));
    }

    /// <summary>Whether a key the key table binds to the action is held, for the live run's scripted key press (the same read as any own key).</summary>
    public bool ActionHeld(long action) => CompactActionDown(action);

    /// <summary>The key ids the key table binds to the action with the Godot key each maps to, for the live run's log.</summary>
    public string ActionKeysText(long action) => hudModel?.Keys == null ? "no key table"
        : string.Join(", ", hudModel.Keys.KeysOfAction(action).Select(id => $"0x{id:x} -> {GodotKeyOfId(id)?.ToString() ?? "none"}"));

    /// <summary>The physical key the key table binds to the zoom in (or out) action, for the live run's scripted key press; null when none is bound.</summary>
    public Key? ZoomKey(bool zoomIn)
    {
        if (hudModel?.Keys == null) return null;
        foreach (int dik in hudModel.Keys.KeysOfAction(zoomIn ? CameraZoomInput.ZoomInAction : CameraZoomInput.ZoomOutAction))
            if (GodotKeyOfId(dik) is { } g) return g;
        return null;
    }
}
