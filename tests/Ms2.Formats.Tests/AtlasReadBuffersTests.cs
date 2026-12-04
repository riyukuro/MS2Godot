using System.Diagnostics;
using Ms2.Formats.Cache;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// An atlas's cache file read into the reused buffers (<see cref="ImageCache.Buffers"/>) gives the pixels the array read
/// gives, which are the archive file's own, and a repeat read allocates no array of the body or of the pixels.
/// </summary>
[NonParallelizable]   // GC.GetAllocatedBytesForCurrentThread around the reads
[DataFixture]
public class AtlasReadBuffersTests
{
    /// <summary>A read into kept buffers allocates the file stream and the header, never the body or the pixels.</summary>
    const long RepeatReadCap = 16 * 1024;

    static readonly string[] ChapterBook = { "UIChapterBook_I1.dds", "UIChapterBook_I4.dds", "UIChapterBook_IE.dds", "UIChapterBook_I17.dds", "UIChapterBook_I21.dds" };

    string dir;

    [SetUp]
    public void MakeDir()
    {
        dir = Path.Combine(Path.GetTempPath(), "ms2-atlasbuffers-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
    }

    [TearDown]
    public void RemoveDir()
    {
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }

    static string Piece(string n) => "atlas-" + Path.GetFileName(n).ToLowerInvariant();

    /// <summary>
    /// The spare buffers outlive the young collections between two atlas opens (only a full collection may free them), a
    /// returned set is emptied, and a reader that takes them while another has them gets none.
    /// </summary>
    [Test]
    public void SpareBuffersOutliveYoungCollections()
    {
        Drain();
        var (body, bytes) = ReturnPair();
        GC.Collect(0, GCCollectionMode.Forced, blocking: true);
        GC.Collect(1, GCCollectionMode.Forced, blocking: true);
        var b = ImageCache.Buffers.Take();
        var other = ImageCache.Buffers.Take();
        try
        {
            Assert.That(ReferenceEquals(b.Body, body), Is.True, "the body buffer is the spare");
            Assert.That(ReferenceEquals(b.Bytes, bytes), Is.True, "the pixel buffer is the spare");
            Assert.That(other.Body is null && other.Bytes is null, Is.True, "a second reader gets none");
        }
        finally
        {
            ImageCache.Buffers.Return(other);
            ImageCache.Buffers.Return(b);
        }
    }

    /// <summary>
    /// The atlases a dialog's open reads ahead on a worker each hold a set until the main thread makes their images: as many
    /// as <see cref="ImageCache.Buffers.Spares"/> sets returned are all kept and taken again (the next opens allocate none of
    /// them), and one more reader gets none. With a single spare (the former shape) the second reader got no arrays.
    /// </summary>
    [Test]
    public void SeveralReadersSetsAreKept()
    {
        Drain();
        var sets = new ImageCache.Buffers[ImageCache.Buffers.Spares];
        var arrays = new HashSet<byte[]>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < sets.Length; i++)
        {
            sets[i] = ImageCache.Buffers.Take();
            sets[i].Body = new byte[(1 + i) << 20];
            sets[i].Bytes = new byte[(2 + i) << 20];
            arrays.Add(sets[i].Body);
            arrays.Add(sets[i].Bytes);
        }
        foreach (var b in sets) ImageCache.Buffers.Return(b);
        var again = new ImageCache.Buffers[sets.Length];
        try
        {
            for (int i = 0; i < again.Length; i++)
            {
                again[i] = ImageCache.Buffers.Take();
                Assert.That(again[i].Body != null && arrays.Remove(again[i].Body), Is.True, $"reader {i + 1} gets a kept body buffer");
                Assert.That(again[i].Bytes != null && arrays.Remove(again[i].Bytes), Is.True, $"reader {i + 1} gets a kept pixel buffer");
            }
            Assert.That(again[0].Bytes.Length, Is.EqualTo((1 + sets.Length) << 20), "the largest spare goes first");
            var more = ImageCache.Buffers.Take();
            Assert.That(more.Body is null && more.Bytes is null, Is.True, "a reader past the kept sets gets none");
        }
        finally
        {
            foreach (var b in again) ImageCache.Buffers.Return(b);
        }
    }

