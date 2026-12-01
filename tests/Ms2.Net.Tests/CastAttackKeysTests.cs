using Ms2.Net.Replay;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// <see cref="CastAttackKeys"/>: StateSkill::TextKeyEvent fires the current attack at a key equal to its point
/// (stateskill.cpp:980-988) and FireAttacksAtPoint (:2272-2292) takes the next attacks of the same non-empty point with it.
/// </summary>
public class CastAttackKeysTests
{
    static List<(float Time, int Attack)> Run(IReadOnlyList<(double, string)> keys, string[] points, double duration = 10)
    {
        var into = new List<(float, int)>();
        CastAttackKeys.Schedule(keys, points, duration, into);
        return into;
    }

    [Test]
    public void EachAttackFiresAtItsPointsKeyInTurn()
    {
        var keys = new List<(double, string)> { (0, "start"), (0.4, "Hit_01"), (0.9, "Hit_02"), (1.5, "end") };
        Assert.That(Run(keys, new[] { "Hit_01", "Hit_02" }), Is.EqualTo(new List<(float, int)> { (0.4f, 0), (0.9f, 1) }));
    }

    [Test]
    public void AttacksOfOnePointFireTogether()
    {
        var keys = new List<(double, string)> { (0.3, "Hit_01"), (0.8, "Hit_02") };
        Assert.That(Run(keys, new[] { "Hit_01", "Hit_01", "Hit_02" }),
            Is.EqualTo(new List<(float, int)> { (0.3f, 0), (0.3f, 1), (0.8f, 2) }));
    }

    [Test]
    public void AKeyOfALaterAttackDoesNotFireItBeforeTheCurrentOne()
    {
        // m_nAttack stays at 0 until its own point's key: the earlier Hit_02 is not the current attack's
        var keys = new List<(double, string)> { (0.2, "Hit_02"), (0.5, "Hit_01"), (0.7, "Hit_02") };
        Assert.That(Run(keys, new[] { "Hit_01", "Hit_02" }), Is.EqualTo(new List<(float, int)> { (0.5f, 0), (0.7f, 1) }));
    }

    [Test]
    public void AnEmptyPointOrAMissingKeyStopsTheRest()
    {
        var keys = new List<(double, string)> { (0.2, "Hit_01"), (0.5, "Hit_02") };
        Assert.That(Run(keys, new[] { "", "Hit_01" }), Is.Empty, "FireCurrentAttack returns for an empty point");
        Assert.That(Run(keys, new[] { "Hit_09", "Hit_01" }), Is.Empty, "no key of the current point");
    }

    [Test]
    public void KeysPastTheDurationAndUnsortedKeys()
    {
        var keys = new List<(double, string)> { (0.9, "Hit_02"), (0.4, "Hit_01") };
        Assert.That(Run(keys, new[] { "Hit_01", "Hit_02" }), Is.EqualTo(new List<(float, int)> { (0.4f, 0), (0.9f, 1) }));
        Assert.That(Run(keys, new[] { "Hit_01", "Hit_02" }, 0.5), Is.EqualTo(new List<(float, int)> { (0.4f, 0) }),
            "a CLAMP sequence throws no key past its duration");
    }

    [Test]
    public void KeysSortedOnceAreWalkedWithoutAllocating()
    {
        // the kf's keys then the xml's (NiTextKeyExtraData.cpp:69-72) are out of time order; sorted once at the load, keys of
        // one time keep their order, and each cast's schedule takes them as they are
        var keys = new List<(double, string)> { (0, "start"), (1.2, "end"), (0.4, "Hit_01"), (0.4, "Hit_01b"), (0.9, "Hit_02") };
        Assert.That(CastAttackKeys.SortByTime(keys), Is.SameAs(keys));
        Assert.That(keys, Is.EqualTo(new List<(double, string)> { (0, "start"), (0.4, "Hit_01"), (0.4, "Hit_01b"), (0.9, "Hit_02"), (1.2, "end") }));
        var points = new[] { "Hit_01", "Hit_02" };
        var into = new List<(float, int)>(4);
        for (int i = 0; i < 3; i++) CastAttackKeys.Schedule(keys, points, 10, into);
        // the least of 5 windows: a one-off runtime allocation on the test thread (24 B, Release on .NET 8) is not the walk's
        long least = long.MaxValue;
        for (int w = 0; w < 5; w++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++) CastAttackKeys.Schedule(keys, points, 10, into);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.That(least, Is.EqualTo(0), "the least of 5 windows of 100 casts");
        Assert.That(into, Is.EqualTo(new List<(float, int)> { (0.4f, 0), (0.9f, 1) }));
    }
}
