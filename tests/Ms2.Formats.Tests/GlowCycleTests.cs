using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.Pixels;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The path tracer's light of a glowing object whose lit parts fade on their alpha controllers
/// (<see cref="NightLamps.GlowCycle"/>).</summary>
[DataFixture]
public class GlowCycleTests
{
    static AlphaAnim Anim(float[] t, float[] v) => new() { KeyType = 1, Times = t, Values = v, Start = 0, Stop = 4, Frequency = 1 };

    [Test]
    public void TheLightIsWhatTheLitPartsEmitAndNoneWhenAllAreDark()
    {
        float[] red = { 0.9f, 0.05f, 0.05f }, green = { 0.05f, 0.8f, 0.1f };
        // lit 0-1 s and 2-4 s of a 4 s loop
        var blink = Anim(new[] { 0f, 1f, 1.001f, 2f, 2.001f, 4f }, new[] { 1f, 1f, 0f, 0f, 1f, 1f });
        var c = NightLamps.GlowCycle.Of(new NightLamps.GlowCycle.Part[]
        {
            new(red, 3f, blink, 1f),
            new(green, 1f, null, 0f),   // no controller: its material alpha, 0
        }, frozen: false);
        Assert.That(c, Is.Not.Null);
        var rgb = new float[3];
        c.EmitAt(0.5f, rgb);
        Assert.That(rgb, Is.EqualTo(new[] { red[0] * 0.75f, red[1] * 0.75f, red[2] * 0.75f }).Within(1e-5),
            "the red part lit alone: its emission over every part's surface");
        c.EmitAt(1.5f, rgb);
        Assert.That(rgb, Is.EqualTo(new float[3]), "both dark: no light");
        c.EmitAt(4.5f, rgb);
        Assert.That(rgb[0], Is.EqualTo(red[0] * 0.75f).Within(1e-5), "looped back to lit");

        var both = NightLamps.GlowCycle.Of(new NightLamps.GlowCycle.Part[] { new(red, 1f, blink, 1f), new(green, 1f, null, 1f) }, false);
        both.EmitAt(0.5f, rgb);
        Assert.That(rgb, Is.EqualTo(new[] { (red[0] + green[0]) / 2, (red[1] + green[1]) / 2, (red[2] + green[2]) / 2 }).Within(1e-5),
            "every part lit: the lamp's emission (Lamp.Emit's mean)");
    }

    [Test]
    public void WithoutAControllerThereIsNoCycle()
    {
        float[] lit = { 1f, 0.1f, 0.1f };
        Assert.That(NightLamps.GlowCycle.Of(new NightLamps.GlowCycle.Part[] { new(lit, 1f, null, 1f) }, false), Is.Null);
        Assert.That(NightLamps.GlowCycle.Of(new NightLamps.GlowCycle.Part[] { new(lit, 1f, new AlphaAnim(), 1f) }, false), Is.Null,
            "a controller without keys keeps the material's alpha");
    }

    [Test]
    public void TheCyclesPowerIsTheEmittersAtTheSameEmission()
    {
        float[] e = { 0.3f, 0.6f, 0.15f };
        var lamp = new NightLamps.Lamp(default, 500f, Size: 40f, Emit: e);
        var t = NightLamps.Emitter(lamp, 0.01, 0.8f).Value;
        var colour = new float[3];
        double energy = NightLamps.Power(e, lamp.LitSurface, 0.01, 0.8f, NightLamps.TracedScale, colour);
        Assert.That(energy, Is.EqualTo(t.Energy).Within(1e-9));
        Assert.That(colour, Is.EqualTo(t.Colour).Within(1e-6));
        Assert.That(NightLamps.Power(new float[3], lamp.LitSurface, 0.01, 0.8f, NightLamps.TracedScale, colour), Is.Zero, "dark: none");
        Assert.That(colour, Is.EqualTo(new float[3]));
    }

    static readonly string[] TextureArchives = { NightGlow.Archive, "Resource/Model/Textures", "Resource/Model/Effect" };

    static byte[] Dds(PackSet packs, string name)
    {
        foreach (var n in new[] { name, Path.ChangeExtension(name, ".dds") })
            foreach (var a in TextureArchives)
                if (packs.FindByFileName(a, n) is { } en) return packs.Read(a, en);
        return null;
    }

    /// <summary>
    /// Kerning's traffic signal (ke_fi_prop_signal_a01): its red lens is lit 0-1 s and 5.67-12 s of its 12 s loop, its green
    /// lens in between (blinking from 3.8 s; AlphaAnimTests). Its traced light is red while the red lens is lit and green
    /// while the green one is, never the two lenses' mixed colour (the raster night light's, and the path tracer's before).
    /// </summary>
    [Test]
    [GameData]
    public void KerningSignalLightIsItsLitLensColour()
    {
        var (packs, spec) = NifEnv.Open();
        var md = ModelData.Load(NifFile.Load(spec, packs.Read(NightGlow.Archive, "kerningcity/field/ke_fi_prop_signal_a01.nif")));
        var parts = new List<NightLamps.GlowCycle.Part>();
        foreach (var m in md.Meshes)
        {
            if (m.Bound == null || NightGlow.LightTexture(m) is not var (tex, alpha) || Dds(packs, tex) is not { } dds) continue;
            var e = GlowTexels.Emitted(dds, alpha, 1f);
            if (e == null) continue;
            parts.Add(new(new[] { Math.Min(e[0], 1f), Math.Min(e[1], 1f), Math.Min(e[2], 1f) }, m.Bound[3] * m.Bound[3], m.AlphaAnim, m.MaterialAlpha));
            TestContext.WriteLine($"{m.FileName} {tex} emit {e[0]:0.000},{e[1]:0.000},{e[2]:0.000} r {m.Bound[3]:0.0} alpha {m.MaterialAlpha}"
                + $" keys {m.AlphaAnim?.Times?.Length ?? 0}");
        }
        Assert.That(parts.Count(p => p.Anim != null), Is.EqualTo(2), "the two lenses fade");
        var cycle = NightLamps.GlowCycle.Of(parts, frozen: false);
        Assert.That(cycle, Is.Not.Null);
        var rgb = new float[3];
        foreach (float t in new[] { 0.5f, 0.9f, 6f, 8f, 11.9f, 12.5f })
        {
            cycle.EmitAt(t, rgb);
            TestContext.WriteLine($"{t} s: {rgb[0]:0.000},{rgb[1]:0.000},{rgb[2]:0.000}");
            Assert.That(rgb[0], Is.GreaterThan(2f * rgb[1]).And.GreaterThan(2f * rgb[2]), $"red at {t} s");
        }
        foreach (float t in new[] { 1.5f, 2f, 3.4f, 3.7f, 15.4f })
        {
            cycle.EmitAt(t, rgb);
            TestContext.WriteLine($"{t} s: {rgb[0]:0.000},{rgb[1]:0.000},{rgb[2]:0.000}");
            Assert.That(rgb[1], Is.GreaterThan(2f * rgb[0]), $"green at {t} s");
        }
    }
}
