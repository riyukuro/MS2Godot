using Ms2.Audio;
using NUnit.Framework;

namespace Ms2.Audio.Tests;

/// <summary>
/// <see cref="PredecodeBatches"/>: a batch started for an owner that was replaced (A, then B, then A again) stops at its next
/// item and its late results are dropped without counting, so the current batch's count returns to 0 exactly when its own
/// results have landed.
/// </summary>
public class PredecodeBatchesTests
{
    [Test]
    public void BatchesOfAReplacedOwnerNeitherCountNorKeep()
    {
        var b = new PredecodeBatches();
        int a1 = b.Start(3);                       // bank A: 3 decodes on their way
        Assert.That((b.InFlight, b.Busy), Is.EqualTo((3, true)));
        Assert.That(b.Land(a1), Is.True);         // one lands
        b.Renew();                                 // bank B
        int bb = b.Start(2);
        Assert.That(b.Stale(a1), Is.True, "A's pool loop stops");
        Assert.That(b.Stale(bb), Is.False);
        b.Renew();                                 // bank A again
        int a2 = b.Start(2);
        Assert.That(b.Stale(bb), Is.True, "B's pool loop stops");

        // the first A batch's and B's late results land: dropped, the count is A2's only
        Assert.That(b.Land(a1), Is.False);
        Assert.That(b.Land(bb), Is.False);
        Assert.That(b.Land(a1), Is.False);
        b.Skip(bb, 1);
        b.Skip(a1, 1);
        Assert.That(b.InFlight, Is.EqualTo(2));

        Assert.That(b.Land(a2), Is.True);
        Assert.That(b.Busy, Is.True, "one of A2's still on its way");
        b.Skip(a2, 1);                             // A2's loop made one fewer
        Assert.That((b.InFlight, b.Busy), Is.EqualTo((0, false)));
        b.Land(a2);                                // a stray result never takes the count below 0
        Assert.That(b.InFlight, Is.EqualTo(0));
    }

    [Test]
    public void LeavingDropsEverythingOnItsWay()
    {
        var b = new PredecodeBatches();
        int a = b.Start(4);
        b.Renew();                                 // the node left the tree
        Assert.That((b.InFlight, b.Busy, b.Stale(a)), Is.EqualTo((0, false, true)));
        for (int i = 0; i < 4; i++) Assert.That(b.Land(a), Is.False);
        Assert.That(b.InFlight, Is.EqualTo(0));
    }
}
