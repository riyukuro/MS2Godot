using Ms2.Formats.Pack;
using Ms2.Formats.Pixels;

namespace Ms2.Formats.Cache;

/// <summary>
/// The UI atlases' cache files (<see cref="ImageBlob"/> bodies in a <see cref="CacheStore"/>): what a file holds for an
/// archive DDS file, the check mode's comparison with the archive, and the setup step's build of the files that need one.
/// </summary>
public static class ImageCache
{
    // atlas-form: begin
    /// <summary>
    /// The form of the atlas cache files: what a file's body holds for an archive DDS file. The files are keyed by their data
    /// (the hashes of Gfx.m2d and Gfx.m2h) and by this number, not by the game build, so a change to the code that decides the
    /// body's bytes (this region, <see cref="ImageBlob"/>, the pixel conversion in DdsPixels, CacheFile's layout) MUST bump it:
    /// every player's atlases are then built again once at setup (about 10 to 15 s). AtlasFormTests hashes that code and fails
    /// until the Version is bumped or the new hash is recorded (an edit that leaves the bytes as they were).
    /// </summary>
    public const int Version = 1;

    /// <summary>The body of an archive DDS file: its pixels, or the file itself when the pixel code does not take it.</summary>
    public static byte[] Encode(byte[] dds, System.Buffers.ArrayPool<byte> pool = null)
    {
        var rgba = DdsPixels.ToRgba(dds, out int w, out int h);
        return rgba != null ? ImageBlob.Write(ImageBlob.Kind.Rgba, w, h, rgba, pool) : ImageBlob.Write(ImageBlob.Kind.File, 0, 0, dds, pool);
    }
    // atlas-form: end

    /// <summary>
    /// The decoded body of the piece's file of <paramref name="key"/>, or null: no file, or one that does not read (a
    /// damaged body, a reader's fault: <paramref name="diff"/> says which), which is removed, so the next build makes it
    /// again. <paramref name="size"/> is the body's length, <paramref name="readMs"/> the file read's time.
    /// </summary>
    public static (ImageBlob.Kind kind, int w, int h, byte[] bytes)? Read(CacheStore store, string piece, string key, out int size, out double readMs, out string diff)
    {
        size = 0;
        diff = null;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        byte[] body = null;
        try
        {
            body = store.Read(piece, key);
            readMs = sw.Elapsed.TotalMilliseconds;
            if (body != null) { size = body.Length; return ImageBlob.Read(body); }
        }
        catch (Exception e) { readMs = sw.Elapsed.TotalMilliseconds; diff = "unreadable: " + e.GetType().Name + ": " + e.Message; }
        if (File.Exists(store.PathOf(piece, key)))
        {
            diff ??= "damaged";
            store.Remove(piece, key);
        }
        return null;
    }

    /// <summary>
    /// The read buffers of <see cref="Read(CacheStore, string, string, Buffers, out int, out double, out string)"/>: the body
    /// and the image's bytes, kept from one image to the next. <see cref="Take"/> gives a spare pair of arrays (none when the
    /// readers have them all), <see cref="Return"/> keeps them as a spare, held weakly: a session's atlas opens reuse a few
    /// buffers, and a full collection after them frees them (the shared ArrayPool would keep them per thread for the rest of
    /// the process). Up to <see cref="Spares"/> are kept, for the atlases a dialog's open reads ahead on a worker while the
    /// earlier ones wait for the main thread to make their images; past that the larger arrays stay. The arrays themselves
    /// are held weakly, not the small set object: an atlas-sized array lives on the large object heap, which only a full
    /// collection frees, so a spare outlives the many young collections between two opens, where a weakly held set object
    /// would be lost at the first one and its arrays left unused until a full collection. A returned set is emptied, so
    /// nothing reads the arrays through it once another reader may have them.
    /// </summary>
    public sealed class Buffers
    {
        internal byte[] Body, Bytes;

        /// <summary>The bytes the two buffers hold.</summary>
        public long Length => (Body?.LongLength ?? 0) + (Bytes?.LongLength ?? 0);

