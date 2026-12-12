using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>An effect particle system's blend form (ParticleSystemDef.Blend, BlendForms.Of; NiDX9RenderState::ApplyAlpha,
/// NiDX9RenderState.cpp:450-464). The fireworks above the concert stage (CH/Common/Eff_Common_Firework.nif) blend every
/// system ONE / ONE and fade their key alpha to 0 over the life with the key colour still lit: the client adds that colour
/// unweighted, while the effect runtime weighted it by the opacity (blend_add) and drew a faint sparkle in place of the
/// starburst.</summary>
[DataFixture]
public class EffectBlendTests
{
    [Test]
    public void FlagsGiveTheParticleBlend()
    {
        Assert.That(new ParticleSystemDef { AlphaFlags = 4097 }.Blend, Is.EqualTo(BlendForm.AddUnweighted), "ONE / ONE");
        Assert.That(new ParticleSystemDef { AlphaFlags = 0x100D }.Blend, Is.EqualTo(BlendForm.Add), "SRCALPHA / ONE");
        Assert.That(new ParticleSystemDef { AlphaFlags = 0xED }.Blend, Is.EqualTo(BlendForm.Mix), "SRCALPHA / INVSRCALPHA");
        Assert.That(new ParticleSystemDef { AlphaFlags = 0x1000 }.Blend, Is.EqualTo(BlendForm.Opaque), "blending off");
        Assert.That(new ParticleSystemDef().Blend, Is.EqualTo(BlendForm.Opaque), "no property");
    }

    [Test]
    [GameData]
    public void FireworkSystemsAddUnweightedWithFadingAlpha()
    {
        var (packs, spec) = NifEnv.Open();
        var sc = EffectScene.Load(NifFile.Load(spec, packs.Read("Resource/Model/Effect", "ch/common/eff_common_firework.nif")));
        Assert.That(sc.Systems, Has.Count.EqualTo(12));
        foreach (var s in sc.Systems)
        {
            Assert.That(s.Blend, Is.EqualTo(BlendForm.AddUnweighted), s.Name);
            Assert.That(s.ColorKeys, Is.Not.Empty, s.Name);
            var last = s.ColorKeys[^1];
            Assert.That(last.a, Is.EqualTo(0), s.Name + ": the key alpha ends at 0");
            Assert.That(last.r + last.g + last.b, Is.GreaterThan(0), s.Name + ": the key colour ends lit");
        }
    }
}
