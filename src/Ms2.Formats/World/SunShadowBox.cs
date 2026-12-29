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
    /// <summary>The widest border, for a square that does not hold what the view shows (low quality, or a card with no larger map): long,
    /// so that no line is seen.</summary>
    public const float LongFade = 600f;
    /// <summary>How far the square's centre goes before it is placed again; the engine puts it on whole texels anyway.</summary>
    public const float Step = 32f;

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

    /// <summary>What lies this near the border is not in full shadow: the fade, the filter's reach, and the texel the engine puts the
    /// centre on, both of them on a map of half the side.</summary>
    public const float Margin = Fade + 2f * (FilterHalf + ClientTexel);
    /// <summary>The map grows to no more than this many texels a side.</summary>
    public const int LargestAtlas = 8192;

    /// <summary>A smaller map is taken when it has been enough for this long.</summary>
    public const ulong SmallerAfterMs = 2000;

    /// <summary>How deep the view is looked at with a shadow range of <paramref name="range"/> for an eye this far from its target.</summary>
    public static float Deepest(float range, float eyeDistance) => MathF.Max(range, eyeDistance + 3000f);

    /// <summary>The shadow range that holds the farthest seen piece, if it is nearer than <paramref name="deepest"/>: the engine's
    /// shadow gets weaker over the last fifth of its range. No shorter than <paramref name="range"/>.</summary>
    public static float RangeFor(float range, float deepest, float farthest) =>
        Math.Clamp(MathF.Ceiling(farthest / (0.8f * 250f)) * 250f, range, deepest);

    /// <summary>The half size of the square a map of this side covers with the client's texel.</summary>
    public static float HalfOf(int atlas) => atlas * (ClientTexel / 2f);

    /// <summary>What is always held: this far around the camera's target.</summary>
    public const float Around = 300f;

    /// <summary>What the square must hold: the seen ground, and the target (in the light's axes) with some room around it. The target
    /// stands on things the grid does not have (a moving platform, a vehicle), and may stand behind a wall in front of the eye.</summary>
    public static SeenArea Needed(SeenArea seen, Vector2 target)
    {
        seen.Add(target - new Vector2(Around));
        seen.Add(target + new Vector2(Around));
        return seen;
    }

    /// <summary>The map that covers what the view shows with the client's texel: its own, or two or four times that a side. The
    /// engine rounds any other side up to a power of two: the texel would be finer than asked for, and the filter narrower.</summary>
    public static int AtlasFor(in SeenArea seen, int largest = LargestAtlas)
    {
        float need = seen.Any ? MathF.Max(seen.Size.X, seen.Size.Y) + 2f * Margin : 0f;
        int atlas = Atlas;
        while (2f * HalfOf(atlas) < need && atlas * 2 <= largest) atlas *= 2;
        return atlas;
    }

    /// <summary>Whether a square with this centre and half size holds what the view shows, its border off.</summary>
    public static bool Holds(Vector2 center, in SeenArea seen, float half)
    {
        float inner = half - Margin + 0.1f;
        return seen.Min.X >= center.X - inner && seen.Min.Y >= center.Y - inner && seen.Max.X <= center.X + inner && seen.Max.Y <= center.Y + inner;
    }

    /// <summary>The border of a square with this centre: <see cref="Fade"/> while it holds what the view shows, and wider the more it
    /// leaves out, up to <see cref="LongFade"/>. It grows bit by bit, so that a turning camera shows no switch.</summary>
    public static float FadeFor(Vector2 center, in SeenArea seen, float half)
    {
        if (!seen.Any) return Fade;
        float inner = half - Margin;
        Vector2 past = Vector2.Max(seen.Max - center, center - seen.Min) - new Vector2(inner);
        return Math.Clamp(Fade + MathF.Max(past.X, past.Y), Fade, LongFade);
    }

    /// <summary>The centre of a square of this half size, along the light's axes: the client's, moved no more than it takes to hold
    /// what the view shows. Where that is wider than the square, it stays within it.</summary>
    public static Vector2 Place(Vector2 clients, in SeenArea seen, float half)
    {
        if (!seen.Any) return clients;
        Vector2 a = seen.Max + new Vector2(Margin - half), b = seen.Min - new Vector2(Margin - half);
        return Vector2.Clamp(clients, Vector2.Min(a, b), Vector2.Max(a, b));
    }
}
