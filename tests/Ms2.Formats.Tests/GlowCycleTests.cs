using System.Collections.Generic;
using System.Linq;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pixels;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The path tracer's light of a glowing object whose glowing parts fade on their alpha controllers
/// (<see cref="NightLamps.GlowCycle"/>) and the controller value the shaders run (<see cref="FloatAnim.At"/>).</summary>
[DataFixture]
public class GlowCycleTests
{
    static AlphaAnim Anim(int type, float[] t, float[] v, float[] inT = null, float[] outT = null,
        float start = 0, float stop = 4, float freq = 1, float phase = 0) => new()
    {
        KeyType = type, Times = t, Values = v, InTans = inT, OutTans = outT, Start = start, Stop = stop, Frequency = freq, Phase = phase,
    };

    [Test]
    public void ControllerValueLoopsHoldsItsEndsAndInterpolates()
    {
        var a = Anim(1, new[] { 1f, 2f, 3f }, new[] { 0f, 1f, 0.5f });
        Assert.That(a.At(0.5f), Is.EqualTo(0f), "before the first key: its value");
        Assert.That(a.At(1.5f), Is.EqualTo(0.5f).Within(1e-6), "linear between keys");
        Assert.That(a.At(2.5f), Is.EqualTo(0.75f).Within(1e-6));
        Assert.That(a.At(3.5f), Is.EqualTo(0.5f), "past the last key: its value");
        Assert.That(a.At(5.5f), Is.EqualTo(0.5f).Within(1e-6), "looped over start..stop");
        Assert.That(a.At(-1.5f), Is.EqualTo(0.75f).Within(1e-6), "a negative time wraps as GLSL mod");
        var f = Anim(1, new[] { 1f, 2f, 3f }, new[] { 0f, 1f, 0.5f }, freq: 2, phase: 1);
        Assert.That(f.At(0.25f), Is.EqualTo(0.5f).Within(1e-6), "freq * t + phase");
        var held = Anim(1, new[] { 1f, 2f }, new[] { 0.2f, 0.8f }, start: 1.5f, stop: 1.5f);
        Assert.That(held.At(123f), Is.EqualTo(0.5f).Within(1e-6), "an empty span holds the start");
    }

    [Test]
    public void BezierKeysUseTheFirstKeysOutAndTheNextKeysInTangent()
    {
        // p 0, q 1, dp (key 0's OutTan) 2, dq (key 1's InTan) 0.5: the cubic p + (dp + (A + B u) u) u
        var a = Anim(2, new[] { 0f, 1f }, new[] { 0f, 1f }, inT: new[] { 9f, 0.5f }, outT: new[] { 2f, 9f });
        float A = 3f * 1f - (0.5f + 2f * 2f), B = 2f + 0.5f - 2f;
        foreach (float u in new[] { 0.25f, 0.5f, 0.75f })
            Assert.That(a.At(u), Is.EqualTo((2f + (A + B * u) * u) * u).Within(1e-6), $"u {u}");
        Assert.That(a.At(1f), Is.EqualTo(1f).Within(1e-6));
    }

    [Test]
    public void AControllerPastTheShaderKeysIsNotShown()
    {
        Assert.That(Anim(1, new float[8], new float[8]).Shown, Is.True);
        Assert.That(Anim(1, new float[9], new float[9]).Shown, Is.False);
        Assert.That(Anim(1, new float[0], new float[0]).Shown, Is.False);
    }

    static ModelMesh Part(AlphaAnim anim, float alpha) => new() { AlphaAnim = anim, MaterialAlpha = alpha, Bound = new[] { 0f, 0f, 0f, 2f } };

    [Test]
    public void TheLightIsTheLitPartsColourAndNoneWhenAllAreDark()
    {
        GlowTexels.Result red = new(1f, 0.1f, 0.1f, 0.5f), green = new(0.1f, 1f, 0.2f, 0.5f);
        var blink = Anim(1, new[] { 0f, 1f, 1.001f, 2f, 2.001f, 4f }, new[] { 1f, 1f, 0f, 0f, 1f, 1f });
        var redPart = Part(blink, 1f);
        var greenPart = Part(null, 0f);   // no controller: its material alpha, 0
        var c = NightLamps.GlowCycle.Of(new List<(ModelMesh, GlowTexels.Result, float)>
        {
            (redPart, red, NightLamps.GlowWeight(redPart, red)), (greenPart, green, NightLamps.GlowWeight(greenPart, green)),
        }, frozen: false);
        Assert.That(c, Is.Not.Null);
        var rgb = new float[3];
        c.ColourAt(0.5f, rgb);
        Assert.That(rgb, Is.EqualTo(NightLamps.GlowColour(red)).Within(1e-5), "the red part lit alone: its own colour");
        c.ColourAt(1.5f, rgb);
        Assert.That(rgb, Is.EqualTo(new float[3]), "both dark: no light");
        c.ColourAt(4.5f, rgb);
        Assert.That(rgb, Is.EqualTo(NightLamps.GlowColour(red)).Within(1e-5), "looped back to lit");

        var bothLit = NightLamps.GlowCycle.Of(new List<(ModelMesh, GlowTexels.Result, float)>
        {
            (redPart, red, 1f), (Part(null, 1f), green, 1f),
        }, frozen: false);
        bothLit.ColourAt(0.5f, rgb);
        var r = NightLamps.GlowColour(red); var g = NightLamps.GlowColour(green);
        Assert.That(rgb, Is.EqualTo(new[] { (r[0] + g[0]) / 2, (r[1] + g[1]) / 2, (r[2] + g[2]) / 2 }).Within(1e-5), "both lit: their mean");
    }

