using Ms2.Formats.Cache;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>IdleHold: what is switched on and off over and over (the shimmer and outline targets in a fight) keeps what it
/// holds between the uses, and gives it back once after a long rest.</summary>
public class IdleHoldTests
{
    [Test]
    public void UsesCloserThanTheTimeGiveNothingBack()
    {
        var h = new IdleHold(30);
        for (int cast = 0; cast < 20; cast++)
        {
            h.Use();
            Assert.That(h.Tick(5), Is.False, "in use");
            h.Rest();
            for (int s = 0; s < 25; s++) Assert.That(h.Tick(1), Is.False, $"cast {cast}, {s} s off");
        }
    }

    [Test]
    public void ALongRestGivesItBackOnce()
    {
        var h = new IdleHold(30);
        Assert.That(h.Tick(100), Is.False, "never used");
        h.Rest();
        Assert.That(h.Waiting, Is.True);
        int given = 0;
        for (int s = 0; s < 100; s++) if (h.Tick(1)) { given++; Assert.That(s, Is.EqualTo(29)); }
        Assert.That(given, Is.EqualTo(1));
        Assert.That(h.Waiting, Is.False);
    }
}
