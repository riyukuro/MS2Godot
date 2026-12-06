using System.Buffers;
using System.Runtime.CompilerServices;
using Ms2.Formats.Cache;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// SparePool (PackSet's read buffers): rents and returns as ArrayPool.Create's pool does, reusing a
/// returned array, but a full collection frees a large-object-heap spare no read holds (ArrayPool.Create's pool kept them all
/// for the process), while the small spares stay.
/// </summary>
public class SparePoolTests
{
    [Test]
    public void ReturnedArraysAreReusedBySize()
    {
        var pool = new SparePool<byte>(4 << 20, 4);
        var small = pool.Rent(1000);
        Assert.That(small.Length, Is.EqualTo(1024));
        var large = pool.Rent(3 << 20);
        Assert.That(large.Length, Is.EqualTo(4 << 20));
        pool.Return(small);
        pool.Return(large);
        Assert.That(pool.Rent(600), Is.SameAs(small));
        Assert.That(pool.Rent((2 << 20) + 1), Is.SameAs(large));
        Assert.That(pool.Rent(0), Is.Empty);
        var over = pool.Rent((4 << 20) + 1);
        Assert.That(over.Length, Is.EqualTo((4 << 20) + 1), "a larger request gets an array of its size");
        pool.Return(over);
        Assert.That(pool.Rent((4 << 20) + 1), Is.Not.SameAs(over), "and it is not kept");
    }

    [Test]
    public void AtMostPerSizeAreKept()
    {
        var pool = new SparePool<float>(1 << 16, 2);
        var a = new[] { pool.Rent(64), pool.Rent(64), pool.Rent(64) };
        foreach (var x in a) pool.Return(x);
        Assert.That(pool.Held(64), Is.EqualTo(2));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static (WeakReference<byte[]> Large, byte[] Small) RentAndReturn(ArrayPool<byte> pool)
    {
        var large = pool.Rent(1 << 20);
        var small = pool.Rent(4096);
        pool.Return(large);
        pool.Return(small);
        return (new WeakReference<byte[]>(large), small);
    }

    [Test]
    public void AFullCollectionFreesTheLargeSparesAndKeepsTheSmall()
    {
        var pool = new SparePool<byte>(4 << 20, 4);
        var (large, small) = RentAndReturn(pool);
        small = null;
        GC.Collect(2, GCCollectionMode.Forced, true, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, true, true);
        Assert.That(large.TryGetTarget(out _), Is.False, "the large spare outlived the full collection");
        Assert.That(pool.Held(1 << 20), Is.Zero);
        Assert.That(pool.Held(4096), Is.EqualTo(1), "the small spare stays");
        Assert.That(pool.Rent(1 << 20).Length, Is.EqualTo(1 << 20), "a new array after the spare is gone");
    }
}