    [Test]
    public void WithoutAShownControllerThereIsNoCycle()
    {
        GlowTexels.Result lit = new(1f, 0.1f, 0.1f, 0.5f);
        var many = Anim(1, new float[9], new float[9]);
        Assert.That(NightLamps.GlowCycle.Of(new List<(ModelMesh, GlowTexels.Result, float)> { (Part(null, 1f), lit, 1f) }, false), Is.Null);
        Assert.That(NightLamps.GlowCycle.Of(new List<(ModelMesh, GlowTexels.Result, float)> { (Part(many, 0f), lit, 1f) }, false), Is.Null);
    }

    /// <summary>
    /// Kerning's traffic signal (ke_fi_prop_signal_a01): its red lens fades on a 6-key Bezier alpha controller over a 12 s
    /// loop, lit to 1 s and again from 5.67 s; its green lens's controller has 38 keys, more than the shaders run, so the
    /// field shows that lens at its material alpha 0. The light the path tracer gives the signal is the red lens's colour
    /// while that lens is lit and none while it is dark; the parts' mean colour (the raster night light's, and the path
    /// tracer's before) mixes the green lens in.
    /// </summary>
    [Test]
    [GameData]
    public void KerningSignalLightFollowsItsLitLens()
    {
        var (packs, spec) = NifEnv.Open();
        var md = ModelData.Load(NifFile.Load(spec, packs.Read(NightGlow.Archive, "kerningcity/field/ke_fi_prop_signal_a01.nif")));
        var parts = new List<(ModelMesh, GlowTexels.Result, float)>();
        double r = 0, g = 0, b = 0, wsum = 0;
        foreach (var m in md.Meshes)
        {
            if (m.Bound == null || NightGlow.LightTexture(m) is not var (tex, alpha)) continue;
            if (NightGlowTests.Texels(packs, tex, alpha) is not { } lit || !NightLamps.Glows(lit)) continue;
            float w = NightLamps.GlowWeight(m, lit);
            parts.Add((m, lit, w));
            r += w * lit.R; g += w * lit.G; b += w * lit.B; wsum += w;
            TestContext.WriteLine($"{m.FileName} {tex} lit {lit.R:0.000},{lit.G:0.000},{lit.B:0.000} share {lit.Share:0.000} alpha {m.MaterialAlpha}"
                + $" keys {m.AlphaAnim?.Times.Length ?? 0} shown {m.AlphaAnim?.Shown ?? false}");
        }
        Assert.That(parts, Has.Count.EqualTo(2), "the two lenses");
        var red = parts.Single(p => p.Item1.AlphaAnim is { Shown: true });
        var green = parts.Single(p => p.Item1.AlphaAnim is { Shown: false });
        Assert.That(red.Item1.AlphaAnim.Stop, Is.EqualTo(12f).Within(1e-4));
        Assert.That(green.Item1.MaterialAlpha, Is.EqualTo(0f));

        var cycle = NightLamps.GlowCycle.Of(parts, frozen: false);
        Assert.That(cycle, Is.Not.Null);
        var redColour = NightLamps.GlowColour(red.Item2);
        Assert.That(redColour[0], Is.GreaterThan(1.5f * redColour[1]).And.GreaterThan(1.5f * redColour[2]), "the red lens's light is red");
        var rgb = new float[3];
        foreach (float t in new[] { 0.5f, 0.95f, 5.7f, 8f, 11.9f, 12.5f, 20f })
        {
            cycle.ColourAt(t, rgb);
            Assert.That(rgb, Is.EqualTo(redColour).Within(1e-3), $"lit at {t} s: the red lens's colour");
        }
        foreach (float t in new[] { 1.05f, 2f, 3f, 4.5f, 5.6f, 13.5f })
        {
            cycle.ColourAt(t, rgb);
            Assert.That(rgb.Max(), Is.LessThan(1e-3f), $"dark at {t} s: no light");
        }
        var mean = NightLamps.GlowColour(new((float)(r / wsum), (float)(g / wsum), (float)(b / wsum), parts.Max(p => p.Item2.Share)));
        TestContext.WriteLine($"mean {string.Join(",", mean.Select(x => x.ToString("0.000")))} red {string.Join(",", redColour.Select(x => x.ToString("0.000")))}");
        Assert.That(mean[1], Is.GreaterThan(0.5f * mean[0]), "the mean colour mixes the green lens in");
    }
}
