using System.Collections.Generic;

namespace Ms2Godot.World;

/// <summary>
/// The camera side of the guide's SequenceCamera action (guideaction.cpp:1154-1202, CGuideActionSequenceCamera vfunc_3 to vfunc_5)
/// over a field's trigger objects: CameraMgr::GetModeType (the free, home or trigger camera's mode type, 2 the follow mode),
/// CTriggerService::FUN_141863460 (the camera reset, <see cref="FieldTriggers.ResetCamera"/>) and
/// CTriggerService::QueueCameraSteps(ids, 1) (<see cref="FieldTriggers.QueueCameraSteps"/> with the end step; the client's
/// guide asks for it, the Trigger packet's own byte decides for the server's steps).
/// Without a field (no triggers) the mode reads 2, as an idle camera manager does: the action is done at once and holds no limit.
/// </summary>
public sealed class GuideCameraPort
{
    readonly FieldTriggers triggers;
    readonly System.Func<int> modeType;
    readonly System.Action<float> reset;

    public GuideCameraPort(FieldTriggers triggers, System.Func<int> modeType, System.Action<float> reset = null)
    {
        this.triggers = triggers;
        this.modeType = modeType;
        this.reset = reset;
    }

    /// <summary>CameraMgr::GetModeType; 2 (the follow mode) without a field.</summary>
    public int ModeType => triggers == null ? TriggerCamera.Target : modeType?.Invoke() ?? TriggerCamera.Target;

    public void Reset(float seconds)
    {
        if (reset != null) reset(seconds);
        else triggers?.ResetCamera(seconds);
    }

    public void QueueSteps(IReadOnlyList<int> ids) => triggers?.QueueCameraSteps(ids, true);
}
