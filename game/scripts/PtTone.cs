using System;

namespace Ms2Godot;

/// <summary>
/// The path traced frame's camera: a fixed exposure per field and a filmic tonemap, Godot's AgX (the engine's tonemap.glsl
/// tonemap_agx with the allenwp curve, its parameters as RendererEnvironmentStorage::environment_get_tonemap_parameters
/// works them out). The traced light has no upper bound (a lamp a metre off lights a wall many times the client's white),
/// where the raster frame is the client's 8-bit target; the curve rolls the highlights off to white instead of clipping
/// them, and the exposure places the field's sunlit ground where the raster frame has it. Raster frames never use it.
/// PtEncode applies both to the traced light before the sRGB encode and the fog (<see cref="Glsl"/> is its curve); this
/// class is the one place the rule and the curve's settings live.
/// </summary>
public static class PtTone
{
    /// <summary>The curve's contrast (Environment.TonemapAgxContrast; Godot's default 1.25, Blender's look,
    /// scene/resources/environment.h:120 at the 4.8 tag): at 1 the toe lifts each colour's dim channels and pales the
    /// palette (frames lose 6 to 20% of their saturation, hair turns pastel); 1.15 keeps the client palette's saturation
    /// within a few percent of the raster frame.</summary>
    public const float Contrast = 1.15f;

    /// <summary>The linear value the curve takes to white (Environment.TonemapAgxWhite; Godot's default 16.29, Blender's
    /// white, scene/resources/environment.h:119 at the 4.8 tag): a traced value of 16.29 after the exposure encodes to 1.
    /// The engine's own value: a lower white (12) changes no measured frame, since the curves part by under 0.01 below 4
    /// and few traced values reach past that.</summary>
    public const float White = 16.29f;

    /// <summary>The albedo of the surface the exposure keeps: a mid grey texture (0.18 linear) on the field's lit floor
    /// shows the raster value. A brighter key pushes the exposure to its bound on sunlit fields and washes the frame out.</summary>
    public const float KeyAlbedo = 0.18f;

    /// <summary>The exposure's bounds (a field with no light at all, or a white-hot one, keeps a usable camera).</summary>
    public const float MinExposure = 0.5f, MaxExposure = 4f;

    // the curve's crossover (the engine's awp_crossover_point) and the output's white (SDR: 1); the shader below writes
    // the shoulder's span, output white less the crossover, as its literal 0.82
    const float Crossover = 0.18f, OutputMax = 1f;

    /// <summary>
    /// The curve as PtEncode's shader runs it: Godot's tonemap_agx and allenwp_curve (tonemap.glsl at the 4.8 tag, SDR:
    /// output white 1), the same matrices and constants, the curve's four parameters passed in (<see cref="Curve()"/>).
    /// The inset takes Rec. 709 to Rec. 2020 with the AgX inset, the curve runs per channel, the outset goes back to
    /// Rec. 709. The engine clamps negative input before the call; this does it first thing.
    /// </summary>
    public const string Glsl = @"
// Godot's AgX (tonemap.glsl tonemap_agx, allenwp_curve; SDR, output white 1): Rec. 709 to Rec. 2020 with the AgX inset,
// the curve per channel (contrast, toe_a, slope, w: PtTone.Curve), the outset back to Rec. 709
vec3 agx(vec3 x, float contrast, float toe_a, float slope, float w) {
	const mat3 inset = mat3(
			0.544814746488245, 0.140416948464053, 0.0888104196149096,
			0.373787398372697, 0.754137554567394, 0.178871756420858,
			0.0813978551390581, 0.105445496968552, 0.732317823964232);
	const mat3 outset = mat3(
			1.96488741169489, -0.299313364904742, -0.164352742528393,
			-0.855988495690215, 1.32639796461980, -0.238183969428088,
			-0.108898916004672, -0.0270845997150571, 1.40253671195648);
	x = inset * max(x, vec3(0.0));
	vec3 s = x - 0.18;
	vec3 ss = slope * s;
	s = ss * (1.0 + s / w) / (1.0 + ss / 0.82) + 0.18;
	vec3 t = pow(x, vec3(contrast));
	t = t / (t + toe_a);
	return outset * min(mix(s, t, lessThan(x, vec3(0.18))), vec3(1.0));
}
";

    /// <summary>The curve's parameters at <see cref="Contrast"/> and <see cref="White"/>: (contrast, toe_a, slope, w), the
    /// engine's tonemapper_params.</summary>
    public static (float Contrast, float ToeA, float Slope, float W) Curve() => Curve(Contrast, White);

    /// <summary>The curve's parameters at any contrast and white, as environment_get_tonemap_parameters works them out:
    /// toe_a puts the toe through the crossover, slope is the toe's derivative there, w sets where the shoulder reaches
    /// white.</summary>
    public static (float Contrast, float ToeA, float Slope, float W) Curve(float contrast, float white)
    {
        float c = contrast, shoulderMax = OutputMax - Crossover;
        float toeA = (1f / Crossover - 1f) * MathF.Pow(Crossover, c);
        float denom = MathF.Pow(Crossover, c) + toeA;
        float slope = c * MathF.Pow(Crossover, c - 1f) * toeA / (denom * denom);
        float w = (white - Crossover) * (white - Crossover) / shoulderMax * slope;
        return (c, toeA, slope, w);
    }

    /// <summary>The curve on a grey value: AgX's inset and outset matrices keep grey grey (their rows sum to 1), so a grey
    /// input goes through the curve alone.</summary>
    public static float Grey(float x) => Grey(x, Contrast, White);

    /// <summary>The curve on a grey value at any contrast and white (allenwp_curve with the output clamp).</summary>
    public static float Grey(float x, float contrast, float white)
    {
        var (c, toeA, slope, w) = Curve(contrast, white);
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
