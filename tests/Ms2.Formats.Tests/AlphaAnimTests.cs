using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The NiAlphaController a mesh's NiMaterialProperty carries (NifModel ReadAlphaController).</summary>
[DataFixture]
public class AlphaAnimTests
{
    const string Archive = "Resource/Model/Map";

    static (PackSet, NifSpec) Env() => NifEnv.Open();

    /// <summary>
    /// The workstone's glow plane has material alpha 0 and a looping alpha controller over 0..1.67 s whose Bezier keys
    /// flash to 1 at 0.13 s and back to 0 by 0.33 s. Its body meshes have no controller.
    /// </summary>
    [Test]
    [GameData]
    public void WorkstonePlaneFlashes()
    {
        var (packs, spec) = Env();
        var md = ModelData.Load(NifFile.Load(spec, packs.Read(Archive, "ugc/indoor/ugc_in_funct_workstone_c01.nif")));
        var plane = md.Meshes.Single(m => m.FileName == "Plane");
        Assert.That(plane.MaterialAlpha, Is.EqualTo(0f));
        var a = plane.AlphaAnim;
        Assert.That(a, Is.Not.Null);
        Assert.That(a.KeyType, Is.EqualTo(2));
        Assert.That(a.Start, Is.EqualTo(0f));
        Assert.That(a.Stop, Is.EqualTo(1.6666667f).Within(1e-5));
        Assert.That(a.Frequency, Is.EqualTo(1f));
        Assert.That(a.Phase, Is.EqualTo(0f));
        Assert.That(a.Times, Is.EqualTo(new[] { 0f, 0.1f, 0.13333334f, 0.33333334f, 1.6666667f }).Within(1e-5));
        Assert.That(a.Values, Is.EqualTo(new[] { 0f, 0f, 1f, 0f, 0f }).Within(1e-5));
        Assert.That(a.InTans, Has.Length.EqualTo(5));
        Assert.That(a.OutTans, Has.Length.EqualTo(5));
        TestContext.WriteLine("in " + string.Join(" ", a.InTans) + " out " + string.Join(" ", a.OutTans));
        Assert.That(md.Meshes.Where(m => m.FileName != "Plane").Select(m => m.AlphaAnim), Is.All.Null);
    }

    /// <summary>The bank's glass sweep: alpha 0 between two 0.6 flashes, at 1.77 s and 3.5 s of a 4.33 s loop.</summary>
    [Test]
    [GameData]
    public void BankSweepFlashesTwice()
    {
        var (packs, spec) = Env();
        var md = ModelData.Load(NifFile.Load(spec, packs.Read(Archive, "tria/field/tr_fi_struc_bank_a01.nif")));
        var a = md.Meshes.Single(m => m.FileName == "Object01").AlphaAnim;
        Assert.That(a, Is.Not.Null);
        Assert.That(a.Stop, Is.EqualTo(4.3333335f).Within(1e-5));
        Assert.That(a.Values, Is.EqualTo(new[] { 0f, 0f, 0.6f, 0f, 0f, 0.6f, 0f, 0f }).Within(1e-5));
    }

    /// <summary>The library's sphere has an alpha property but no alpha controller.</summary>
    [Test]
    [GameData]
    public void LibrarySphereHasNoController()
    {
        var (packs, spec) = Env();
        var md = ModelData.Load(NifFile.Load(spec, packs.Read(Archive, "tria/field/tr_fi_struc_library_a01.nif")));
        Assert.That(md.Meshes.Single(m => m.FileName == "Sphere").AlphaAnim, Is.Null);
    }

    static AlphaAnim Anim(int type, float[] t, float[] v, float[] inT = null, float[] outT = null,
        float start = 0, float stop = 4, float freq = 1, float phase = 0) => new()
    {
        KeyType = type, Times = t, Values = v, InTans = inT, OutTans = outT, Start = start, Stop = stop, Frequency = freq, Phase = phase,
    };

    /// <summary>The value the shaders run (<see cref="FloatAnim.At"/>, ms2_alpha_anim's alpha_anim()): looped over start..stop,
    /// the end values outside the keys, linear between them.</summary>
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

    /// <summary>The shader's lookup of a baked curve (ms2_alpha_anim's n &gt; 8 branch): the controller time clamped into the
    /// first..last key, then the linear filter between the two nearest samples at the texel centres.</summary>
    static float CurveAt(AlphaAnim a, float[] curve, float time)
    {
        float span = a.Stop - a.Start;
        float t = span == 0f ? a.Start : a.Start + (a.Frequency * time + a.Phase - a.Start - span * MathF.Floor((a.Frequency * time + a.Phase - a.Start) / span));
        float u = Math.Clamp((t - a.Times[0]) / MathF.Max(a.Times[^1] - a.Times[0], 1e-6f), 0f, 1f) * (curve.Length - 1);
        int i = Math.Min((int)u, curve.Length - 2);
        return curve[i] + (curve[i + 1] - curve[i]) * (u - i);
    }

