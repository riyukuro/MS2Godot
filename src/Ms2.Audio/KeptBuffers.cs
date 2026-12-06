namespace Ms2.Audio;

/// <summary>
/// The PCM buffers a decode fills and hands on as a span (the engine copies the bytes into its own stream), kept for the
/// next decode instead of a new array each time: a music segment's PCM is 10-30 MB, a large-object array that the
/// stock GC never compacts away. At most <see cref="Kept"/> buffers are kept (two decodes at once: the cue's and the next
/// segment's); a buffer is sized up to whole MiB so segments of a similar length reuse it.
/// </summary>
public static class PcmScratch
{
    public const int Kept = 2;
    static readonly KeptBuffers music = new(Kept);

    /// <summary>A buffer of at least <paramref name="bytes"/> (<see cref="KeptBuffers.Rent"/>).</summary>
    public static byte[] Rent(int bytes) => music.Rent(bytes);

    /// <summary>Keeps <paramref name="buffer"/> for a later <see cref="Rent"/> (<see cref="KeptBuffers.Return"/>).</summary>
    public static void Return(byte[] buffer) => music.Return(buffer);
}

/// <summary>
/// Up to a fixed number of large buffers kept for reuse: a rent takes the smallest kept one that is long enough, and a new
/// one is sized up to whole MiB so buffers of a similar length reuse it.
/// </summary>
public sealed class KeptBuffers
{
    readonly byte[][] pool;

    public KeptBuffers(int kept) => pool = new byte[kept][];

    /// <summary>A buffer of at least <paramref name="bytes"/>: the smallest kept one that is long enough, else a new one.
    /// Its contents are whatever the last user left. Give it back with <see cref="Return"/> once its bytes are copied.</summary>
    public byte[] Rent(int bytes)
    {
        lock (pool)
        {
            int best = -1;
            for (int i = 0; i < pool.Length; i++)
                if (pool[i] is { } b && b.Length >= bytes && (best < 0 || b.Length < pool[best].Length)) best = i;
            if (best >= 0) { var b = pool[best]; pool[best] = null; return b; }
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
            int at = -1;
            for (int i = 0; i < pool.Length; i++)
            {
                if (ReferenceEquals(pool[i], buffer)) return;
                if (pool[i] == null) { at = i; break; }
                if (pool[i].Length < buffer.Length && (at < 0 || pool[i].Length < pool[at].Length)) at = i;
            }
            if (at >= 0) pool[at] = buffer;
        }
    }
}
