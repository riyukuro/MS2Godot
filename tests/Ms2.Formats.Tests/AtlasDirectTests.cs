using Ms2.Formats.Cache;
using Ms2.Formats.Pack;
using Ms2.Formats.Pixels;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The UI atlases read from the archive each time (<see cref="ImageCache.ReadArchive"/>), and the end of the files that
/// earlier versions kept of them.</summary>
[NonParallelizable]     // takes the shared read buffers
[DataFixture]
public class AtlasDirectTests
{
    const string Gfx = "Resource/Gfx";
    string dir = "";

    [SetUp] public void Make() => dir = Directory.CreateTempSubdirectory("atlas-direct-").FullName;
    [TearDown] public void Clear() => Directory.Delete(dir, true);

    static string Piece(string file) => "atlas-" + Path.GetFileName(file).ToLowerInvariant();

    [Test]
    public void PixelsSwapInPlaceAsIntoAnotherArray()
    {
        var rnd = new Random(3);
        for (int pixels = 0; pixels < 70; pixels++)
        {
            var px = new byte[pixels * 4];
            rnd.NextBytes(px);
            var expected = new byte[px.Length];
            DdsPixels.SwizzleBgra(px, expected, true);
            ImageCache.SwizzleInPlace(px);
            Assert.That(px, Is.EqualTo(expected), $"{pixels} pixels");
        }
    }

    /// <summary>Every atlas of the client, small and large, so every picture a window can name: the bytes of the plain read and
    /// decode, into buffers that are used again.</summary>
    [Test]
    [GameData]
    public void EveryAtlasReadsTheSamePixelsFromTheArchive()
    {
        using var packs = new PackSet(DataSets.Dir());
        var names = packs.List(Gfx).Where(n => n.EndsWith(".dds", StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.That(names, Has.Count.GreaterThan(700));
        var wrong = new System.Collections.Concurrent.ConcurrentBag<string>();
        int direct = 0;
        Parallel.ForEach(names, new ParallelOptions { MaxDegreeOfParallelism = 6 }, () => new ImageCache.Buffers(), (n, _, buffers) =>
        {
            var dds = packs.Read(Gfx, n);
            if (packs.SizeOf(Gfx, n) != dds.Length) wrong.Add($"{n}: {packs.SizeOf(Gfx, n)} bytes by the index, {dds.Length} read");
            if (dds.Length <= ImageCache.DirectMost) Interlocked.Increment(ref direct);
            var (kind, w, h, bytes) = ImageCache.ReadArchive(packs, Gfx, n, buffers);
            if (ImageCache.Compare((kind, w, h, bytes.ToArray()), dds) is { } diff) wrong.Add($"{n}: {diff}");
            return buffers;
        }, _ => { });
        Assert.That(wrong, Is.Empty);
        Assert.That(direct, Is.GreaterThan(names.Count * 9 / 10), "most of them need no file");
        TestContext.Out.WriteLine($"{DataSets.Var}: {names.Count} atlases, {direct} without a cache file");
    }

    [Test]
    [GameData]
    public void ARepeatReadMakesNoArrayOfTheAtlas()
    {
        using var packs = new PackSet(DataSets.Dir());
        var names = packs.List(Gfx).Where(n => n.EndsWith(".dds", StringComparison.OrdinalIgnoreCase) && packs.SizeOf(Gfx, n) is > 1 << 20 and <= ImageCache.DirectMost)
            .Where((_, i) => i % 8 == 0).ToList();
        Assert.That(names, Is.Not.Empty);
        var buffers = new ImageCache.Buffers();
        ImageCache.ReadArchive(packs, Gfx, names.MaxBy(n => packs.SizeOf(Gfx, n))!, buffers);
        var made = new List<string>();
        foreach (var n in names)
        {
            long bytes = Alloc.Least(() => { ImageCache.ReadArchive(packs, Gfx, n, buffers); });
            if (bytes >= 64 * 1024) made.Add($"{n} {packs.SizeOf(Gfx, n)} {bytes}");
        }
        Assert.That(made, Is.Empty, $"{made.Count} of {names.Count}");
    }

    static readonly string[] Small = { "component_v1_i1.dds", "uishopdialog_i4.dds" };
    static string Key(string file) => CacheStore.Key(Piece(file), "data1", "form");

    [Test]
    public void TheFilesOfAtlasesReadDirectlyGoOnce()
    {
        var store = new CacheStore(dir);
        foreach (var n in Small.Append("bg_login_i3.dds")) store.Write(Piece(n), Key(n), new byte[] { 1 });
        // beside them: other kinds, another key of the same atlas, a name that only begins the same, a write under way
        string[] others =
        {
            "layout-component_v1-0123456789abcdef.bin", "font-neo-0123456789abcdef.bin", "Ms2.UiCode.dll", "atlas-component_v1_i1.dds-0123456789abcdef.bin",
            "atlas-component_v1_i1.dds.txt", "atlas-notes.txt", Path.GetFileName(store.PathOf(Piece(Small[0]), Key(Small[0]))) + ".tmp1",
        };
        foreach (var o in others) File.WriteAllText(Path.Combine(dir, o), "x");
        Directory.CreateDirectory(Path.Combine(dir, "atlas-folder"));
        var stay = Directory.GetFileSystemEntries(dir).Where(f => !Small.Any(n => f == store.PathOf(Piece(n), Key(n)))).Order().ToArray();
        Assert.That(stay, Has.Length.EqualTo(others.Length + 2));

        Assert.That(ImageCache.RemoveCopies(store, Small.Select(n => (Piece(n), Key(n)))), Is.EqualTo(2));
        Assert.That(Directory.GetFileSystemEntries(dir).Order(), Is.EqualTo(stay));
        Assert.That(ImageCache.RemoveCopies(store, Small.Select(n => (Piece(n), Key(n)))), Is.Zero, "a second start finds none");
    }

    [Test]
    public void ALinkedFolderAndAMissingOneAreLeftAlone()
    {
        var other = Directory.CreateTempSubdirectory("atlas-direct-other-").FullName;
        try
        {
            new CacheStore(other).Write(Piece(Small[0]), Key(Small[0]), new byte[] { 1 });
            var link = Path.Combine(dir, "link");
            try { Directory.CreateSymbolicLink(link, other); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Assert.Ignore("no symbolic links here: " + e.Message); }
            Assert.That(ImageCache.RemoveCopies(new CacheStore(link), new[] { (Piece(Small[0]), Key(Small[0])) }), Is.Zero);
            Assert.That(Directory.GetFiles(other), Has.Length.EqualTo(1));
            // the folder over it is the linked one
            var inside = Path.Combine(other, "data");
            new CacheStore(inside).Write(Piece(Small[0]), Key(Small[0]), new byte[] { 1 });
            Assert.That(ImageCache.RemoveCopies(new CacheStore(Path.Combine(link, "data")), new[] { (Piece(Small[0]), Key(Small[0])) }), Is.Zero);
            Assert.That(Directory.GetFiles(inside), Has.Length.EqualTo(1));
            Assert.That(ImageCache.RemoveCopies(new CacheStore(Path.Combine(dir, "none")), new[] { (Piece(Small[0]), Key(Small[0])) }), Is.Zero);
        }
        finally { Directory.Delete(other, true); }
    }
}