    /// <summary>A controller past the uniform arrays goes as its keys sampled from the first key to the last, both ends on a
    /// sample: the curve gives the keys' values on the keys and between them.</summary>
    [Test]
    public void ACurvePastTheShaderKeysSamplesItsKeysEndToEnd()
    {
        var t = Enumerable.Range(0, 20).Select(i => 1f + i * 0.25f).ToArray();
        var v = t.Select((_, i) => i % 2 == 0 ? 0f : 1f).ToArray();
        var a = Anim(1, t, v, stop: 7f);
        var c = a.Curve();
        Assert.That(c, Has.Length.EqualTo(AlphaAnim.CurveSamples));
        Assert.That(c[0], Is.EqualTo(v[0]));
        Assert.That(c[^1], Is.EqualTo(v[^1]));
        foreach (float time in new[] { 0.3f, 1.1f, 2.6f, 3.37f, 5.9f, 6.5f, 8.6f })
            Assert.That(CurveAt(a, c, time), Is.EqualTo(a.At(time)).Within(0.05), $"t {time}");
    }

    /// <summary>The Kerning traffic signal: the red lens (6 Bezier keys) is lit 0-1.0 s and 5.667-12 s of its 12 s loop, the
    /// green lens (38 keys, past the uniform arrays) in between: steady to 3.8 s, then blinking; its baked curve gives the
    /// same as its keys and keeps the blinks.</summary>
    [Test]
    [GameData]
    public void KerningSignalLensesTakeTurns()
    {
        var (packs, spec) = Env();
        var md = ModelData.Load(NifFile.Load(spec, packs.Read(Archive, "kerningcity/field/ke_fi_prop_signal_a01.nif")));
        var anims = md.Meshes.Where(m => m.AlphaAnim != null).Select(m => m.AlphaAnim).ToList();
        foreach (var m in md.Meshes.Where(m => m.AlphaAnim != null))
            TestContext.WriteLine($"{m.FileName}: {m.AlphaAnim.Times.Length} keys type {m.AlphaAnim.KeyType} span {m.AlphaAnim.Start}-{m.AlphaAnim.Stop} alpha {m.MaterialAlpha}");
        var red = anims.Single(a => a.Times.Length <= AlphaAnim.ShaderKeys);
        var green = anims.Single(a => a.Times.Length > AlphaAnim.ShaderKeys);
        Assert.That(green.Times, Has.Length.EqualTo(38));
        Assert.That(red.Stop, Is.EqualTo(12f).Within(1e-4));
        Assert.That(green.Stop, Is.EqualTo(12f).Within(1e-4));
        var curve = green.Curve();
        // the lens switches within a frame of keys, so a sample's width (12 s / 1023, 12 ms) moves a switch by up to that
        float d = (green.Times[^1] - green.Times[0]) / (curve.Length - 1);
        for (float time = 0f; time < 24f; time += 0.05f)
        {
            float lo = Math.Min(green.At(time - d), Math.Min(green.At(time), green.At(time + d)));
            float hi = Math.Max(green.At(time - d), Math.Max(green.At(time), green.At(time + d)));
            Assert.That(CurveAt(green, curve, time), Is.InRange(lo - 0.02f, hi + 0.02f), $"green curve at {time}");
        }
        foreach (float time in new[] { 0.5f, 0.9f, 6f, 8f, 11.9f, 12.5f })
        {
            Assert.That(red.At(time), Is.GreaterThan(0.5f), $"red lit at {time}");
            Assert.That(green.At(time), Is.LessThan(0.1f), $"green dark at {time}");
        }
        foreach (float time in new[] { 1.5f, 2f, 3.4f, 3.7f, 15.4f })
        {
            Assert.That(green.At(time), Is.GreaterThan(0.5f), $"green lit at {time}");
            Assert.That(red.At(time), Is.LessThan(0.1f), $"red dark at {time}");
        }
        // then the green lens blinks, faster and faster, 3.8-5.667 s, the red one still dark
        int flips = 0;
        for (float time = 3.8f; time < 5.6f; time += 0.005f)
        {
            Assert.That(red.At(time), Is.LessThan(0.1f), $"red dark at {time}");
            if ((CurveAt(green, curve, time) > 0.5f) != (CurveAt(green, curve, time + 0.005f) > 0.5f)) flips++;
        }
        Assert.That(flips, Is.GreaterThanOrEqualTo(28), "the green lens's blinks through its curve");
    }
}