    // the spares other tests left are taken, so the ones a test returns are the only ones
    static void Drain()
    {
        for (int i = 0; i <= ImageCache.Buffers.Spares; i++)
        {
            var b = ImageCache.Buffers.Take();
            if (b.Body is null && b.Bytes is null) return;
        }
    }

    // the set is taken and returned here, so nothing but the spare holds it once this returns
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static (byte[] body, byte[] bytes) ReturnPair()
    {
        var b = ImageCache.Buffers.Take();
        b.Body = new byte[4 << 20];
        b.Bytes = new byte[16 << 20];
        var pair = (b.Body, b.Bytes);
        ImageCache.Buffers.Return(b);
        Assert.That(b.Length, Is.Zero, "a returned set is emptied");
        return pair;
    }

    [Test]
    [GameData]
    public void ChapterBookAtlasesReadTheSamePixelsIntoReusedBuffers()
    {
        using var packs = new PackSet(DataSets.Dir());
        var names = ChapterBook.Select(n => packs.FindByFileName("Resource/Gfx", n)).Where(n => n != null).ToList();
        Assert.That(names, Is.Not.Empty, "no chapter book atlas in the data");
        var store = new CacheStore(dir);
        string Key(string n) => CacheStore.Key(Piece(n), "test", "test");
        ImageCache.BuildAll(store, names, Piece, Key, n => packs.Read("Resource/Gfx", n), workers: 1);

        var buffers = new ImageCache.Buffers();
        foreach (var n in names)
        {
            var old = ImageCache.Read(store, Piece(n), Key(n), out _, out _, out string diff);
            Assert.That(old, Is.Not.Null, $"{n}: {diff}");
            Assert.That(ImageCache.Compare(old.Value, packs.Read("Resource/Gfx", n)), Is.Null, n + ": the array read against the archive");
            var pooled = ImageCache.Read(store, Piece(n), Key(n), buffers, out _, out _, out diff);
            Assert.That(pooled, Is.Not.Null, $"{n}: {diff}");
            var (kind, w, h, bytes) = pooled.Value;
            Assert.That((kind, w, h), Is.EqualTo((old.Value.kind, old.Value.w, old.Value.h)), n);
            Assert.That(bytes.AsSpan().SequenceEqual(old.Value.bytes), Is.True, n + ": the pixels");
        }

        // the repeat reads: the old shape (an array of the body and one of the pixels per atlas) against the kept buffers
        long oldBytes = 0, newBytes = 0, cachedBytes = 0;
        double oldMs = 0, newMs = 0;
        foreach (var n in names)
        {
            long b0 = GC.GetAllocatedBytesForCurrentThread();
            var sw = Stopwatch.StartNew();
            var r = ImageCache.Read(store, Piece(n), Key(n), out int size, out _, out _);
            oldMs += sw.Elapsed.TotalMilliseconds;
            oldBytes += GC.GetAllocatedBytesForCurrentThread() - b0;
            cachedBytes += size;
            Assert.That(r, Is.Not.Null);
        }
        foreach (var n in names)
        {
            long b0 = GC.GetAllocatedBytesForCurrentThread();
            var sw = Stopwatch.StartNew();
            var r = ImageCache.Read(store, Piece(n), Key(n), buffers, out _, out _, out _);
            newMs += sw.Elapsed.TotalMilliseconds;
            long used = GC.GetAllocatedBytesForCurrentThread() - b0;
            newBytes += used;
            Assert.That(r, Is.Not.Null);
            Assert.That(used, Is.LessThanOrEqualTo(RepeatReadCap), n + ": a read into kept buffers");
        }
        TestContext.Out.WriteLine($"{DataSets.Var}: {names.Count} chapter book atlases, {cachedBytes / 1048576.0:F2} MB cached; array read {oldBytes / 1048576.0:F2} MB {oldMs:F1} ms, "
            + $"kept buffers {newBytes / 1024.0:F1} KB {newMs:F1} ms (buffers {buffers.Length / 1048576.0:F2} MB)");
    }
}
