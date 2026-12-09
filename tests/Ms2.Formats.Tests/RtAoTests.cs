using System;
using Ms2Godot;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The ray traced ambient occlusion's pure parts (game/scripts/RtAoMath.cs): what a field builds for the ray traced
/// options, the occlusion's reach in world units and its look limits, and the temporal and spatial filter steps the pass's
/// shaders follow.</summary>
public class RtAoTests
{
    [Test]
    public void BothOptionsOffBuildNoStructure()
    {
        Assert.That(RtGate.Gathers(false, false), Is.False, "no ray traced option: no caster set, no top-level structure");
        Assert.That(RtGate.Gathers(true, false), Is.True, "the sun shadow alone");
        Assert.That(RtGate.Gathers(false, true), Is.True, "the ambient occlusion alone builds the structure itself");
        Assert.That(RtGate.Gathers(true, true), Is.True, "both share one");
    }

    [Test]
    public void OcclusionNeedsOptionAndRayQueryOnly()
    {
        Assert.That(RtGate.AoActive(false, true), Is.False, "option off");
        Assert.That(RtGate.AoActive(true, false), Is.False, "no ray query on the device");
        Assert.That(RtGate.AoActive(true, true), Is.True, "the sun's shadow map plays no part");
    }

    /// <summary>With the option off the device is not asked (the off path costs nothing, not even the cached probe).</summary>
    [Test]
    public void OptionOffAsksTheDeviceNothing()
    {
        int asked = 0;
        bool Ask() { asked++; return true; }
        Assert.That(RtGate.AoActive(false, Ask), Is.False);
        Assert.That(asked, Is.Zero, "option off: no device query");
        Assert.That(RtGate.AoActive(true, Ask), Is.True);
        Assert.That(asked, Is.EqualTo(1));
    }

    /// <summary>The rays reach about a metre: under a block, over half of one. A hit darkens by its distance, fully at the
    /// surface, nothing at the radius and beyond.</summary>
    [Test]
    public void RadiusIsShortInWorldUnits()
    {
        Assert.That(RtAoMath.Radius, Is.EqualTo(120f));
        Assert.That(RtAoMath.Radius, Is.GreaterThanOrEqualTo(0.5f * RtAoMath.Block).And.LessThan(RtAoMath.Block));
        Assert.That(RtAoMath.RayOcclusion(0f), Is.EqualTo(1f));
        Assert.That(RtAoMath.RayOcclusion(60f), Is.EqualTo(0.25f).Within(1e-6f), "half the radius: a quarter");
        Assert.That(RtAoMath.RayOcclusion(119f), Is.LessThan(0.001f));
        Assert.That(RtAoMath.RayOcclusion(120f), Is.EqualTo(0f), "a ray that hits nothing reports the radius");
        Assert.That(RtAoMath.RayOcclusion(300f), Is.EqualTo(0f), "a wall two blocks off does not darken");
        Assert.That(RtAoMath.BodyReach, Is.LessThanOrEqualTo(RtAoMath.Block), "a character darkens the ground near it only");
    }

    /// <summary>Open ground (no ray hits) and the far scenery keep their ambient light; only near occluders take some away,
    /// never all of it.</summary>
    [Test]
    public void OpenGroundAndFarSceneryUnchanged()
    {
        foreach (float d in new[] { 10f, 500f, 1500f, 2000f, 2500f, 9000f })
            Assert.That(RtAoMath.Ambient(1f, d), Is.EqualTo(1f), $"open at depth {d}");
        Assert.That(RtAoMath.Ambient(0f, 100f), Is.EqualTo(1f - RtAoMath.Strength).Within(1e-6f), "a closed corner, near");
        Assert.That(RtAoMath.Ambient(0f, 100f), Is.GreaterThan(0f), "never black");
        Assert.That(RtAoMath.Ambient(0f, 2000f), Is.EqualTo(1f - RtAoMath.Strength * 0.5f).Within(1e-6f), "half faded");
        Assert.That(RtAoMath.Ambient(0f, RtAoMath.FadeEnd), Is.EqualTo(1f), "faded out");
        Assert.That(RtAoMath.Ambient(0.5f, 100f), Is.GreaterThan(RtAoMath.Ambient(0f, 100f)).And.LessThan(1f));
        // the filtered factor: a few percent (tile seams, a stray grazing hit) is open ground, deeper occlusion stays
        Assert.That(RtAoMath.Open(1f), Is.EqualTo(1f));
        Assert.That(RtAoMath.Open(0.98f), Is.EqualTo(1f), "2% is open");
        Assert.That(RtAoMath.Open(RtAoMath.OpenAbove), Is.EqualTo(1f));
        Assert.That(RtAoMath.Open(RtAoMath.OpenAbove - 0.001f), Is.EqualTo(1f).Within(0.002f), "continuous at the edge");
        Assert.That(RtAoMath.Open(0.5f), Is.LessThan(0.52f).And.GreaterThan(0.5f));
        Assert.That(RtAoMath.Open(0f), Is.EqualTo(0f));
    }

