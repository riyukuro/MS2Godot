using Ms2.Formats.Cache;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>Names kept packed (<see cref="PackedTexts"/>) read as they were given, whatever their order, length and letters, and the
/// order of numbers they stand on (<see cref="IdSort"/>).</summary>
public class PackedTextsTests
{
    static readonly string[] Words =
    {
        "a sword", "", new string('x', 127), new string('y', 128), new string('\u00e9', 20_000), "a sword", "line\nline", "\u6f22\u5b57 \U0001F600",
    };

    // numbers that fit in 32 bits, numbers that do not, and numbers below zero, none of them in order
    static readonly long[][] Numbers =
    {
        [40000000, 7, uint.MaxValue, 3, 5, 0, 12, 13],
        [40000000, 7, uint.MaxValue, 3, 5, 0, 12, 1L << 40],
        [40000000, -7, long.MaxValue, 3, 5, long.MinValue, 12, 13],
    };

    [Test]
    public void EveryTextReadsAsItWasGiven([Values(0, 1, 2)] int set, [Values] bool inBlocks)
    {
        long[] ids = Numbers[set];
        var packed = new PackedTexts(ids, Words, inBlocks);
        Assert.That(packed.Count, Is.EqualTo(ids.Length));
        Assert.That(Enumerable.Range(0, packed.Count).Select(packed.Id), Is.EqualTo(ids.Order()));
        for (int i = 0; i < ids.Length; i++) Assert.That(packed.Get(ids[i]), Is.EqualTo(Words[i]), $"{ids[i]}");
        foreach (long id in new long[] { 1, 6, 14, uint.MaxValue - 1, 7 + (1L << 32), 3 - (1L << 32), -1 }) Assert.That(packed.Get(id), Is.Null, $"{id}");
    }

    [Test]
    public void TheNumberAtOrBelowOne([Values(0, 1, 2)] int set)
    {
        var packed = new PackedTexts(Numbers[set], Words);
        long[] sorted = Numbers[set].Order().ToArray();
        foreach (long near in sorted)
            foreach (int step in new[] { -1, 0, 1 })
            {
                long ask = unchecked(near + step);
                bool any = sorted.Any(n => n <= ask);
                Assert.That(packed.Floor(ask, out long found), Is.EqualTo(any), $"{ask}");
                if (any) Assert.That(found, Is.EqualTo(sorted.Last(n => n <= ask)), $"{ask}");
            }
    }

    [Test]
    public void ATableWithoutRowsHasNoText()
    {
        var packed = new PackedTexts([], []);
        Assert.That(packed.Count, Is.Zero);
        Assert.That(packed.Get(1), Is.Null);
        Assert.That(packed.Floor(1, out _), Is.False);
    }

    [Test]
    public void NumbersComeInOrderAndEqualOnesAsTheyStand()
    {
        var random = new Random(5);
        for (int n = 0; n < 200; n++)
        {
            long[] keys = Enumerable.Range(0, n).Select(_ => n % 3 == 0 ? random.NextInt64(long.MinValue, long.MaxValue) : random.Next(-9, 9)).ToArray();
            var want = Enumerable.Range(0, n).OrderBy(i => keys[i]).ToArray();       // a stable sort
            var order = IdSort.Order(keys);
            Assert.That(order ?? Enumerable.Range(0, n).ToArray(), Is.EqualTo(want), $"{n}");
            long[] sorted = keys.Order().ToArray();
            Assert.That(IdSort.Order(sorted), Is.Null, "in order already");
            foreach (long ask in keys.Concat([long.MinValue, 0, long.MaxValue]))
                Assert.That(IdSort.First(sorted, ask), Is.EqualTo(sorted.Count(k => k < ask)), $"{n}: {ask}");
        }
    }
}
