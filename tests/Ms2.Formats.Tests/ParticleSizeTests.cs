using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>A particle's grow and shrink ramps take the smaller of the two (ParticleSize.GrowShrink,
/// NiPSSimulatorKernelHelpers.inl:30-52). The fireworks above the concert stage (CH/Common/Eff_Common_Firework.nif) burst into
/// streaks with Grow Time 1/3 s and Shrink Time 0.5 s over a life of 1/3 to 1 s, so the ramps overlap for every streak: the
/// effect runtime multiplied them and drew a short-lived streak at well under half the size the client gives it, a faint
/// sparkle in place of the starburst.</summary>
[DataFixture]
public class ParticleSizeTests
{
    [Test]
    public void OverlappingRampsTakeTheSmallerNotTheProduct()
    {
        const float grow = 1f / 3f, shrink = 0.5f, life = 1f / 3f;
        // the two ramps meet where age / grow = (life - age) / shrink: age = 2/15, both 0.4
        float peak = ParticleSize.GrowShrink(0, 2f / 15f, life, grow, shrink, 0, 0);
        Assert.That(peak, Is.EqualTo(0.4f).Within(1e-5f));
        float product = (2f / 15f / grow) * ((life - 2f / 15f) / shrink);
        Assert.That(product, Is.LessThan(0.25f), "the product the runtime drew");
    }

    [Test]
    public void RampsOutsideTheirTimesAreOne()
    {
        Assert.That(ParticleSize.GrowShrink(0, 0.5f, 2f, 0.25f, 0.5f, 0, 0), Is.EqualTo(1f));
        Assert.That(ParticleSize.GrowShrink(0, 0.1f, 2f, 0.25f, 0.5f, 0, 0), Is.EqualTo(0.4f).Within(1e-6f));
        Assert.That(ParticleSize.GrowShrink(0, 1.75f, 2f, 0.25f, 0.5f, 0, 0), Is.EqualTo(0.5f).Within(1e-6f));
        Assert.That(ParticleSize.GrowShrink(0, 0.1f, 2f, 0f, 0f, 0, 0), Is.EqualTo(1f), "no times, no ramps");
    }

    [Test]
    public void ARampAppliesOnlyToItsGeneration()
    {
        Assert.That(ParticleSize.GrowShrink(1, 0.1f, 2f, 0.25f, 0.5f, 0, 1), Is.EqualTo(1f), "not the grow generation");
        Assert.That(ParticleSize.GrowShrink(1, 1.75f, 2f, 0.25f, 0.5f, 0, 1), Is.EqualTo(0.5f).Within(1e-6f));
        Assert.That(ParticleSize.GrowShrink(0, 1.75f, 2f, 0.25f, 0.5f, 0, 1), Is.EqualTo(1f), "not the shrink generation");
    }

    [Test]
    [GameData]
    public void FireworkStreaksHaveOverlappingRamps()
    {
        var (packs, spec) = NifEnv.Open();
        var sc = EffectScene.Load(NifFile.Load(spec, packs.Read("Resource/Model/Effect", "ch/common/eff_common_firework.nif")));
        var streaks = sc.Systems.Where(s => s.Aligned && s.ScaleAmountV > 0).ToList();
        Assert.That(streaks, Has.Count.EqualTo(3), "the three speed-stretched streak systems");
        foreach (var s in streaks)
        {
            Assert.That(s.GrowTime, Is.EqualTo(1.0 / 3.0).Within(1e-6), s.Name);
            Assert.That(s.ShrinkTime, Is.EqualTo(0.5).Within(1e-6), s.Name);
            Assert.That(s.GrowGeneration, Is.EqualTo(0), s.Name);
            Assert.That(s.ShrinkGeneration, Is.EqualTo(0), s.Name);
            Assert.That(s.GrowTime + s.ShrinkTime, Is.GreaterThan(2.0 / 3.0), s.Name + ": the ramps overlap within the mean life");
        }
    }
}
