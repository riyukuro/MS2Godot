using System;
using System.Numerics;

namespace Ms2.Formats.World;

/// <summary>
/// The square of the world the client's sun shadow covers (MS2ShadowClickGenerator::HandleCameraFollowDirectionalLight @0x141509e60,
/// ms2shadowclickgenerator.cpp:597-674), and when ours uses it (game/scripts/Field.cs PlaceSunBox, engine patch 0111). The client's
/// shadow camera is orthographic, half size 2000, on a 2048 map (the light flat's SizeHint). What a view shows outside of the map is
/// lit: the PCFShadowMap fragment gives 1 there, with no ramp (StandardMaterialNodeLibraryFragments.xml:2049).
/// </summary>
public static class SunShadowBox
{
    /// <summary>The client's half size in world units.</summary>
    public const float ClientHalf = 2000f;
    /// <summary>How far the square lies ahead of the camera's target, along the view with its height dropped.</summary>
    public const float Ahead = 1500f;
    /// <summary>The map's side in texels.</summary>
    public const int Atlas = 2048;
    /// <summary>The client's texel, 1.953 units.</summary>
    public const float ClientTexel = 2f * ClientHalf / Atlas;
    /// <summary>Half the width of the client's filter in texels: its 4 x 4 taps weigh (1 - frac, 1, 1, frac) a side, a box of 3. The
    /// engine's box is no wider either.</summary>
    public const float FilterTexels = 1.5f;
    /// <summary>Half the width of the client's filter in world units.</summary>
    public const float FilterHalf = FilterTexels * ClientTexel;

    /// <summary>Not the client's: over the last units inside the square the shadow fades out, where the client's stops at a line. It is
    /// short because the ground on screen reaches near the border: with 200 units 1.5 % of Tria's pixels, turned 180 degrees, lose shadow
    /// that the line keeps (tests/SunBoxShotsCheck.cs).</summary>
    public const float Fade = 40f;
    /// <summary>How far the square's centre goes before it is placed again; the engine puts it on whole texels anyway.</summary>
    public const float Step = 32f;
    /// <summary>Not the client's: an eye farther from the target than this many times <see cref="FarthestEye"/> (a wider zoom range
    /// option, a camera path or a local camera that stands far off) shows more ground than the square covers and takes the map
    /// fitted to the view. It gets the square back at the farthest eye itself, so a camera at the limit does not swap maps.</summary>
    public const float LeaveEye = 1.1f;

    /// <summary>
    /// Whether the client's sun shadow follows the camera's target in this camera mode (CameraMgr::FUN_140af0d80, camera.cpp:1641: the
    /// mode's vfunc_2 is false): the follow (2), local (0x10), home (0x11), boss (0x12) and look-center (0x13) cameras. In a fly-by
    /// (3), lock (4), action (5) or tool camera (6) HandleDirectionalLight (@0x1415095b0) fits the map to the casters instead.
    /// </summary>
    public static bool FollowsTarget(int cameraMode) => cameraMode is 2 or >= 0x10 and <= 0x13;

    /// <summary>The square's centre in Godot axes (y up): the target pushed along the view direction with its height dropped. As in
    /// the client the rest is not made longer again, so the push is short when the camera looks down.</summary>
    public static Vector3 Center(Vector3 target, Vector3 viewDirection) =>
        target + new Vector3(viewDirection.X, 0f, viewDirection.Z) * Ahead;

    /// <summary>The follow camera's eye distance from its target at the field's farthest zoom, the extra distance included
    /// (<see cref="TargetCameraZoom.Place"/>), without the option for a wider range.</summary>
    public static float FarthestEye(FieldCamera setting, float extraDistance)
    {
        float d = setting.Distance + extraDistance, up = d * MathF.Cos(setting.VAngleDeg * (MathF.PI / 180f)) + MathF.Abs(setting.ZoomOutHeightOffset);
        return MathF.Sqrt(d * d + up * up);
    }

    /// <summary>Whether an eye this far from the target keeps (<paramref name="on"/>) or takes the square.</summary>
    public static bool Reaches(bool on, float eyeDistance, float farthestEye) =>
        eyeDistance <= farthestEye * (on ? LeaveEye : 1.02f);
}
