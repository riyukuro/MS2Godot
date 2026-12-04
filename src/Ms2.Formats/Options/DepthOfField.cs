namespace Ms2.Formats.Options;

/// <summary>
/// The client's depth of field (DepthOfFieldRenderStep, step 4, postprocessingservice.cpp:548-628; postprocessing.fxo Dof_*
/// techniques). CDepthOfFieldManager::Initialize (@0x141177fa0, depthoffieldmanager.cpp:56-79) turns the step on or off from
/// the graphic option advancedEffect (m_b1a, gameoptionstruct.cpp:1983-1986) and nothing else turns it on: SetAdvancedEffect
/// (@0x14125e4c0) has no caller, so the option comes only from GameOption.xml and is off by default. The camera only gives
/// the range (FUN_1411780e0, gfRange and gfNearZ); the effect file's defaults are 250 / 18000 and gfNearZ 250, and
/// SetEnabled sets gfStrength to 1.5 / 1.5 either way.
/// The step, on the 8-bit gamma scene after the bloom and before the outline:
///  1. Dof_DownSample: the scene at quarter size, one linear tap at each quarter texel's centre (the middle 2x2 of its 4x4 block);
///  2. Dof_HorzBlur / Dof_VertBlur: 15 linear taps at 0, +-0.5 .. +-3.5 quarter texels with <see cref="BlurWeights"/>;
///  3. Dof_DepthBlurMask: the depth texture into a full-size mask (<see cref="Mask"/>); a pixel with depth 0 (nothing drawn)
///     is killed and keeps the click's black clear;
///  4. Dof_DepthBlurHorzFore / Dof_DepthBlurVertFore: the mask spread over 15 point taps at -7 .. 7 texels, the largest
///     weighted tap times <see cref="ForeScale"/> (<see cref="Fore"/>), so a near blur's edge widens over the sharp ground;
///  5. Dof_DepthOfField: scene to the blurred scene by the mask (<see cref="Final"/>).
/// The depth texture holds the projected position's z before the divide (MS2DepthMaterial, the PositionToDepth node), which
/// with the field camera's 10 / 100000 planes is the view depth less 10 (<see cref="ClientDepth"/>).
/// </summary>
public static class DepthOfField
{
    /// <summary>gfRange's effect file default and the follow mode's range (camera.cpp:2183, FUN_140af7ef0 / FUN_140af7e90).</summary>
    public const float DefaultNear = 250f, DefaultFar = 18000f;
    /// <summary>gfStrength as SetEnabled sets it (depthoffieldmanager.cpp:69-79).</summary>
    public const float Strength = 1.5f;
    /// <summary>The mask's far fade: (depth - far) * 0.0005 over 2000 units (Dof_DepthBlurMask ps, c1.x = far + 2000).</summary>
    public const float FarFade = 2000f;
    /// <summary>The fore blur's scale, 1 / BlurWeights[0] (Dof_DepthBlurHorzFore ps).</summary>
    public const float ForeScale = 7.42951f;

    /// <summary>The 15-tap weights by |tap|: the blur's taps 0, 0.5 .. 3.5 texels and the fore blur's 0 .. 7 texels.</summary>
    public static readonly float[] BlurWeights =
        { 0.134598f, 0.127325f, 0.107778f, 0.081638f, 0.055335f, 0.0335624f, 0.0182159f, 0.00884695f };

    /// <summary>On only with the graphic option advancedEffect.</summary>
    public static bool Enabled(GameOption.Graphic g) => g != null && g.AdvancedEffect;

    /// <summary>The value the client's depth texture holds for a view depth: z of a D3D perspective before the divide.</summary>
    public static float ClientDepth(float viewDepth, float zNear, float zFar) => (viewDepth - zNear) * zFar / (zFar - zNear);

    /// <summary>Dof_DepthBlurMask for a depth-texture value (gfNearZ = <paramref name="near"/>): the near blur 1 - d / near,
    /// the far fade from far to far + 2000, full past it, each times the strength, clamped by the 8-bit target. A depth of 0
    /// (no geometry) gives 0.</summary>
    public static float Mask(float d, float near, float far)
    {
        if (d == 0) return 0;
        float m = 0;
        if (d <= near) m += (1f - d / near) * Strength;
        if (d >= far && d <= far + FarFade) m += Math.Clamp((d - far) / FarFade, 0f, 1f) * Strength;
        if (d >= far + FarFade) m += Strength;
        return Math.Clamp(m, 0f, 1f);
    }

    /// <summary>The fore blur at one texel: <paramref name="taps"/> are the mask at -7 .. 7 texels (15 values); the largest
    /// weighted tap times <see cref="ForeScale"/>, clamped by the 8-bit target.</summary>
    public static float Fore(ReadOnlySpan<float> taps)
    {
        float m = 0;
        for (int i = 0; i < 15; i++) m = Math.Max(m, taps[i] * BlurWeights[Math.Abs(i - 7)]);
        return Math.Clamp(m * ForeScale, 0f, 1f);
    }

    /// <summary>Dof_DepthOfField: the scene colour to the blurred one by the mask.</summary>
    public static float Final(float scene, float blurred, float mask) => scene + (blurred - scene) * mask;
}
