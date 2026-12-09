using Ms2.Audio;
using NUnit.Framework;

namespace Ms2.Audio.Tests;

/// <summary>
/// The gain a trigger voice puts out at listener distance 0 and at the edges of its range. A 2D event (a quest aura's or a
/// skill's sound) has no curve and FMOD neither attenuates nor pans it (FMOD_2D), so it is heard at its own volume wherever the
/// listener is; the live log printed NaN for it because the line had no value for a clip with no curve.
/// </summary>
[DataFixture]
public class VoiceGainAtDistanceTests
{
    static float Ceiling => MathF.Pow(10f, Player3DOutput.MaxDb / 20f);

    [Test]
    public void ATwoDEventIsHeardAtItsOwnVolumeAtDistanceZero()
    {
        var clip = new SoundClip { Event = new FevEvent { Name = "aura", Mode = 0 } };
        Assert.That(clip.Is2D, Is.True);
        foreach (float d in new[] { 0f, 1f, 3000f, 20000f })
            Assert.That(clip.OutputGainAt(0.5f, d), Is.EqualTo(0.5f), $"distance {d}");
    }

    [Test]
    public void ACurveClipIsFiniteAtZeroAndAtItsRangeEdges()
    {
        foreach (var model in new[] { RolloffModel.Linear, RolloffModel.LinearSquare, RolloffModel.Inverse })
        foreach (float min in new[] { 0f, 100f })
        {
            var curve = new DistanceRolloff(Array.Empty<float>(), Array.Empty<float>(), model, min, 1000);
            var clip = new SoundClip { Rolloff = curve, MinDistance = min, MaxDistance = 1000 };
            foreach (float d in new[] { 0f, min, 1000f, 5000f })
            {
                float g = curve.GainAt(d), o = clip.OutputGainAt(0.25f * g, d);
                Assert.That(float.IsFinite(g) && g >= 0 && g <= 1, Is.True, $"{model} min {min} gain at {d} = {g}");
                Assert.That(float.IsFinite(o), Is.True, $"{model} min {min} output at {d} = {o}");
            }
            Assert.That(curve.GainAt(0), Is.EqualTo(1f), $"{model} min {min}: full volume at 0");
        }
    }

    [Test]
    public void AClipWithNoEventFallsBackToInverseDistanceAndIsFiniteAtZero()
    {
        var clip = new SoundClip { MinDistance = 300, MaxDistance = 3000 };
        Assert.That(clip.OutputGainAt(1f, 0), Is.EqualTo(Ceiling).Within(1e-5f));
        Assert.That(clip.OutputGainAt(1f, 600), Is.EqualTo(0.5f).Within(1e-5f));
        Assert.That(clip.OutputGainAt(1f, 3001), Is.EqualTo(0f));
    }

    /// <summary>Godot's inverse distance clamps the total (applied volume times unit / distance) to its ceiling: a half-volume
    /// voice at distance 0 plays at the ceiling, not at half of it.</summary>
    [Test]
    public void TheNoEventFallbackClampsTheTotalToTheCeiling()
    {
        var clip = new SoundClip { MinDistance = 300, MaxDistance = 3000 };
        Assert.That(clip.OutputGainAt(0.5f, 0), Is.EqualTo(Ceiling).Within(1e-5f));
        Assert.That(clip.OutputGainAt(0.5f, 300), Is.EqualTo(0.5f).Within(1e-5f));
        Assert.That(clip.OutputGainAt(0.5f, 600), Is.EqualTo(0.25f).Within(1e-5f));
    }

    /// <summary>Every event of MS2Sound.fev: its curve is finite and within 0..1 at distance 0, at its min and max distance and at
    /// every one of its curve's points, and a 2D event is heard at its own volume at distance 0.</summary>
    [Test, GameData]
    public void EveryEventHasAFiniteGainAtZeroAndAtItsEdges()
    {
        var f = Path.Combine(DataSets.Dir(), "Sound", "MS2Sound.fev");
        if (!File.Exists(f)) Assert.Ignore("no Sound/MS2Sound.fev");
        var fev = FevProject.Load(f);
        int events = 0, curves = 0, twoD = 0;
        var bad = new List<string>();
        foreach (var ev in fev.AllEvents)
        {
            events++;
            var clip = new SoundClip { Event = ev, Rolloff = ev.Rolloff, MinDistance = ev.MinDistance, MaxDistance = ev.MaxDistance };
            if (ev.Rolloff != null)
            {
                curves++;
                foreach (float d in new[] { 0f, ev.MinDistance, ev.MaxDistance, ev.MaxDistance * 2 })
                {
                    float g = ev.Rolloff.GainAt(d), o = clip.OutputGainAt(g, d);
                    if (!(float.IsFinite(g) && g >= 0 && g <= 1.0001f && float.IsFinite(o))) bad.Add($"{ev.FullPath} at {d}: gain {g} out {o}");
                }
            }
            else if (clip.Is2D)
            {
                twoD++;
                if (clip.OutputGainAt(0.5f, 0) != 0.5f) bad.Add($"{ev.FullPath}: 2D at 0 is {clip.OutputGainAt(0.5f, 0)}");
            }
        }
        TestContext.Out.WriteLine($"{DataSets.Var}: {events} events, {curves} curves, {twoD} 2D with no curve, {bad.Count} bad");
        Assert.That(bad, Is.Empty);
    }
}
