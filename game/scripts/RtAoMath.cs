using System;

namespace Ms2Godot;

/// <summary>
/// What a field builds for the ray traced options: the caster set (and so the top-level structure) when either the sun
/// shadow or the ambient occlusion traces, the sun's static shadow map rows left out only when the sun shadow traces.
/// </summary>
public static class RtGate
{
    /// <summary>The field gathers the static casters into a structure: some option traces.</summary>
    public static bool Gathers(bool sunTraced, bool aoTraced) => sunTraced || aoTraced;

    /// <summary>The ambient occlusion runs: the option on and a device with ray queries (the sun's map plays no part).</summary>
    public static bool AoActive(bool option, bool rayQuery) => option && rayQuery;

    /// <summary>The same with the device asked only when the option is on: the off path asks nothing.</summary>
    public static bool AoActive(bool option, Func<bool> rayQuery) => option && rayQuery();
}

/// <summary>
/// The ray traced ambient occlusion's numbers (RtAoPass's shaders take them as defines) and the CPU form of its filter
/// steps, which the shaders follow line for line. Distances are MS2 world units (a field block is 150 on a side, a
/// character about one block tall).
/// </summary>
public static class RtAoMath
{
    /// <summary>The edge of a field block, in world units.</summary>
    public const float Block = 150f;

    /// <summary>How far an occlusion ray reaches: 0.8 of a block (about a metre). Only what is that near darkens the
    /// ambient light, so a corner, the ground under a prop or a wall's foot darkens and open ground stays as it is.</summary>
    public const float Radius = 0.8f * Block;

    /// <summary>Rays a half-resolution pixel each frame (about one a full pixel), cosine weighted over the hemisphere.</summary>
    public const int Rays = 4;

    /// <summary>The temporal filter's longest history: a pixel averages at most this many frames (Rays times as many rays).</summary>
    public const int MaxHistory = 16;

    /// <summary>A reprojected history sample is the same surface when its view depth is within this share of the expected
    /// depth plus <see cref="DepthSlack"/> units; otherwise the history restarts (a surface that a moving character or the
    /// camera uncovered).</summary>
    public const float DepthTolerance = 0.02f, DepthSlack = 4f;

    /// <summary>The occlusion fades out between these view depths (none past the end: far scenery keeps its ambient light).</summary>
    public const float FadeStart = 1500f, FadeEnd = 2500f;

    /// <summary>The share of a fully occluded pixel's ambient light that is taken away (1 = all of it).</summary>
    public const float Strength = 0.85f;

    /// <summary>A character's capsule: at most this share of the ambient light under it is taken away, and its occlusion
    /// ends <see cref="BodyReach"/> units past the capsule's surface.</summary>
    public const float BodyStrength = 0.6f, BodyReach = 0.5f * Block;

    /// <summary>A filtered occlusion factor at or above this is open: the seams of tiled ground and a stray grazing hit
    /// darken a few percent, and the ground away from walls and props must keep all its light.</summary>
    public const float OpenAbove = 0.97f;

    /// <summary>Characters traced as capsules at most (the nearest to the camera).</summary>
    public const int BodySlots = 64;

    /// <summary>The temporal step: the history's mean and count after adding this frame's <paramref name="sample"/>;
    /// a rejected history (<paramref name="accepted"/> false) restarts at the sample.</summary>
    public static (float mean, float count) Blend(float history, float historyCount, float sample, bool accepted)
    {
        if (!accepted) return (sample, 1f);
        float count = Math.Min(historyCount + 1f, MaxHistory);
        return (history + (sample - history) / count, count);
    }

    /// <summary>The reprojected history is the same surface: its stored view depth against the depth this frame's surface
    /// had in the previous view.</summary>
    public static bool Accept(float expectedDepth, float historyDepth) =>
        historyDepth > 0f && Math.Abs(historyDepth - expectedDepth) < DepthTolerance * expectedDepth + DepthSlack;

    /// <summary>A tap's weight in the depth-aware blur and upsample: 1 at the same depth, falling to 0 at twice the reject
    /// tolerance, times a gaussian of the tap's distance in half-resolution pixels.</summary>
    public static float TapWeight(float depth, float tapDepth, float pixels)
    {
        if (tapDepth <= 0f) return 0f;
        float tol = 2f * (DepthTolerance * depth + DepthSlack);
        float wd = Math.Max(0f, 1f - Math.Abs(tapDepth - depth) / tol);
        return wd * MathF.Exp(-pixels * pixels / 2.88f);   // sigma 1.2 half pixels
    }

    /// <summary>The filtered ambient factor after the open dead zone: 1 from <see cref="OpenAbove"/> up, below it scaled so the
    /// step stays continuous (0 stays 0).</summary>
    public static float Open(float ambient) => ambient >= OpenAbove ? 1f : ambient / OpenAbove;

    /// <summary>The occlusion's fade with view depth: 1 = full, 0 = none.</summary>
    public static float Fade(float depth) => 1f - SmoothStep(FadeStart, FadeEnd, depth);

    /// <summary>The ambient factor of a traced pixel: <paramref name="open"/> is the mean over its rays of 1 minus
    /// <see cref="RayOcclusion"/> (1: nothing within the radius).</summary>
    public static float Ambient(float open, float depth) => 1f - Strength * (1f - open) * Fade(depth);

    /// <summary>How much one ray that hits at distance <paramref name="t"/> (world units) occludes: 1 at the surface, falling
    /// as (1 - t / Radius)^2 to 0 at <see cref="Radius"/> and beyond, so contact distances darken and the far end of the
    /// radius hardly does. A ray that hits nothing has t = Radius.</summary>
    public static float RayOcclusion(float t)
    {
        float h = 1f - Math.Clamp(t / Radius, 0f, 1f);
        return h * h;
    }

    /// <summary>The cosine-weighted direction of a ray in the surface's frame (z along the normal) from two numbers in [0, 1).</summary>
    public static (float x, float y, float z) Cosine(float u1, float u2)
    {
        float r = MathF.Sqrt(u1), phi = 2f * MathF.PI * u2;
        return (r * MathF.Cos(phi), r * MathF.Sin(phi), MathF.Sqrt(Math.Max(0f, 1f - u1)));
    }

    /// <summary>A character capsule's occlusion at a surface point: <paramref name="dist"/> from the point to the capsule's
    /// axis segment, <paramref name="facing"/> the cosine between the surface normal and the direction to that segment point.
    /// The point's ambient light is multiplied by 1 minus this.</summary>
    public static float Body(float dist, float radius, float facing)
    {
        if (radius <= 0f || dist >= radius + BodyReach) return 0f;
        float k = radius / Math.Max(dist, radius);
        float fall = 1f - SmoothStep(radius, radius + BodyReach, dist);
        return BodyStrength * Math.Max(facing, 0f) * k * k * fall;
    }

    /// <summary>A character's capsule from its model box: centred on the box, upright, as tall as the box, its radius a quarter
    /// of the box's mean horizontal extent (arms and weapons widen a box well beyond the body), no more than half the height.</summary>
    public static (float cx, float cy, float cz, float radius, float halfHeight) Capsule(float minX, float minY, float minZ, float maxX, float maxY, float maxZ)
    {
        float h = Math.Max(maxY - minY, 0f) * 0.5f;
        float w = (Math.Max(maxX - minX, 0f) + Math.Max(maxZ - minZ, 0f)) * 0.5f;
        float r = Math.Min(w * 0.25f, h);
        return ((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, (minZ + maxZ) * 0.5f, r, h);
    }

    static float SmoothStep(float a, float b, float x)
    {
        float t = Math.Clamp((x - a) / (b - a), 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
