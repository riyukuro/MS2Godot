namespace Ms2.Formats.Options;

/// <summary>
/// What the camera option block (<see cref="GameOption.Camera"/>) does to the field camera. The client reads the block in
/// three places: the field's camera fov (WorldService::FUN_141bcfc50), the follow camera's loose (CameraFinalLoose,
/// CameraCurrentLoose and CameraUpdateLoose scaled by the camera speed step) and the background transparency switch
/// (BGTransparencyMgr::SetUserFlags). The option page's save (CGameOptionCamera::vfunc_10 @0x141248f10,
/// gameoption.cpp:501-535) applies all three at once; the field load applies them again from the stored block
/// (CameraMgr::FUN_140aeb070 camera.cpp:906-925, CameraMgr::FUN_140aec4c0 camera.cpp:1823-1856, MyPC::vfunc_10
/// mypc.cpp:1001-1002).
/// </summary>
public static class CameraOptions
{
    /// <summary>The farthest the fov step scales the field fov down and up (FUN_141bcfc50, worldservice_1.cpp:5820-5823).</summary>
    public const float MinFovScale = 0.7f, MaxFovScale = 1.3f;

    /// <summary>The fov the client uses with no field loaded (FUN_141bcfc50, worldservice_1.cpp:5826).</summary>
    public const float NoFieldFov = 40f;

    /// <summary>GetCameraFovStep (@0x14125b6e0): the mouse mode's step while the mouse controller is in its mode
    /// (CMouseController::HasMode), else the keyboard camera's.</summary>
    public static int FovStep(GameOption.Camera c, bool mouseMode) => mouseMode ? c.CameraFovStepMouseMode : c.CameraFovStep;

    /// <summary>WorldService::FUN_141bcfc50 (@0x141bcfc50, worldservice_1.cpp:5815-5827): the field's camera fov
    /// (CFieldDataCli m_1f4, &lt;fov value&gt;) times the fov step / 100 held to 0.7 .. 1.3, in float as the client.</summary>
    public static float Fov(float fieldFov, GameOption.Camera c, bool mouseMode)
    {
        float f = FovStep(c, mouseMode) / 100.0f;
        if (f < MinFovScale) f = MinFovScale;
        if (MaxFovScale < f) f = MaxFovScale;
        return fieldFov * f;
    }

    /// <summary>WorldService::FUN_141bcfc50 on the loaded field: <see cref="Fov(float, GameOption.Camera, bool)"/> of its camera
    /// fov, and <see cref="NoFieldFov"/> unscaled with no field data (worldservice_1.cpp:5817, 5826).</summary>
    public static float FieldFov(World.FieldData field, GameOption.Camera c, bool mouseMode) =>
        field == null ? NoFieldFov : Fov(field.Camera.FovDeg, c, mouseMode);

    /// <summary>The camera speed step as the loose constants' scale: m_n04 / 100 (gameoption.cpp:513; camera.cpp:1838).</summary>
    public static float LooseScale(GameOption.Camera c) => c.CameraLooseStep / 100.0f;

    /// <summary>BGTransparencyMgr::SetUserFlags's argument: the block's first byte, bgTransparency (gameoption.cpp:534,
    /// mypc.cpp:1001-1002).</summary>
    public static int TransparencyUserFlags(GameOption.Camera c) => c.BgTransparency ? 1 : 0;
}
