using System;

namespace Ms2Godot;

/// <summary>
/// The path traced frame's camera: a filmic tonemap, Godot's AgX (the engine's tonemap.glsl
/// tonemap_agx with the allenwp curve, its parameters as RendererEnvironmentStorage::environment_get_tonemap_parameters
/// works them out). The traced light has no upper bound (a lamp a metre off lights a wall many times the client's white),
/// where the raster frame is the client's 8-bit target; the curve rolls the highlights off to white instead of clipping
/// them. Raster frames never use it. PtEncode applies it to the traced light before the sRGB encode and the fog;
/// this class is the one place the curve's settings live.
/// </summary>
public static class PtTone
{
    /// <summary>The curve's contrast (Environment.TonemapAgxContrast): Godot's default, Blender's look.</summary>
    public const float Contrast = 1.25f;

    /// <summary>The linear value the curve takes to white (Environment.TonemapWhite): a lamp's hot spot reaches white only
    /// this many times above mid grey's 0.18 crossover.</summary>
    public const float White = 12f;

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
}
