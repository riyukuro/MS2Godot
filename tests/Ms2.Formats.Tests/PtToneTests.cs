using System;
using Ms2Godot;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The path traced frame's camera (game/scripts/PtTone.cs): Godot's AgX curve on grey values, as the engine's
/// tonemap.glsl and environment_get_tonemap_parameters work it out.</summary>
public class PtToneTests
{
    [Test]
    public void CurveKeepsMidGreyAndReachesWhiteAtWhite()
    {
        Assert.That(PtTone.Grey(0.18f), Is.EqualTo(0.18f).Within(1e-4f), "the crossover maps to itself");
        Assert.That(PtTone.Grey(PtTone.White), Is.EqualTo(1f).Within(1e-4f), "white maps to the output's white");
        Assert.That(PtTone.Grey(PtTone.White * 4), Is.EqualTo(1f), "above white stays white, never past it");
        Assert.That(PtTone.Grey(0f), Is.EqualTo(0f));
    }

    [Test]
    public void CurveRisesEverywhereAndRollsOffHighlights()
    {
        float last = -1f;
        for (float x = 0f; x <= PtTone.White; x += 0.01f)
        {
            float y = PtTone.Grey(x);
            Assert.That(y, Is.GreaterThanOrEqualTo(last), $"rises at {x}");
            last = y;
        }
        // a value the raster frame clips (linear 1 and 4 both show white there) keeps headroom under the curve
        Assert.That(PtTone.Grey(1f), Is.LessThan(0.65f));
        Assert.That(PtTone.Grey(4f), Is.GreaterThan(PtTone.Grey(1f)) & Is.LessThan(1f));
    }

    [Test]
    public void CurveParametersMatchTheEngine()
    {
        // environment_get_tonemap_parameters: toe_a = (1/0.18 - 1) * 0.18^contrast, slope from the toe's
        // derivative at the crossover, w = (white - 0.18)^2 / 0.82 * slope
        var (c, toeA, slope, w) = PtTone.Curve();
        float t = MathF.Pow(0.18f, c), ta = (1f / 0.18f - 1f) * t, s = c * MathF.Pow(0.18f, c - 1f) * ta / ((t + ta) * (t + ta));
        Assert.That(toeA, Is.EqualTo(ta).Within(1e-6f));
        Assert.That(slope, Is.EqualTo(s).Within(1e-6f));
        Assert.That(w, Is.EqualTo((PtTone.White - 0.18f) * (PtTone.White - 0.18f) / 0.82f * s).Within(1e-3f));
        if (c == 1f) Assert.That(slope, Is.EqualTo(0.82f).Within(1e-5f), "contrast 1: the toe's slope at the crossover");
    }
}
