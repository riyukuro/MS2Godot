using System;

namespace Ms2Godot;

/// <summary>
/// The path traced frame's camera: a fixed exposure per field and a filmic tonemap, Godot's AgX (the engine's tonemap.glsl
/// tonemap_agx with the allenwp curve, its parameters as RendererEnvironmentStorage::environment_get_tonemap_parameters
/// works them out). The traced light has no upper bound (a lamp a metre off lights a wall many times the client's white),
/// where the raster frame is the client's 8-bit target; the curve rolls the highlights off to white instead of clipping
/// them, and the exposure places the field's sunlit ground where the raster frame has it. Raster frames never use it.
/// PtEncode applies both to the traced light before the sRGB encode and the fog; this class is the one place the rule
/// and the curve's settings live.
/// </summary>
public static class PtTone
{
    /// <summary>The curve's contrast (Environment.TonemapAgxContrast; Godot's default 1.25, Blender's look): at 1 the toe
    /// lifts each colour's dim channels and pales the palette (frames lose 6 to 20% of their saturation, hair turns pastel);
    /// 1.15 keeps the client palette's saturation within a few percent of the raster frame.</summary>
    public const float Contrast = 1.15f;

    /// <summary>The linear value the curve takes to white (Environment.TonemapWhite): a lamp's hot spot reaches white only
    /// this many times above mid grey's 0.18 crossover.</summary>
    public const float White = 12f;

    /// <summary>The albedo of the surface the exposure keeps: a mid grey texture (0.18 linear) on the field's lit floor
    /// shows the raster value. A brighter key pushes the exposure to its bound on sunlit fields and washes the frame out.</summary>
    public const float KeyAlbedo = 0.18f;

    /// <summary>The exposure's bounds (a field with no light at all, or a white-hot one, keeps a usable camera).</summary>
    public const float MinExposure = 0.5f, MaxExposure = 4f;

    // the curve's crossover (the engine's awp_crossover_point) and the output's white (SDR: 1)
    const float Crossover = 0.18f, OutputMax = 1f;

    /// <summary>The curve's parameters: (contrast, toe_a, slope, w), the engine's tonemapper_params.</summary>
    public static (float Contrast, float ToeA, float Slope, float W) Curve()
    {
        float c = Contrast, shoulderMax = OutputMax - Crossover;
        float toeA = (1f / Crossover - 1f) * MathF.Pow(Crossover, c);
        float denom = MathF.Pow(Crossover, c) + toeA;
        float slope = c * MathF.Pow(Crossover, c - 1f) * toeA / (denom * denom);
        float w = (White - Crossover) * (White - Crossover) / shoulderMax * slope;
        return (c, toeA, slope, w);
    }

    /// <summary>The curve on a grey value: AgX's inset and outset matrices keep grey grey (their rows sum to 1), so a grey
    /// input goes through the curve alone.</summary>
    public static float Grey(float x)
    {
        var (c, toeA, slope, w) = Curve();
        x = MathF.Max(x, 0f);
        if (x < Crossover)
        {
            float t = MathF.Pow(x, c);
            return t / (t + toeA);
        }
        float s = x - Crossover, ss = slope * s;
        return MathF.Min(ss * (1f + s / w) / (1f + ss / (OutputMax - Crossover)) + Crossover, OutputMax);
    }

    /// <summary>The grey input the curve takes to <paramref name="y"/> (bisection; the curve rises everywhere).</summary>
    public static float GreyInverse(float y)
    {
        if (y <= 0f) return 0f;
        float lo = 0f, hi = White;
        if (Grey(hi) <= y) return hi;
        for (int i = 0; i < 40; i++)
        {
            float m = 0.5f * (lo + hi);
            if (Grey(m) < y) lo = m; else hi = m;
        }
        return 0.5f * (lo + hi);
    }

    /// <summary>
    /// The field's exposure from its light (the values Field.PtLight fits the traced sun to): <paramref name="floorLin"/>
    /// is the client's lit floor in linear light (ambient + sun on an up-facing face, or the ambient alone at night), so a
    /// surface of <see cref="KeyAlbedo"/> there leaves the curve at its raster value. The rule takes the field's sun and
    /// ambient only, so a later per-field term (a dark map's own key) goes here.
    /// </summary>
    public static float Exposure(float floorLin)
    {
        float key = KeyAlbedo * floorLin;
        if (!(key > 1e-5f)) return 1f;
        return Math.Clamp(GreyInverse(MathF.Min(key, 0.95f * OutputMax)) / key, MinExposure, MaxExposure);
    }
}
