using Ms2.Formats.Options;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>CacheGroups: which group of a processor with several last-level caches the main and render thread stay on.</summary>
public class CacheGroupsTests
{
    // a processor with a large and a small cache, each logical processor naming its cache
    static readonly (string, string)[] Unequal = [("0-7,16-23\n", "98304K\n"), ("0-7,16-23\n", "98304K\n"), ("8-15,24-31\n", "32768K\n")];
    static readonly (string, string)[] Equal = [("0-7\n", "16384K\n"), ("8-15\n", "16384K\n")];

    [Test]
    public void ReadsTheSystemsLists()
    {
        Assert.That(CacheGroups.Cpus("0-3,8\n"), Is.EqualTo(new[] { 0, 1, 2, 3, 8 }));
        Assert.That(CacheGroups.Cpus("5"), Is.EqualTo(new[] { 5 }));
        foreach (var bad in new[] { null, "", "x", "3-1", "0-99999", "1-2-3", "-1" }) Assert.That(CacheGroups.Cpus(bad), Is.Empty, bad);
    }

    [Test]
    public void OnlyProcessorsWithTwoRoomyGroupsCount()
    {
        var g = CacheGroups.Usable(Unequal);
        Assert.That(g.Select(x => (x.Cpus.Length, x.CacheKb)), Is.EqualTo(new[] { (16, 98304), (16, 32768) }));
        Assert.That(CacheGroups.Usable([("0-15", "32768K"), ("0-15", "32768K")]), Is.Empty, "one cache");
        Assert.That(CacheGroups.Usable([("0-5", "16384K"), ("6-11", "16384K")]), Is.Empty, "three cores a group");
        Assert.That(CacheGroups.Usable([]), Is.Empty);
    }

    [Test]
    public void TakesTheLargeCacheWhileItHasRoom()
    {
        var g = CacheGroups.Usable(Unequal);
        Assert.That(CacheGroups.Choose(g, [0.1, 0.0], -1, 0), Is.EqualTo(0));
        Assert.That(CacheGroups.Choose(g, [0.7, 0.1], -1, 0), Is.EqualTo(1), "the large one is full of other work");
        Assert.That(CacheGroups.Choose(g, [0.7, 0.7], -1, 0), Is.EqualTo(-1), "both full: the system places them");
        Assert.That(CacheGroups.Choose(CacheGroups.Usable(Equal), [0.3, 0.1], -1, 0), Is.EqualTo(1), "equal caches: the freer one");
    }

    [Test]
    public void StaysUntilTheGroupFillsUp()
    {
        var g = CacheGroups.Usable(Unequal);
        Assert.That(CacheGroups.Choose(g, [0.6, 0.0], 0, 0), Is.EqualTo(0), "still room: no move");
        Assert.That(CacheGroups.Choose(g, [0.7, 0.0], 0, 2), Is.EqualTo(0), "two of the busy processors are the threads themselves");
        Assert.That(CacheGroups.Choose(g, [0.9, 0.0], 0, 2), Is.EqualTo(1), "full of other work");
        Assert.That(CacheGroups.Choose(g, [0.9, 0.9], 0, 2), Is.EqualTo(-1), "both full: free again");
        Assert.That(CacheGroups.Choose(g, [0.1, 0.2], 1, 2), Is.EqualTo(1), "no way back while the small one does well");
    }

    [Test]
    public void SharesAreCountedBetweenTwoReadings()
    {
        var g = CacheGroups.Usable(Equal);
        string Stat(int work, int idle) => "cpu  1 1 1 1 1 1 1 1 0 0\n" + string.Concat(Enumerable.Range(0, 16).Select(c =>
            $"cpu{c} {(c < 8 ? work : 0)} 0 0 {(c < 8 ? idle : work + idle)} 0 0 0 0 0 0\n")) + "intr 5 0 0\nctxt 9\n";
        var last = new Dictionary<int, (long, long)>();
        var busy = new double[2];
        Assert.That(CacheGroups.Busy(Stat(1000, 1000), g, last, busy), Is.False, "nothing to compare with");
        Assert.That(CacheGroups.Busy(Stat(1025, 1075), g, last, busy), Is.True);
        Assert.That(busy, Is.EqualTo(new[] { 0.25, 0.0 }).Within(1e-9));
    }
}
