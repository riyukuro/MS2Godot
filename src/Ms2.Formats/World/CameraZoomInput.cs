namespace Ms2.Formats.World;

/// <summary>
/// The zoom axis the target and home camera modes read each frame (CTargetCameraMode::vfunc_9 targetcameramode.cpp:322-325,
/// CHomeCameraMode::vfunc_9 homecameramode.cpp:321-324): action 300008 held is +1 (zoom in), else 300009 held is -1, else 0.
/// The wheel is one of the keys bound to those actions, so a wheel notch and a held key arrive as the same axis; zoom in wins.
/// </summary>
public static class CameraZoomInput
{
    /// <summary>The key table's zoom in action (300008) and zoom out action (300009).</summary>
    public const long ZoomInAction = 300008, ZoomOutAction = 300009;

    /// <summary>The axis from the wheel's notch this frame (+1 in, -1 out, 0 none) and the held actions.</summary>
    public static int Axis(int wheel, bool zoomInHeld, bool zoomOutHeld)
        => wheel > 0 || zoomInHeld ? 1 : wheel < 0 || zoomOutHeld ? -1 : 0;
}