        /// <summary>The spare arrays of each kind kept.</summary>
        public const int Spares = 4;

        static readonly object gate = new();
        static readonly WeakReference<byte[]>[] spareBody = NewSpares(), spareBytes = NewSpares();

        static WeakReference<byte[]>[] NewSpares()
        {
            var a = new WeakReference<byte[]>[Spares];
            for (int i = 0; i < a.Length; i++) a[i] = new(null);
            return a;
        }

        /// <summary>The first <paramref name="length"/> bytes of the image's buffer, made larger when it has fewer.</summary>
        public ArraySegment<byte> Room(int length)
        {
            if (Bytes == null || Bytes.Length < length) Bytes = new byte[CacheFile.BufferLength(length)];
            return new(Bytes, 0, length);
        }

        public static Buffers Take()
        {
            var b = new Buffers();
            lock (gate)
            {
                b.Body = TakeSpare(spareBody);
                b.Bytes = TakeSpare(spareBytes);
            }
            return b;
        }

        public static void Return(Buffers b)
        {
            if (b == null) return;
            lock (gate)
            {
                Keep(spareBody, b.Body);
                Keep(spareBytes, b.Bytes);
            }
            b.Body = b.Bytes = null;
        }

        // the largest spare: the next atlas fits it most often
        static byte[] TakeSpare(WeakReference<byte[]>[] spares)
        {
            int best = -1;
            byte[] found = null;
            for (int i = 0; i < spares.Length; i++)
                if (spares[i].TryGetTarget(out var a) && (found == null || a.Length > found.Length)) { found = a; best = i; }
            if (best >= 0) spares[best].SetTarget(null);
            return found;
        }

        // into a free place, else in place of the smallest spare when it is smaller
        static void Keep(WeakReference<byte[]>[] spares, byte[] a)
        {
            if (a == null) return;
            int smallest = -1, smallestLength = int.MaxValue;
            for (int i = 0; i < spares.Length; i++)
            {
                if (!spares[i].TryGetTarget(out var had)) { spares[i].SetTarget(a); return; }
                if (had.Length < smallestLength) { smallest = i; smallestLength = had.Length; }
            }
            if (smallestLength < a.Length) spares[smallest].SetTarget(a);
        }
    }

