namespace Ms2.Ui;

/// <summary>
/// Where the camera looks while the own pc has a construction guide. CGuideObject::vfunc_127 (@0x1410a1780,
/// cubecraft_1.cpp:457-462) runs when the own guide is made: MyPC::FocusConstructionGuideCamera (@0x14152a360,
/// mypc.cpp:3800-3821) sets CameraMgr's target to the guide, SetTarget(guide, 0) in the follow mode (mode type 2) and
/// SetTarget(guide, 1) in any other. CGuideObject::vfunc_128 (@0x1410a17d0, :465-473) runs when it goes: only while the
/// camera's target is still that guide, MyPC::FUN_14152a700 (@0x14152a700, mypc.cpp:3823-3858) sets the target back to the
/// own pc the same way. <see cref="Tick"/> is asked each frame with the guide the own pc holds now and says which of the two
/// happens; a guide replaced by another goes first, the new one is focused on the next frame.
/// STILL-OPEN: the guide camera's zoom (FUN_140af9b40 with ConstructionGuideCamDistance, the follow mode's zoom velocity
/// ConstructionGuideCamZoomVelocity and m_bc), the fly-by back to the pc (duration = distance / ConstructionGuideCamVelocity)
/// and WorldService m_ae0 (FUN_141bdb5a0).
/// </summary>
public sealed class GuideCameraFocus
{
    /// <summary>The follow camera's mode type (CTargetCameraMode).</summary>
    public const int FollowModeType = 2;

    public enum Step { None, Focus, Return }

    object focused;

    /// <summary>The guide the camera was turned to, null for none.</summary>
    public object Focused => focused;

    /// <summary>
    /// One frame: <paramref name="guide"/> the own pc's construction guide now (null for none), <paramref name="targetIsGuide"/>
    /// whether the camera's target is still the focused guide, <paramref name="modeType"/> the camera mode's type.
    /// <paramref name="snap"/> is SetTarget's second argument for the step: false in the follow mode, true in any other.
    /// </summary>
    public Step Tick(object guide, bool targetIsGuide, int modeType, out bool snap)
    {
        snap = modeType != FollowModeType;
        if (focused != null && !ReferenceEquals(guide, focused))
        {
            focused = null;
            return targetIsGuide ? Step.Return : Step.None;
        }
        if (guide != null && focused == null)
        {
            focused = guide;
            return Step.Focus;
        }
        return Step.None;
    }

    /// <summary>No guide focused (a field left with the guide gone and the camera rebuilt).</summary>
    public void Clear() => focused = null;
}
