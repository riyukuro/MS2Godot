using System.Runtime.CompilerServices;
using Ms2.Audio;
using NUnit.Framework;

namespace Ms2.Audio.Tests;

/// <summary>
/// KeptBuffers (the decoded event loops' PCM buffers): a returned buffer is rented again (the smallest long enough), at
/// most the given number are kept, and a full collection frees the kept buffers no loop holds (they were held for the
/// whole process).
/// </summary>
public class KeptBuffersTests
{
    [Test]
    public void TheSmallestKeptBufferLongEnoughIsRentedAgain()
    {
        var kept = new KeptBuffers(2);
        var small = kept.Rent(100);
        var large = kept.Rent((2 << 20) + 1);
        Assert.That((small.Length, large.Length), Is.EqualTo((1 << 20, 3 << 20)), "sized up to whole MiB");
        kept.Return(large);
        kept.Return(small);
        kept.Return(new byte[1 << 20]);
        Assert.That(kept.Kept, Is.EqualTo(2));
        Assert.That(kept.Rent(10), Is.SameAs(small));
        Assert.That(kept.Rent(2 << 20), Is.SameAs(large));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference<byte[]> RentAndReturn(KeptBuffers kept)
    {
        var b = kept.Rent(1 << 20);
        kept.Return(b);
        return new WeakReference<byte[]>(b);
    }

    [Test]
    public void AFullCollectionFreesTheKeptBuffers()
    {
        var kept = new KeptBuffers(3);
        var b = RentAndReturn(kept);
        Assert.That(kept.Kept, Is.EqualTo(1));
        GC.Collect(2, GCCollectionMode.Forced, true, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, true, true);
        Assert.That(b.TryGetTarget(out _), Is.False, "the kept buffer outlived the full collection");
        Assert.That(kept.Kept, Is.Zero);
        Assert.That(kept.Rent(1 << 20).Length, Is.EqualTo(1 << 20), "a new buffer after it is gone");
    }
}