    /// <summary>
    /// <see cref="Read(CacheStore, string, string, out int, out double, out string)"/> into <paramref name="buffers"/>: the
    /// image's bytes are the first <c>len</c> of <c>bytes</c>, valid until the buffers read again or go back (no array per image).
    /// </summary>
    public static (ImageBlob.Kind kind, int w, int h, ArraySegment<byte> bytes)? Read(CacheStore store, string piece, string key, Buffers buffers,
        out int size, out double readMs, out string diff)
    {
        size = 0;
        diff = null;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            int n = store.Read(piece, key, ref buffers.Body);
            readMs = sw.Elapsed.TotalMilliseconds;
            if (n >= 0)
            {
                size = n;
                var (kind, w, h, len) = ImageBlob.Read(buffers.Body.AsSpan(0, n), ref buffers.Bytes);
                return (kind, w, h, new ArraySegment<byte>(buffers.Bytes, 0, len));
            }
        }
        catch (Exception e) { readMs = sw.Elapsed.TotalMilliseconds; diff = "unreadable: " + e.GetType().Name + ": " + e.Message; }
        if (File.Exists(store.PathOf(piece, key)))
        {
            diff ??= "damaged";
            store.Remove(piece, key);
        }
        return null;
    }

    /// <summary>
    /// The first difference of a decoded body and the archive file it was made from, or null: the pixels (or the file) are
    /// compared directly, with no encode and no second decode.
    /// </summary>
    public static string Compare((ImageBlob.Kind kind, int w, int h, byte[] bytes) cached, byte[] dds)
    {
        var rgba = DdsPixels.ToRgba(dds, out int w, out int h);
        var kind = rgba != null ? ImageBlob.Kind.Rgba : ImageBlob.Kind.File;
        if (rgba == null) { w = 0; h = 0; }
        if (kind != cached.kind || w != cached.w || h != cached.h) return $"{cached.kind} {cached.w}x{cached.h} cached, {kind} {w}x{h} read";
        return (rgba ?? dds).AsSpan().SequenceEqual(cached.bytes) ? null : "bytes differ";
    }

    /// <summary>
    /// The largest DDS file that is read from the archive each time and has no cache file. A reader takes about 2 ms longer per MB
    /// for it than for the cache file (nearly all of it the inflate), which several readers make up for. What a window draws lies
    /// below it (5.6 MB at most in both clients' files); above it are full-screen pictures, up to 14.7 MB each.
    /// </summary>
    public const long DirectMost = 6_000_000;

    /// <summary>
    /// A DDS file straight from the archive into <paramref name="buffers"/>, as <see cref="Encode"/> would keep it: its pixels, or the
    /// file itself when the pixel code does not take it. The bytes are valid until the buffers read again or go back.
    /// </summary>
    public static (ImageBlob.Kind kind, int w, int h, ArraySegment<byte> bytes) ReadArchive(PackSet packs, string archive, string entry, Buffers buffers)
    {
        int n = packs.Read(archive, entry, ref buffers.Bytes);
        var d = buffers.Bytes.AsSpan(0, n);
        // the header words of an A8R8G8B8 file: the format of every atlas of both clients
        if (n >= 128 && d[..4].SequenceEqual("DDS "u8) && (Word(d, 80) & (4 | 1 | 0x20000)) == 1 && Word(d, 88) == 32
            && Word(d, 92) == 0x00ff0000 && Word(d, 96) == 0x0000ff00 && Word(d, 100) == 0x000000ff && Word(d, 104) == 0xff000000)
        {
            int w = (int)Word(d, 16), h = (int)Word(d, 12);
            if (w >= 0 && h >= 0 && 128 + (long)w * h * 4 <= n)
            {
                SwizzleInPlace(d.Slice(128, w * h * 4));
                return (ImageBlob.Kind.Rgba, w, h, new ArraySegment<byte>(buffers.Bytes, 128, w * h * 4));
            }
        }
        var file = d.ToArray();
        return DdsPixels.ToRgba(file, out int rw, out int rh) is { } rgba ? (ImageBlob.Kind.Rgba, rw, rh, rgba) : (ImageBlob.Kind.File, 0, 0, file);
    }

    static uint Word(ReadOnlySpan<byte> d, int at) => System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(d[at..]);

    // DdsPixels.SwizzleBgra over its own source: that reads and writes 16 bytes as one, but what is left over byte by byte
    internal static void SwizzleInPlace(Span<byte> px)
    {
        int whole = System.Runtime.Intrinsics.Vector128.IsHardwareAccelerated ? px.Length & ~15 : 0;
        DdsPixels.SwizzleBgra(px[..whole], px, true);
        Span<byte> own = stackalloc byte[16];
        for (var rest = px[whole..]; rest.Length >= 4; rest = rest[Math.Min(16, rest.Length)..])
        {
            var from = own[..(Math.Min(16, rest.Length) & ~3)];
            rest[..from.Length].CopyTo(from);
            DdsPixels.SwizzleBgra(from, rest, true);
        }
    }

    /// <summary>
    /// Removes the cache files earlier versions wrote for <paramref name="files"/> (piece and key), which are read from the archive
    /// now: by their exact names, so nothing else in the folder goes. What a linked folder holds is somewhere else, and may be
    /// another's: it stays. A file that cannot go now (another client has it open) is tried again at the next start. The files removed.
    /// </summary>
    public static int RemoveCopies(CacheStore store, IEnumerable<(string Piece, string Key)> files)
    {
        HashSet<string> there;
        try
        {
            // the store's folder and the one that holds every store
            var dir = new DirectoryInfo(Path.TrimEndingDirectorySeparator(Path.GetFullPath(store.Dir)));
            if (!dir.Exists || dir.LinkTarget != null || dir.Parent?.LinkTarget != null) return 0;
            there = Directory.GetFiles(store.Dir, "atlas-*").Select(Path.GetFileName).ToHashSet(StringComparer.Ordinal);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; }
        if (there.Count == 0) return 0;
        int gone = 0;
        foreach (var (piece, key) in files)
        {
            var f = store.PathOf(piece, key);
            if (!there.Contains(Path.GetFileName(f))) continue;
            try { File.Delete(f); gone++; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return gone;
    }

    /// <summary>What <see cref="BuildAll"/> did.</summary>
    public readonly record struct Built(int Listed, int Current, int Done, int Failed, long Bytes, double CheckMs, double BuildMs);

    /// <summary>
    /// The workers of a build: one per core but one, as many as a quarter of the memory the process may use holds at
    /// <see cref="WorkerBytes"/> each (an archive file, its pixels, up to 64 MB for a 4096 square atlas, and the encoder's
    /// buffer of the same size), so a small machine builds with fewer and a large one is not held to a fixed count.
    /// </summary>
    public static int Workers => WorkersFor(Environment.ProcessorCount, GC.GetGCMemoryInfo().TotalAvailableMemoryBytes);

    /// <summary>The most one build worker holds at once (a 4096 square atlas: file, pixels, encoder buffer, written body).</summary>
    public const long WorkerBytes = 256L << 20;

    /// <summary>The largest encode buffer a build pools (LZ4's worst case for a 4096 square atlas); a larger one is not kept.</summary>
    const int EncodeBufferMax = 128 << 20;

    /// <summary><see cref="Workers"/> for a machine of <paramref name="cores"/> cores and <paramref name="memory"/> bytes.</summary>
    public static int WorkersFor(int cores, long memory) =>
        (int)Math.Clamp(Math.Min(cores - 1, memory / 4 / WorkerBytes), 1, 64);

    /// <summary>
    /// Writes the file of every name whose file is not <see cref="CacheStore.Current"/> (at the setup step every body is
    /// read and checked, so a damaged or partial file is built again; at a launch the header alone is read): the name's
    /// archive file (<paramref name="read"/>) encoded and written for the key <paramref name="key"/> gives. A name that
    /// fails is told to <paramref name="failed"/> and left to the archive read; the others are built.
    /// </summary>
    public static Built BuildAll(CacheStore store, IReadOnlyList<string> names, Func<string, string> piece, Func<string, string> key,
        Func<string, byte[]> read, Action<double> progress = null, Action<string, Exception> failed = null, int workers = 0)
    {
        var opts = new ParallelOptions { MaxDegreeOfParallelism = workers > 0 ? workers : Workers };
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var current = new bool[names.Count];
        Parallel.For(0, names.Count, opts, i =>
        {
            try { current[i] = store.Current(piece(names[i]), key(names[i])); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        });
        var missing = names.Where((n, i) => !current[i]).ToList();
        double checkMs = sw.Elapsed.TotalMilliseconds;
        if (missing.Count == 0) return new Built(names.Count, names.Count, 0, 0, 0, checkMs, 0);
        Directory.CreateDirectory(store.Dir);
        sw.Restart();
        int done = 0, bad = 0;
        long bytes = 0;
        // the encode buffers: this build's own pool (one per worker, up to a 4096 square atlas's), dropped with the build
        var pool = System.Buffers.ArrayPool<byte>.Create(EncodeBufferMax, opts.MaxDegreeOfParallelism);
        Parallel.ForEach(missing, opts, n =>
        {
            try
            {
                var body = Encode(read(n), pool);
                store.Write(piece(n), key(n), body, onlyConfig: true);
                Interlocked.Add(ref bytes, body.Length);
                Interlocked.Increment(ref done);
            }
            catch (Exception e)
            {
                Interlocked.Increment(ref bad);
                failed?.Invoke(n, e);
            }
            progress?.Invoke((double)(Volatile.Read(ref done) + Volatile.Read(ref bad)) / missing.Count);
        });
        return new Built(names.Count, names.Count - missing.Count, done, bad, bytes, checkMs, sw.Elapsed.TotalMilliseconds);
    }
}