    [Test]
    public void TemporalStepAveragesAndRestarts()
    {
        var (m, c) = RtAoMath.Blend(0.2f, 9f, 0.9f, accepted: false);
        Assert.That((m, c), Is.EqualTo((0.9f, 1f)), "a rejected history restarts at the sample");
        (m, c) = RtAoMath.Blend(0.9f, 1f, 0.3f, accepted: true);
        Assert.That(c, Is.EqualTo(2f));
        Assert.That(m, Is.EqualTo(0.6f).Within(1e-6f), "two frames: their mean");
        // alternating samples settle at their mean; the count stops at the longest history
        m = 1f; c = 1f;
        for (int i = 0; i < 200; i++) (m, c) = RtAoMath.Blend(m, c, i % 2 == 0 ? 0.2f : 0.6f, true);
        Assert.That(c, Is.EqualTo(RtAoMath.MaxHistory));
        Assert.That(m, Is.EqualTo(0.4f).Within(0.02f));
        // past the cap a change reaches the mean at 1 / MaxHistory a frame
        (m, _) = RtAoMath.Blend(0.4f, RtAoMath.MaxHistory, 1f, true);
        Assert.That(m, Is.EqualTo(0.4f + 0.6f / RtAoMath.MaxHistory).Within(1e-6f));
    }

    [Test]
    public void HistoryKeptOnTheSameSurfaceOnly()
    {
        Assert.That(RtAoMath.Accept(1000f, 1000f), Is.True);
        Assert.That(RtAoMath.Accept(1000f, 1020f), Is.True, "within 2% + 4 units");
        Assert.That(RtAoMath.Accept(1000f, 1030f), Is.False, "another surface behind");
        Assert.That(RtAoMath.Accept(1000f, 900f), Is.False, "a character moved in front");
        Assert.That(RtAoMath.Accept(1000f, 0f), Is.False, "the sky had no history");
        Assert.That(RtAoMath.Accept(50f, 52f), Is.True, "the slack near the camera");
    }

    [Test]
    public void SpatialTapsStayOnTheSurface()
    {
        Assert.That(RtAoMath.TapWeight(1000f, 1000f, 0f), Is.EqualTo(1f));
        Assert.That(RtAoMath.TapWeight(1000f, 1000f, 1f), Is.LessThan(1f).And.GreaterThan(0.5f));
        Assert.That(RtAoMath.TapWeight(1000f, 1000f, 2f), Is.LessThan(RtAoMath.TapWeight(1000f, 1000f, 1f)));
        float tol = 2f * (RtAoMath.DepthTolerance * 1000f + RtAoMath.DepthSlack);
        Assert.That(RtAoMath.TapWeight(1000f, 1000f + tol, 0f), Is.EqualTo(0f), "a tap on another surface");
        Assert.That(RtAoMath.TapWeight(1000f, 1000f - tol * 0.5f, 0f), Is.EqualTo(0.5f).Within(1e-5f));
        Assert.That(RtAoMath.TapWeight(1000f, 0f, 0f), Is.EqualTo(0f), "a sky tap");
    }

    [Test]
    public void CosineRaysCoverTheHemisphere()
    {
        for (float u1 = 0f; u1 < 1f; u1 += 0.125f)
            for (float u2 = 0f; u2 < 1f; u2 += 0.125f)
            {
                var (x, y, z) = RtAoMath.Cosine(u1, u2);
                Assert.That(x * x + y * y + z * z, Is.EqualTo(1f).Within(1e-5f));
                Assert.That(z, Is.GreaterThan(0f), "above the surface");
            }
        // cosine weighted: the mean of z over a uniform grid of u1 is 2/3
        double sum = 0;
        int n = 4096;
        for (int i = 0; i < n; i++) sum += RtAoMath.Cosine((i + 0.5f) / n, 0f).z;
        Assert.That(sum / n, Is.EqualTo(2.0 / 3.0).Within(1e-3));
    }

    /// <summary>A character's capsule darkens the ground at its feet, less with distance, nothing past its reach or on a
    /// surface facing away.</summary>
    [Test]
    public void CharacterCapsuleGroundsNearOnly()
    {
        float r = 15f;
        Assert.That(RtAoMath.Body(r, r, 1f), Is.EqualTo(RtAoMath.BodyStrength), "touching, facing it");
        Assert.That(RtAoMath.Body(r + 20f, r, 1f), Is.LessThan(RtAoMath.Body(r, r, 1f)).And.GreaterThan(0f));
        Assert.That(RtAoMath.Body(r + RtAoMath.BodyReach, r, 1f), Is.EqualTo(0f));
        Assert.That(RtAoMath.Body(r + 2f * RtAoMath.BodyReach, r, 1f), Is.EqualTo(0f));
        Assert.That(RtAoMath.Body(r, r, -0.5f), Is.EqualTo(0f), "facing away");
        Assert.That(RtAoMath.Body(r, 0f, 1f), Is.EqualTo(0f), "no capsule");
        // the capsule of a model box: upright through its centre, a quarter of the mean horizontal extent wide
        var (cx, cy, cz, cr, h) = RtAoMath.Capsule(-30f, 0f, -20f, 30f, 180f, 20f);
        Assert.That((cx, cy, cz), Is.EqualTo((0f, 90f, 0f)));
        Assert.That(h, Is.EqualTo(90f));
        Assert.That(cr, Is.EqualTo(12.5f));
        Assert.That(RtAoMath.Capsule(0f, 0f, 0f, 400f, 10f, 400f).radius, Is.EqualTo(5f), "no wider than half the height");
    }
}
