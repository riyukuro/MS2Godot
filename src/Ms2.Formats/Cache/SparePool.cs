using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Ms2.Formats.Cache;

/// <summary>
/// An array pool of the shape of <see cref="ArrayPool{T}.Create(int, int)"/> (power-of-two sizes from 16 up to a largest, at
/// most so many arrays of a size kept, a larger request given a new array that is not kept) whose large-object-heap arrays
/// are kept weakly: the pool of <see cref="ArrayPool{T}.Create(int, int)"/> holds every array it once made for the rest of
/// the process, so the buffers of one field load's burst of reads stayed beside the game. Here a full collection (the
/// compaction under the loading screen, or the GC's own) frees the large spares no read holds; until then they are reused
/// as before, and the young collections of play never free them (the large object heap is only collected in a full one).
/// Arrays under the large-object threshold (or a user's higher limit) stay held: they cost little and a young collection would free them each time.
/// Holding a spare takes no allocation (each kept place is a preallocated weak reference).
/// </summary>
public sealed class SparePool<T> : ArrayPool<T>
{
    const int MinLength = 16;
    /// <summary>The runtime's large-object threshold in bytes: an array this size or larger is on the large object heap.</summary>
    const int LargeBytes = 85000;

    readonly int maxLength;
    readonly Bucket[] buckets;

    /// <param name="weakBytes">Arrays of this many bytes and more are kept weakly: the large object heap's by default. A user whose
    /// middle sizes must be there in a frame of play gives a higher limit; the arrays below it stay held.</param>
    public SparePool(int maxLength, int perSize, long weakBytes = LargeBytes)
    {
        if (weakBytes < LargeBytes) weakBytes = LargeBytes;       // a young collection would free them each time
        if (maxLength < MinLength) maxLength = MinLength;
        this.maxLength = (int)BitOperations.RoundUpToPowerOf2((uint)maxLength);
        buckets = new Bucket[Index(this.maxLength) + 1];
        for (int i = 0; i < buckets.Length; i++)
        {
            int length = MinLength << i;
            buckets[i] = new Bucket(length, perSize, (long)length * Unsafe.SizeOf<T>() >= weakBytes);
        }
    }

    static int Index(int length) => BitOperations.Log2(BitOperations.RoundUpToPowerOf2((uint)Math.Max(length, MinLength))) - 4;

    public override T[] Rent(int minimumLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(minimumLength);
        if (minimumLength == 0) return Array.Empty<T>();
        if (minimumLength > maxLength) return new T[minimumLength];
        var b = buckets[Index(minimumLength)];
        return b.Take() ?? new T[b.Length];
    }

    public override void Return(T[] array, bool clearArray = false)
    {
        ArgumentNullException.ThrowIfNull(array);
        if (array.Length < MinLength || array.Length > maxLength || !BitOperations.IsPow2(array.Length)) return;
        if (clearArray) Array.Clear(array);
        buckets[Index(array.Length)].Keep(array);
    }

    /// <summary>The spares of a size the pool holds now (a test's view).</summary>
    internal int Held(int length)
    {
        var b = buckets[Index(length)];
        lock (b) return b.Count();
    }

    sealed class Bucket
    {
        public readonly int Length;
        readonly bool weak;
        readonly T[][] strong;
        readonly WeakReference<T[]>[] spares;

        public Bucket(int length, int perSize, bool weak)
        {
            Length = length;
            this.weak = weak;
            if (!weak) { strong = new T[perSize][]; return; }
            spares = new WeakReference<T[]>[perSize];
            for (int i = 0; i < perSize; i++) spares[i] = new WeakReference<T[]>(null);
        }

        public T[] Take()
        {
            lock (this)
            {
                if (!weak)
                {
                    for (int i = 0; i < strong.Length; i++)
                        if (strong[i] is { } s) { strong[i] = null; return s; }
                    return null;
                }
                for (int i = 0; i < spares.Length; i++)
                    if (spares[i].TryGetTarget(out var a)) { spares[i].SetTarget(null); return a; }
                return null;
            }
        }

        public void Keep(T[] array)
        {
            lock (this)
            {
                if (!weak)
                {
                    for (int i = 0; i < strong.Length; i++)
                        if (strong[i] == null) { strong[i] = array; return; }
                    return;
                }
                for (int i = 0; i < spares.Length; i++)
                    if (!spares[i].TryGetTarget(out _)) { spares[i].SetTarget(array); return; }
            }
        }

        public int Count()
        {
            int n = 0;
            if (!weak) { foreach (var s in strong) if (s != null) n++; return n; }
            foreach (var w in spares) if (w.TryGetTarget(out _)) n++;
            return n;
        }
    }
}
