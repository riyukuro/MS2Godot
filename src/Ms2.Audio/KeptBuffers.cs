namespace Ms2.Audio;

/// <summary>
/// Up to a fixed number of large buffers kept for reuse: a rent takes the smallest kept one that is long enough, and a new
/// one is sized up to whole MiB so buffers of a similar length reuse it. The kept buffers are held weakly: each is a MiB or
/// more, so on the large object heap, which only a full collection frees; the young collections of play leave them for
/// reuse, and a full one (a field load's, or one the GC starts in play, after which the next loop makes a new buffer) frees
/// those no loop holds, where a strong hold kept them for the process.
/// Keeping one takes no allocation (each place is a preallocated weak reference).
/// </summary>
public sealed class KeptBuffers
{
    readonly WeakReference<byte[]>[] pool;

    public KeptBuffers(int kept)
    {
        pool = new WeakReference<byte[]>[kept];
        for (int i = 0; i < kept; i++) pool[i] = new WeakReference<byte[]>(null);
    }

    /// <summary>A buffer of at least <paramref name="bytes"/>: the smallest kept one that is long enough, else a new one.
    /// Its contents are whatever the last user left. Give it back with <see cref="Return"/> once its bytes are copied.</summary>
    public byte[] Rent(int bytes)
    {
        lock (pool)
        {
            int best = -1;
            byte[] found = null;
            for (int i = 0; i < pool.Length; i++)
                if (pool[i].TryGetTarget(out var b) && b.Length >= bytes && (found == null || b.Length < found.Length)) { best = i; found = b; }
            if (best >= 0) { pool[best].SetTarget(null); return found; }
        }
        long size = ((long)bytes + 0xFFFFF) & ~0xFFFFFL;
        return new byte[(int)Math.Min(size, Array.MaxLength)];
    }

    /// <summary>Keeps <paramref name="buffer"/> for a later <see cref="Rent"/> (in place of a smaller kept one when all
    /// places are taken); nothing may use it after.</summary>
    public void Return(byte[] buffer)
    {
        if (buffer == null) return;
        lock (pool)
        {
            int at = -1, atLength = 0;
            for (int i = 0; i < pool.Length; i++)
            {
                if (!pool[i].TryGetTarget(out var had)) { at = i; break; }
                if (ReferenceEquals(had, buffer)) return;
                if (had.Length < buffer.Length && (at < 0 || had.Length < atLength)) { at = i; atLength = had.Length; }
            }
            if (at >= 0) pool[at].SetTarget(buffer);
        }
    }

    /// <summary>The buffers kept now (a test's view).</summary>
    public int Kept
    {
        get { lock (pool) return pool.Count(w => w.TryGetTarget(out _)); }
    }
}
