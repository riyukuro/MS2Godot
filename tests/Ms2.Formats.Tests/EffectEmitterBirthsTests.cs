using Ms2.Formats.Model;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>Births of an emitter with keyed on/off follow NiPSEmitParticlesCtlr::UpdateParticleSystem's key walk and
/// EmitParticles' float count (NiPSEmitParticlesCtlr.cpp:374-559, 1098-1143).</summary>
public class EffectEmitterBirthsTests
{
    static EmitterDef Keyed(double rate, double[] times, bool[] values) =>
        new() { Rate = _ => rate, OnKeys = new BoolTrack { Times = times, Values = values, KeyType = 5 } };

    [Test]
    public void BurstOnForLessThanAStepEmitsItsCount()
    {
        // the step and swim wave effects: on at 0, off at 1e-5, at 200000 (and 100000) a second
        var e = Keyed(200000, new[] { 0, 1e-5, 0.0333 }, new[] { true, false, false });
        Assert.That(e.Births(0, 0), Is.EqualTo(0), "the first step spans no time");
        Assert.That(e.Births(0, 1 / 60.0), Is.EqualTo(2), "the first frame takes the whole burst");
        Assert.That(e.Births(1 / 60.0, 2 / 60.0), Is.EqualTo(0), "none after it");
        Assert.That(Keyed(100000, new[] { 0, 1e-5, 0.6 }, new[] { true, false, false }).Births(0, 1 / 60.0), Is.EqualTo(1));
    }

    [Test]
    public void SteadyEmitterCountsFromItsStart()
    {
        var e = Keyed(30, new[] { 0.0, 1.0 }, new[] { true, false });
        int sum = 0;
        for (int i = 0; i < 90; i++) sum += e.Births(i / 60.0, (i + 1) / 60.0);
        Assert.That(sum, Is.EqualTo(30), "one second on at 30 a second");
    }

    [Test]
    public void SpanOnLaterInTheStep()
    {
        // on from 0.5 to 0.5001 at 50000: 5 particles, born in the step that covers it
        var e = Keyed(50000, new[] { 0.0, 0.5, 0.5001 }, new[] { false, true, false });
        Assert.That(e.Births(0.49, 0.499), Is.EqualTo(0));
        Assert.That(e.Births(0.499, 0.51), Is.EqualTo(5));
    }

    [Test]
    public void EmitCountRejectsAnEmptySpan()
    {
        Assert.That(EmitterDef.EmitCount(100, 1, 0, 0.5f, 0.5f), Is.EqualTo(0), "start equal to stop");
        Assert.That(EmitterDef.EmitCount(0, 1, 0, 0, 1), Is.EqualTo(0), "no rate");
        Assert.That(EmitterDef.EmitCount(10, 0.55f, 0.25f, 0, 1), Is.EqualTo(3), "5 - 2");
    }
}
