using Ms2.Net.Replay;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// <see cref="SequenceEndClock"/>: the EndOfSequence callback is the sequence's "end" text key (NiActorManager.cpp:1079-1093),
/// which NiControllerSequence::ThrowAllTextKeys throws once per pass of a LOOP sequence and once for a CLAMP one
/// (NiControllerSequence.cpp:542-589), never without the key.
/// </summary>
public class SequenceEndClockTests
{
    const double Dt = 1 / 60.0;

    static List<double> Throws(SequenceEndClock c, double from, double seconds)
    {
        var at = new List<double>();
        for (int f = 1; f * Dt <= seconds + 1e-9; f++)
            if (c.Thrown(from + (f - 1) * Dt, from + f * Dt)) at.Add(f * Dt);
        return at;
    }

    [Test] public void ALoopThrowsItsEndOncePerPass()
    {
        var at = Throws(SequenceEndClock.Start(10, 1.5333, 1.5333, true), 10, 5);
        Assert.That(at, Has.Count.EqualTo(3));
        for (int k = 0; k < 3; k++) Assert.That(at[k], Is.EqualTo(1.5333 * (k + 1)).Within(Dt), $"pass {k + 1}");
    }

    [Test] public void AClampThrowsItsEndOnce()
    {
        var at = Throws(SequenceEndClock.Start(0, 2.7, 2.7, false), 0, 10);
        Assert.That(at, Has.Count.EqualTo(1));
        Assert.That(at[0], Is.EqualTo(2.7).Within(Dt));
    }

    [Test] public void NoEndKeyOrOnePastTheDurationNeverThrows()
    {
        Assert.That(Throws(SequenceEndClock.Start(0, -1, 1, true), 0, 5), Is.Empty);
        Assert.That(Throws(SequenceEndClock.Start(0, 1.5, 1, true), 0, 5), Is.Empty);
        Assert.That(Throws(SequenceEndClock.Start(0, 1.5, 1, false), 0, 5), Is.Empty);
        Assert.That(Throws(default, 0, 5), Is.Empty, "the default clock has nothing to end");
        Assert.That(double.IsNaN(default(SequenceEndClock).Next(0)), Is.True);
    }

    [Test] public void TheSpeedScalesTheTimesAndOneLongStepThrowsOnce()
    {
        var c = SequenceEndClock.Start(0, 1, 1, true, 2);
        Assert.That(Throws(c, 0, 2.01), Has.Count.EqualTo(4));
        Assert.That(c.Thrown(0, 3.6), Is.True, "a step over several passes throws it (once here)");
        Assert.That((c.Next(0), c.Next(0.5), c.Next(0.7)), Is.EqualTo((0.5, 1.0, 1.0)));
        Assert.That(double.IsNaN(SequenceEndClock.Start(0, 1, 1, false).Next(1)), Is.True, "a clamp's end is thrown once");
    }

    [Test] public void FramesThatMeetAtAPassEndThrowItOnce()
    {
        // two frames that meet at the time first + k * period as the double sum gives it, or one bit below: the pass is thrown
        // in exactly one of them (0.7: 2.0999999999999996 lost it, 3.4999999999999996 threw it twice)
        var c = SequenceEndClock.Start(0, 0.7, 0.7, true);
        for (int k = 1; k < 40; k++)
        {
            double b = 0.7 + k * 0.7;
            foreach (double x in new[] { b, Math.BitDecrement(b), Math.BitIncrement(b) })
            {
                int n = (c.Thrown(x - Dt, x) ? 1 : 0) + (c.Thrown(x, x + Dt) ? 1 : 0);
                Assert.That(n, Is.EqualTo(1), $"pass {k}, frames meeting at {x:R}");
            }
        }
    }

    [Test] public void TheEndKeyIsTheKeyNamedEnd()
    {
        Assert.That(SequenceEndClock.EndKey(new[] { (0.0, "start"), (0.01, "loopstart"), (1.25, "loopend"), (1.2667, "end") }), Is.EqualTo(1.2667));
        Assert.That(SequenceEndClock.EndKey(new[] { (0.0, "start"), (0.5, "End") }), Is.EqualTo(-1), "NiFixedString's match is exact");
        Assert.That(SequenceEndClock.EndKey(null), Is.EqualTo(-1));
    }
}
