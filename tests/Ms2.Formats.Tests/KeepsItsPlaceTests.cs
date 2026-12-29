using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

public class KeepsItsPlaceTests
{
    const double Interval = 0.2;

    /// <summary>The most owners that run on one frame in the seconds after a long frame, each counting by <paramref name="after"/>.</summary>
    static int Meet(Func<double, double> after, double longFrame, int owners = 40, int fps = 400)
    {
        int made = 0, worst = 0;
        var since = new double[owners];
        for (int i = 0; i < owners; i++) since[i] = KeepsItsPlace.Next(ref made) * Interval;
        for (int f = 0; f < 5 * fps; f++)
        {
            double dt = f == fps ? longFrame : 1.0 / fps;
            int ran = 0;
            for (int i = 0; i < owners; i++)
                if ((since[i] += dt) >= Interval - 1e-6) { since[i] = after(since[i]); ran++; }
            if (f > fps) worst = Math.Max(worst, ran);
        }
        return worst;
    }

    [TestCase(0.05)]
    [TestCase(0.2)]
    [TestCase(1.33)]
    public void ALongFrameDoesNotLeaveTheOwnersTogether(double longFrame)
    {
        Assert.That(Meet(s => KeepsItsPlace.After(s, Interval), longFrame), Is.InRange(1, 3));
        // counted from the frame that ran them, those the long frame made due stay on one frame
        Assert.That(Meet(_ => 0, longFrame), Is.GreaterThanOrEqualTo(9));
    }

    [TestCase(0.2, 0)]
    [TestCase(0.19999995, 0)]
    [TestCase(0.25, 0.05)]
    [TestCase(0.65, 0.05)]
    public void WhatARunCameTooLateByCounts(double since, double left) => Assert.That(KeepsItsPlace.After(since, Interval), Is.EqualTo(left).Within(1e-6));

    [Test]
    public void NoIntervalCountsFromZero() => Assert.That(KeepsItsPlace.After(3, 0), Is.Zero);

    [Test]
    public void PlacesAreEvenAndBelowOne()
    {
        int made = 0;
        var at = Enumerable.Range(0, 10).Select(_ => KeepsItsPlace.Next(ref made)).Order().ToArray();
        Assert.That(at, Is.All.InRange(0f, 0.999999f));
        for (int i = 1; i < at.Length; i++) Assert.That(at[i] - at[i - 1], Is.GreaterThan(0.05f));
    }
}
