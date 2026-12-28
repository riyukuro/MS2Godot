using System.Runtime.CompilerServices;
using Ms2.Formats.Cache;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

public class SameArraysTests
{
    [Test]
    public void The_same_values_are_one_array()
    {
        var same = new SameArrays<(float, int)>();
        var a = same.Of([(1, 2), (3, 4)]);
        Assert.That(same.Of([(1, 2), (3, 4)]), Is.SameAs(a));
        Assert.That(a, Is.EqualTo(new[] { (1f, 2), (3f, 4) }));
        Assert.That(same.Of([(1, 2), (3, 5)]), Is.Not.SameAs(a));
        Assert.That(same.Of([(1, 2)]), Is.EqualTo(new[] { (1f, 2) }));
        // -0 is another value than 0 where a sign is looked at: the bytes decide
        Assert.That(same.Of([(0f, 1)]), Is.Not.SameAs(same.Of([(-0f, 1)])));
        Assert.That(same.Of([]), Is.Empty);
    }

    [Test, NonParallelizable]
    public void What_nobody_holds_goes()
    {
        var same = new SameArrays<int>();
        Fill(same);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        var held = new List<int[]>();
        for (int i = 0; i < 1100; i++) held.Add(same.Of([-1 - i]));
        Assert.That(same.Count, Is.LessThan(1300));
        for (int i = 0; i < 1100; i++) Assert.That(same.Of([-1 - i]), Is.SameAs(held[i]));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Fill(SameArrays<int> same) { for (int i = 0; i < 1000; i++) same.Of([i, i]); }

    [Test]
    public void Workers_may_ask_at_once()
    {
        var same = new SameArrays<int>();
        var got = new int[64][];
        Parallel.For(0, got.Length, i => got[i] = same.Of([i % 4, 7]));
        for (int i = 4; i < got.Length; i++) Assert.That(got[i], Is.SameAs(got[i % 4]));
    }
}
