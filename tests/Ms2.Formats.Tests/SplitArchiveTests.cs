using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Maple2.File.IO.Crypto.Common;
using Maple2.File.IO.Crypto.Keys;
using Ms2.Formats.Cache;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// Archives whose entries lie in several part files beside one index (versions 3 and 4, the Chinese client's big archives;
/// CMS2FileString::Open @0x1406bd250). The archives here are made by the test, so it runs without any game data.
/// </summary>
[NonParallelizable]   // sets process-wide hooks the product reads
[DataFixture]
public class SplitArchiveTests
{
    const uint Plain = 0, Zlib = 9, Aes = 0xee000000, AesZlib = Aes | Zlib, Xor = 0xff000000, XorZlib = Xor | Zlib;

    sealed record File_(string Name, string Part, uint Flag, byte[] Bytes, int Wrong = 0);

    string root;

    [SetUp]
    public void NewDataDir()
    {
        root = Path.Combine(Path.GetTempPath(), "ms2-split-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "Resource", "Model"));
    }

    [TearDown]
    public void DeleteDataDir()
    {
        foreach (var f in Directory.GetFiles(root, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
        Directory.Delete(root, true);
    }

    static byte[] Bytes(int seed, int n)
    {
        var b = new byte[n];
        new Random(seed).NextBytes(b.AsSpan(0, n / 2));   // half noise, half zeros: deflates, and to a length of its own
        return b;
    }

    static readonly File_[] Files =
    {
        new("map/a.nif", "0b9", AesZlib, Bytes(1, 5000)),
        new("map/b.nif", "0b9", Aes, Bytes(2, 333)),
        new("map/c.nif", "f21", Zlib, Bytes(3, 9000)),
        new("map/d.nif", "f21", Plain, Bytes(4, 70)),
        new("movie/e.usm", "f21", Xor, Bytes(5, 6001)),
        new("movie/f.usm", "77a", XorZlib, Bytes(6, 4099)),
        new("own.txt", "", AesZlib, Encoding.UTF8.GetBytes("in the archive's own file")),
    };

    static byte[] Deflate(byte[] b)
    {
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Optimal, true)) z.Write(b);
        return ms.ToArray();
    }

    // AES-CTR (the counter is the iv, big-endian) as base64 text, keyed by the size before the coding: the reader's way backwards
    static byte[] Encrypt(PackVersion v, byte[] b)
    {
        CipherKeys.GetKeyAndIV(v, (uint)b.Length, out var key, out var iv);
        using var aes = System.Security.Cryptography.Aes.Create();
        aes.Key = key;
        var o = (byte[])b.Clone();
        for (int at = 0; at < o.Length; at += 16)
        {
            var ks = aes.EncryptEcb(iv, PaddingMode.None);
            for (int i = at; i < Math.Min(o.Length, at + 16); i++) o[i] ^= ks[i - at];
            for (int k = 15; k >= 0 && ++iv[k] == 0; k--) { }
        }
        return Encoding.ASCII.GetBytes(Convert.ToBase64String(o));
    }

    static (byte[] Encoded, int Packed) Encode(PackVersion v, uint flag, byte[] b)
    {
        var packed = (flag & Zlib) == Zlib ? Deflate(b) : b;
        if ((flag & Xor) == Xor)
        {
            var x = (byte[])packed.Clone();
            PackSet.Xor(v, x);
            return (x, packed.Length);
        }
        return ((flag & Aes) == Aes ? Encrypt(v, packed) : packed, packed.Length);
    }

    /// <summary>Writes the archive: CPackStreamVer3Data (ms2filestring.h), the file list, the table; each part with its entries in order.</summary>
    void WriteArchive(string archive, PackVersion v, IReadOnlyList<File_> files, Func<string, string> relist = null, Action<byte[]> retable = null, Action<byte[]> rehead = null)
    {
        var path = Path.Combine(root, archive);
        var parts = new Dictionary<string, MemoryStream>();
        var table = new MemoryStream();
        var tw = new BinaryWriter(table);
        var list = new StringBuilder();
        for (int i = 0; i < files.Count; i++)
        {
            var f = files[i];
            if (!parts.TryGetValue(f.Part, out var part)) parts[f.Part] = part = new MemoryStream();
            var (enc, packed) = Encode(v, f.Flag, f.Bytes);
            tw.Write(f.Flag); tw.Write(i + 1); tw.Write((uint)enc.Length); tw.Write(0);
            tw.Write((ulong)packed); tw.Write((ulong)(f.Bytes.Length + f.Wrong)); tw.Write((ulong)part.Position);
            part.Write(enc);
            list.Append(f.Part == "" ? $"{i + 1},{f.Name}\r\n" : $"{i + 1},{f.Part},{f.Name}\r\n");
        }
        var l = Encoding.UTF8.GetBytes(relist == null ? list.ToString() : relist(list.ToString()));
        var rows = table.ToArray();
        retable?.Invoke(rows);
        var (le, lp) = Encode(v, AesZlib, l);
        var (te, tp) = Encode(v, AesZlib, rows);
        using (var w = new BinaryWriter(File.Create(path + ".m2h")))
        {
            w.Write((uint)v); w.Write(files.Count); w.Write(0);
            w.Write((ulong)tp); w.Write((ulong)te.Length);
            w.Write((ulong)l.Length); w.Write((ulong)lp); w.Write((ulong)le.Length);
            w.Write((ulong)table.Length);
            w.Write(le); w.Write(te);
        }
        if (rehead != null)
        {
            var all = File.ReadAllBytes(path + ".m2h");
            rehead(all);
            File.WriteAllBytes(path + ".m2h", all);
        }
        foreach (var (name, ms) in parts) File.WriteAllBytes(path + (name == "" ? "" : "_" + name) + ".m2d", ms.ToArray());
    }

    const string Map = "Resource/Model/Map";

    static void ReadsAll(PackSet packs, string archive = Map, Func<File_, bool> only = null)
    {
        foreach (var f in Files.Where(only ?? (_ => true)))
        {
            Assert.That(packs.Read(archive, f.Name.ToUpperInvariant()), Is.EqualTo(f.Bytes), f.Name);
            using var s = packs.OpenRead(archive, f.Name);
            var ms = new MemoryStream();
            s.CopyTo(ms);
            Assert.That(ms.ToArray(), Is.EqualTo(f.Bytes), f.Name + " (stream)");
            var r = packs.ReadRented(archive, f.Name, out int n, out bool rented);
            Assert.That(r.AsSpan(0, n).ToArray(), Is.EqualTo(f.Bytes), f.Name + " (rented)");
            if (rented) PackSet.Return(r);
        }
    }

    [TestCase(PackVersion.OS2F)]
    [TestCase(PackVersion.PS2F)]
    public void EveryEntryReadsFromItsPart(PackVersion v)
    {
        WriteArchive(Map, v, Files);
        using var packs = new PackSet(root);
        Assert.That(packs.List(Map), Is.EqualTo(Files.Select(f => f.Name)));
        Assert.That(packs.FindByFileName(Map, "E.USM"), Is.EqualTo("movie/e.usm"));
        ReadsAll(packs);
        Assert.That(packs.MissingPart(), Is.Null);
        Assert.That(PackIndex.Archives(root), Is.EqualTo(new[] { Map }));
        Assert.That(packs.FilesOf(Map).Select(Path.GetFileName), Is.EqualTo(new[] { "Map_0b9.m2d", "Map_f21.m2d", "Map_77a.m2d", "Map.m2d", "Map.m2h" }));
    }

    /// <summary>The keystream's piece (<see cref="PackSet.KeystreamPiece"/>: 4 KB, on Android 256 KB) changes no byte of any kind of
    /// entry, and a large one asks the platform's AES once per piece.</summary>
    [TestCase(4096, 98, 98)]
    [TestCase(256 << 10, 2, 9)]
    [TestCase(16 * 4099, 7, 9)]
    public void ThePieceOfTheKeystreamChangesNoByte(int piece, int calls, int inParts)
    {
        var big = new byte[400_000];
        new Random(9).NextBytes(big);
        // 400,000 bytes are 97.7 pieces of 4 KB, 1.5 of 256 KB and 6.1 of 65,584 bytes
        var files = Files.Concat(new[] { new File_("big.aes", "0b9", Aes, big), new File_("big.zlib", "0b9", AesZlib, big), new File_("big.xor", "f21", XorZlib, big) }).ToArray();
        WriteArchive(Map, PackVersion.OS2F, files);
        int was = PackSet.KeystreamPiece;
        try
        {
            PackSet.KeystreamPiece = piece;
            using var packs = new PackSet(root);
            ReadsAll(packs);
            foreach (var f in files) Assert.That(packs.Read(Map, f.Name).AsSpan().SequenceEqual(f.Bytes), Is.True, f.Name);
            long before = PackSet.AesCalls, misses = PackSet.FastAesMisses;
            Assert.That(packs.Read(Map, "big.aes").Length, Is.EqualTo(big.Length));
            Assert.That(PackSet.AesCalls - before, Is.EqualTo(calls));
            Assert.That(PackSet.FastAesMisses, Is.EqualTo(misses));
            // read as a stream it comes in 9 parts of 48 KB, each its own pieces, the counter going on from one to the next
            before = PackSet.AesCalls;
            var streamed = new MemoryStream();
            using (var s = packs.OpenRead(Map, "big.zlib")) s.CopyTo(streamed);
            Assert.That(streamed.ToArray().AsSpan().SequenceEqual(big), Is.True);
            Assert.That(PackSet.AesCalls - before, Is.EqualTo(inParts));
        }
        finally { PackSet.KeystreamPiece = was; }
    }

    /// <summary>The counter is one number of 128 bits, big-endian: its lower half carries into its upper one, and that one wraps.</summary>
    [Test]
    public void TheCounterCarries()
    {
        foreach (var (hi0, lo0) in new[] { (0UL, 0UL), (5UL, ulong.MaxValue - 1), (ulong.MaxValue, ulong.MaxValue - 2), (0x00ffffffffffffffUL, ulong.MaxValue) })
        {
            ulong hi = hi0, lo = lo0;
            var got = new byte[16 * 6];
            PackSet.Counters(got.AsSpan(0, 32), ref hi, ref lo);
            PackSet.Counters(got.AsSpan(32), ref hi, ref lo);
            var iv = new byte[16];
            BinaryPrimitives.WriteUInt64BigEndian(iv, hi0);
            BinaryPrimitives.WriteUInt64BigEndian(iv.AsSpan(8), lo0);
            for (int b = 0; b < 6; b++)
            {
                Assert.That(got.AsSpan(b * 16, 16).SequenceEqual(iv), Is.True, $"{hi0:x} {lo0:x} block {b}");
                for (int k = 15; k >= 0 && ++iv[k] == 0; k--) { }
            }
        }
    }

    /// <summary>The stamp of an entry (<see cref="PackSet.StampOf"/>) is the same at every start and another one after any change of
    /// the entry: other bytes of the same length in an archive of the same time, a touched, a renamed or another data folder's archive.</summary>
    [Test]
    public void AnEntrysStampChangesWithTheEntry()
    {
        var part = Path.Combine(root, Map + "_0b9.m2d");
        var time = new DateTime(2026, 5, 4, 3, 2, 1, DateTimeKind.Utc);
        PackSet.EntryStamp? Stamp(string entry = "map/a.nif", string archive = Map)
        {
            using var packs = new PackSet(root);
            return packs.StampOf(archive, entry);
        }
        // one deflated length for both: a stored block, so only the bytes and the checksum behind them differ
        var noise = new byte[3000];
        new Random(1).NextBytes(noise);
        var one = Files[0] with { Bytes = noise };
        noise = (byte[])noise.Clone();
        noise[7] ^= 1;
        var other = one with { Bytes = noise };

        WriteArchive(Map, PackVersion.OS2F, new[] { one, Files[2] });
        File.SetLastWriteTimeUtc(part, time);
        var first = Stamp();
        Assert.That(first, Is.Not.Null);
        Assert.That(Stamp("MAP\\A.nif".ToLowerInvariant()), Is.EqualTo(first), "either slash");
        Assert.That(Stamp("map/c.nif"), Is.Not.EqualTo(first));

        long length = new FileInfo(part).Length;
        WriteArchive(Map, PackVersion.OS2F, new[] { other, Files[2] });
        File.SetLastWriteTimeUtc(part, time);
        Assert.That(new FileInfo(part).Length, Is.EqualTo(length), "the case is one of the same length");
        var swapped = Stamp();
        Assert.That(swapped, Is.Not.EqualTo(first), "other bytes, same length and time");
        Assert.That(swapped.Value with { End = first.Value.End }, Is.EqualTo(first), "only the stored end tells them apart");

        File.SetLastWriteTimeUtc(part, time.AddSeconds(1));
        Assert.That(Stamp(), Is.Not.EqualTo(swapped), "a touched archive");
        File.SetLastWriteTimeUtc(part, time);
        Assert.That(Stamp(), Is.EqualTo(swapped));

        // the entry moved within its archive
        WriteArchive(Map, PackVersion.OS2F, new[] { Files[1], other, Files[2] });
        File.SetLastWriteTimeUtc(part, time);
        Assert.That(Stamp(), Is.Not.EqualTo(swapped), "another place");

        // the same entry of the same archive name in another folder, and in another archive of this one
        const string Other = "Resource/Model/Item";
        WriteArchive(Other, PackVersion.OS2F, new[] { Files[1], other, Files[2] });
        File.SetLastWriteTimeUtc(Path.Combine(root, Other + "_0b9.m2d"), time);
        var here = Stamp();
        var there = Stamp(archive: Other);
        Assert.That(there, Is.Not.EqualTo(here));
        Assert.That(there.Value with { Name = here.Value.Name }, Is.EqualTo(here), "only the name tells them apart");
        var old = root;
        var moved = Path.Combine(old, "second");
        Directory.CreateDirectory(Path.Combine(moved, "Resource", "Model"));
        foreach (var f in Directory.GetFiles(Path.Combine(old, "Resource", "Model"), "Map*"))
            File.Copy(f, Path.Combine(moved, "Resource", "Model", Path.GetFileName(f)));
        try
        {
            root = moved;
            Assert.That(Stamp(), Is.Not.EqualTo(here), "another data folder");
        }
        finally { root = old; }
    }

    /// <summary>The way of a kept texture over an archive that changes under it: the entry's stamp, its link and the store, asked as the
    /// game asks them. An archive of the same name, sizes and time with other bytes in one texture gives the new picture, and its
    /// untouched neighbour is still found without a read.</summary>
    [Test]
    public void AChangedArchiveNeverGivesTheOldKeptTexture()
    {
        var part = Path.Combine(root, Map + "_0b9.m2d");
        var kept = Path.Combine(root, "kept");
        var time = new DateTime(2026, 5, 4, 3, 2, 1, DateTimeKind.Utc);
        var old = new byte[3000];
        new Random(1).NextBytes(old);
        var same = new byte[2000];
        new Random(2).NextBytes(same);
        File_ A(byte[] b) => new("a.dds", "0b9", AesZlib, b);
        var neighbour = new File_("b.dds", "0b9", AesZlib, same);
        static byte[] Picture(byte[] file) => SHA256.HashData(file);   // 32 bytes: 8x8 of ETC2, another one for any other file

        int reads = 0;
        byte[] Visit(string entry)
        {
            using var packs = new PackSet(root);
            var links = new TextureLinks(kept);
            var store = new TextureStore(kept, 1 << 20);
            var stamp = packs.StampOf(Map, entry);
            Assert.That(stamp, Is.Not.Null);
            if (links.Find(stamp.Value, false) is { } link && store.Read(link.Key) is { } found) return found.Bytes;
            reads++;
            var file = packs.Read(Map, entry);
            var key = TextureStore.KeyOf(file);
            if (store.Read(key) is not { } picture)
                store.Write(key, picture = new TextureStore.Texture(8, 8, false, TextureStore.Layout.Etc2Rgb8, Picture(file)));
            if (links.Add(stamp.Value, false, TextureLinks.Link.Of(key, 0))) links.Write();
            return picture.Bytes;
        }
        void Put(byte[] a)
        {
            WriteArchive(Map, PackVersion.OS2F, new[] { A(a), neighbour });
            File.SetLastWriteTimeUtc(part, time);
        }

        Put(old);
        long length = new FileInfo(part).Length;
        var index = File.ReadAllBytes(Path.Combine(root, Map + ".m2h"));
        Assert.That(Visit("a.dds"), Is.EqualTo(Picture(old)));
        Assert.That(Visit("b.dds"), Is.EqualTo(Picture(same)));
        Assert.That(reads, Is.EqualTo(2));
        Assert.That(Visit("a.dds"), Is.EqualTo(Picture(old)));
        Assert.That(reads, Is.EqualTo(2), "the second visit reads nothing");

        // one bit at the front, in the middle, at the end; two bytes exchanged; all of it another
        var changes = new List<byte[]>();
        foreach (int at in new[] { 0, 1500, 2999 }) { var b = (byte[])old.Clone(); b[at] ^= 1; changes.Add(b); }
        var turned = (byte[])old.Clone();
        (turned[100], turned[101]) = (turned[101], turned[100]);
        Assert.That(turned[100], Is.Not.EqualTo(turned[101]));
        changes.Add(turned);
        var all = new byte[3000];
        new Random(77).NextBytes(all);
        changes.Add(all);
        foreach (var now in changes)
        {
            Put(now);
            Assert.That(new FileInfo(part).Length, Is.EqualTo(length), "the case is one of the same sizes");
            Assert.That(File.ReadAllBytes(Path.Combine(root, Map + ".m2h")), Is.EqualTo(index), "the case is one of the same index");
            int before = reads;
            Assert.That(Visit("a.dds"), Is.EqualTo(Picture(now)));
            Assert.That(reads, Is.EqualTo(before + 1));
            Assert.That(Visit("b.dds"), Is.EqualTo(Picture(same)));
            Assert.That(Visit("a.dds"), Is.EqualTo(Picture(now)));
            Assert.That(reads, Is.EqualTo(before + 1), "the neighbour and the later visit read nothing");
        }
        Put(old);
        Assert.That(Visit("a.dds"), Is.EqualTo(Picture(old)), "the old archive put back");
    }

    /// <summary>A damaged or cut entry ends as it does with the 4 KB piece whatever the piece is, in its first piece as in a later
    /// one: refused with the same words, and the reads after it are right.</summary>
    [TestCase(256 << 10)]
    [TestCase(16 * 4099)]
    public void ADamagedEntryFailsAsWithTheSmallPiece(int piece)
    {
        var big = new byte[600_000];
        new Random(9).NextBytes(big);
        const string Part = "Resource/Model/Map_0b9.m2d";
        var files = new[] { new File_("big.zlib", "0b9", AesZlib, big), new File_("big.aes", "0b9", Aes, big), Files[0] };
        WriteArchive(Map, PackVersion.OS2F, files);
        var path = Path.Combine(root, Part);
        var whole = File.ReadAllBytes(path);
        int one = Encode(PackVersion.OS2F, AesZlib, big).Encoded.Length;   // the first entry's bytes in the file, the second follows

        string Outcome(string entry, int way)
        {
            using var packs = new PackSet(root);
            try
            {
                if (way == 0) return Convert.ToHexString(SHA1.HashData(packs.Read(Map, entry)));
                if (way == 1)
                {
                    var b = packs.ReadRented(Map, entry, out int length, out bool rented);
                    var h = Convert.ToHexString(SHA1.HashData(b.AsSpan(0, length)));
                    if (rented) PackSet.Return(b);
                    return h;
                }
                using var s = packs.OpenRead(Map, entry);
                var ms = new MemoryStream();
                s.CopyTo(ms);
                return Convert.ToHexString(SHA1.HashData(ms.ToArray()));
            }
            catch (Exception e) { return e.GetType().Name + ": " + e.Message; }
        }
        // each: a letter that is another one, a byte that is none, an early end sign; in the 1st, 2nd and 3rd 256 KB; then the file cut there
        var cases = new List<(string Name, byte[] File)>();
        foreach (int at in new[] { 1000, 400_001, 750_002 })
            foreach (int start in new[] { 0, one })
            {
                byte[] With(byte b) { var f = (byte[])whole.Clone(); f[start + at] = b; return f; }
                cases.Add(($"letter {start}+{at}", With(whole[start + at] == (byte)'A' ? (byte)'B' : (byte)'A')));
                cases.Add(($"no letter {start}+{at}", With((byte)'!')));
                cases.Add(($"end sign {start}+{at}", With((byte)'=')));
                cases.Add(($"cut {start}+{at}", whole[..(start + at)]));
            }
        int was = PackSet.KeystreamPiece, refused = 0;
        var right = Convert.ToHexString(SHA1.HashData(big));
        try
        {
            foreach (var (name, file) in cases)
            {
                File.WriteAllBytes(path, file);
                foreach (var entry in new[] { "big.zlib", "big.aes" })
                    for (int way = 0; way < 3; way++)
                    {
                        PackSet.KeystreamPiece = 4096;
                        var small = Outcome(entry, way);
                        PackSet.KeystreamPiece = piece;
                        Assert.That(Outcome(entry, way), Is.EqualTo(small), $"{name}, {entry}, way {way}");
                        bool hit = name.Contains($" {(entry == "big.zlib" ? 0 : one)}+") || name.StartsWith("cut 0+");
                        Assert.That(small == right, Is.EqualTo(!hit), $"{name}, {entry}, way {way}: {small}");
                        // a letter that is another one is no error of its own (the package's reader has the last word); the others are
                        if (hit && !name.StartsWith("letter"))
                        {
                            Assert.That(small, Does.StartWith("InvalidDataException: ").And.Contain(name.StartsWith("cut") ? "its header does not fit" : "an entry does not read"), $"{name}, {entry}, way {way}");
                            refused++;
                        }
                    }
            }
            Assert.That(refused, Is.EqualTo(3 * (6 + 6 + 3 + 6)));
            File.WriteAllBytes(path, whole);
            for (int way = 0; way < 3; way++)
            {
                Assert.That(Outcome("big.zlib", way), Is.EqualTo(right));
                Assert.That(Outcome("big.aes", way), Is.EqualTo(right));
            }
        }
        finally { PackSet.KeystreamPiece = was; }
    }

    /// <summary>Only a deflated entry ends in a checksum of its bytes: no other has a stamp, nor has one that is not there or cut off.</summary>
    [Test]
    public void AnEntryWithoutAChecksumHasNoStamp()
    {
        WriteArchive(Map, PackVersion.OS2F, Files);
        using (var packs = new PackSet(root))
            foreach (var f in Files)
                Assert.That(packs.StampOf(Map, f.Name).HasValue, Is.EqualTo((f.Flag & Zlib) == Zlib), f.Name);
        using (var packs = new PackSet(root))
        {
            Assert.That(packs.StampOf(Map, "map/none.nif"), Is.Null);
            Assert.That(packs.StampOf("Resource/Model/None", "map/a.nif"), Is.Null);
        }
        var part = Path.Combine(root, Map + "_0b9.m2d");
        using (var s = File.OpenWrite(part)) s.SetLength(20);
        using (var packs = new PackSet(root)) Assert.That(packs.StampOf(Map, "map/a.nif"), Is.Null);
    }

    [Test]
    public void AnArchiveOfOneFileNamesItsTwoFilesUnopened()
    {
        using var packs = new PackSet(root);
        Assert.That(packs.FilesOf("Resource/Exported"), Is.EqualTo(new[] { ".m2d", ".m2h" }.Select(e => Path.Combine(root, "Resource", "Exported" + e))));
        Assert.That(packs.MissingPart(), Is.Null);
    }

    /// <summary>An entry whose stored size is not the inflated one goes to the package's own reader, which is handed the entry alone.</summary>
    [Test]
    public void ThePackagesReadTakesAnEntryOfAPart()
    {
        WriteArchive(Map, PackVersion.PS2F, new[] { Files[0], Files[1] with { Name = "x" }, Files[0] with { Name = "y", Bytes = Files[2].Bytes, Wrong = 1 } });
        File.SetAttributes(Path.Combine(root, Map + "_0b9.m2d"), FileAttributes.ReadOnly);
        using var packs = new PackSet(root);
        long before = PackSet.Fallbacks;
        Assert.That(packs.Read(Map, "y"), Is.EqualTo(Files[2].Bytes));
        Assert.That(PackSet.Fallbacks, Is.EqualTo(before + 1));
    }

    [Test]
    public void ReadOnlyPartsAndOtherLetterCasesRead()
    {
        WriteArchive(Map, PackVersion.OS2F, Files);
        var dir = Path.Combine(root, "Resource", "Model");
        File.Move(Path.Combine(dir, "Map_f21.m2d"), Path.Combine(dir, "map_F21.M2D"));
        File.Move(Path.Combine(dir, "Map.m2h"), Path.Combine(dir, "MAP.m2h"));
        foreach (var f in Directory.GetFiles(dir)) File.SetAttributes(f, FileAttributes.ReadOnly);
        using var packs = new PackSet(root);
        ReadsAll(packs);
        Assert.That(packs.MissingPart(), Is.Null);
    }

    /// <summary>A folder whose files are links to files kept elsewhere holds all its parts; a link that leads nowhere is a missing one.</summary>
    [Test]
    [Platform(Exclude = "Win", Reason = "making a link needs rights there")]
    public void PartsThatAreLinksRead()
    {
        WriteArchive(Map, PackVersion.OS2F, Files);
        var kept = Directory.CreateDirectory(Path.Combine(root, "kept")).FullName;
        foreach (var f in Directory.GetFiles(Path.Combine(root, "Resource", "Model"), "Map*"))
        {
            var target = Path.Combine(kept, Path.GetFileName(f) + ".bin");
            File.Move(f, target);
            File.CreateSymbolicLink(f, target);
        }
        using (var packs = new PackSet(root))
        {
            ReadsAll(packs);
            Assert.That(packs.MissingPart(), Is.Null);
        }
        File.Delete(Path.Combine(kept, "Map_f21.m2d.bin"));
        using (var packs = new PackSet(root)) Assert.That(packs.MissingPart(), Is.EqualTo("Resource/Model/Map_f21.m2d"));
    }

    [Test]
    public void AMissingPartIsNamedAndTheOthersRead()
    {
        WriteArchive(Map, PackVersion.OS2F, Files);
        File.Delete(Path.Combine(root, Map + "_f21.m2d"));
        using var packs = new PackSet(root);
        Assert.That(packs.MissingPart(), Is.EqualTo("Resource/Model/Map_f21.m2d"));
        foreach (var f in Files.Where(f => f.Part == "f21"))
        {
            Assert.That(packs.Exists(Map, f.Name), Is.True);
            Assert.That(() => packs.Read(Map, f.Name), Throws.InstanceOf<FileNotFoundException>().With.Property("FileName").EndsWith("Map_f21.m2d"), f.Name);
        }
        ReadsAll(packs, only: f => f.Part != "f21");
        Assert.That(packs.FilesOf(Map).Count(File.Exists), Is.EqualTo(4));
    }

    [Test]
    public void ACutPartFailsItsOwnEntriesOnly()
    {
        WriteArchive(Map, PackVersion.OS2F, Files);
        using (var fs = File.OpenWrite(Path.Combine(root, Map + "_0b9.m2d"))) fs.SetLength(fs.Length - 1);
        using var packs = new PackSet(root);
        Assert.That(() => packs.Read(Map, "map/b.nif"), Throws.InstanceOf<InvalidDataException>());
        ReadsAll(packs, only: f => f.Name != "map/b.nif");
    }

    /// <summary>A part a copy or a download left short is named as one that is missing is: the check of a picked folder asks this.</summary>
    [Test]
    public void ACutPartIsNamed()
    {
        WriteArchive(Map, PackVersion.OS2F, Files);
        using (var fs = File.OpenWrite(Path.Combine(root, Map + "_f21.m2d"))) fs.SetLength(fs.Length - 1);
        using var packs = new PackSet(root);
        Assert.That(packs.MissingPart(), Is.EqualTo("Resource/Model/Map_f21.m2d"));
    }

    /// <summary>Two parts in each other's place, as two versions' files mixed in one folder are: the reads say which file, in one
    /// kind of exception, and give no wrong bytes.</summary>
    [Test]
    public void SwappedPartsAreSaidToBeWrong()
    {
        var files = new[] { Files[0], Files[0] with { Name = "map/z.nif", Part = "f21", Bytes = Bytes(9, 5400) }, Files[1] with { Name = "map/y.nif", Part = "0b9", Bytes = Bytes(8, 900) } };
        WriteArchive(Map, PackVersion.OS2F, files);
        string a = Path.Combine(root, Map + "_0b9.m2d"), b = Path.Combine(root, Map + "_f21.m2d");
        File.Move(a, a + "x"); File.Move(b, a); File.Move(a + "x", b);
        using var packs = new PackSet(root);
        foreach (var f in files)
            Assert.That(() => packs.Read(Map, f.Name), Throws.InstanceOf<InvalidDataException>().With.Message.Contains("Map"), f.Name);
    }

    static readonly TestCaseData[] BadLists =
    {
        new TestCaseData((Func<string, string>)(l => l.Replace("2,0b9,", "1,0b9,")), null, null) { TestName = "ADamagedIndexSaysSo(two entries of one number)" },
        new TestCaseData((Func<string, string>)(l => l.Replace("2,0b9,", "0,0b9,")), null, null) { TestName = "ADamagedIndexSaysSo(number 0)" },
        new TestCaseData((Func<string, string>)(l => l.Replace("2,0b9,", "2000000000,0b9,")), null, null) { TestName = "ADamagedIndexSaysSo(number out of range)" },
        new TestCaseData((Func<string, string>)(l => l.Replace("2,0b9,", "-2,0b9,")), null, null) { TestName = "ADamagedIndexSaysSo(number below 0)" },
        new TestCaseData((Func<string, string>)(l => l[..l.IndexOf("3,")]), null, null) { TestName = "ADamagedIndexSaysSo(names missing)" },
        new TestCaseData((Func<string, string>)(l => l.Replace("2,0b9,", "2,/../../0b9,")), null, null) { TestName = "ADamagedIndexSaysSo(part outside the folder)" },
        new TestCaseData((Func<string, string>)(l => l.Replace("2,0b9,", "2,..\\0b9,")), null, null) { TestName = "ADamagedIndexSaysSo(part outside the folder, other slash)" },
        new TestCaseData(null, (Action<byte[]>)(t => BinaryPrimitives.WriteInt32LittleEndian(t.AsSpan(4), 7000)), null) { TestName = "ADamagedIndexSaysSo(header number out of range)" },
        new TestCaseData(null, null, (Action<byte[]>)(h => BinaryPrimitives.WriteUInt64LittleEndian(h.AsSpan(4 + 0x18), 1UL << 40))) { TestName = "ADamagedIndexSaysSo(list of a terabyte)" },
        new TestCaseData(null, null, (Action<byte[]>)(h => BinaryPrimitives.WriteUInt64LittleEndian(h.AsSpan(4 + 0x18), int.MaxValue))) { TestName = "ADamagedIndexSaysSo(list of two gigabytes)" },
        new TestCaseData(null, null, (Action<byte[]>)(h => BinaryPrimitives.WriteUInt64LittleEndian(h.AsSpan(4 + 0x30), 0x28UL << 30))) { TestName = "ADamagedIndexSaysSo(table of forty gigabytes)" },
        new TestCaseData(null, null, (Action<byte[]>)(h => BinaryPrimitives.WriteUInt64LittleEndian(h.AsSpan(4 + 0x10), ulong.MaxValue))) { TestName = "ADamagedIndexSaysSo(coded table past the file)" },
    };

    /// <summary>An index that does not hold together opens nothing: one exception that names the file, and no memory by a size it states.</summary>
    [TestCaseSource(nameof(BadLists))]
    public void ADamagedIndexSaysSo(Func<string, string> relist, Action<byte[]> retable, Action<byte[]> rehead)
    {
        WriteArchive(Map, PackVersion.OS2F, Files, relist, retable, rehead);
        long bytes = Alloc.Least(() =>
        {
            using var packs = new PackSet(root);
            Assert.That(() => packs.List(Map), Throws.InstanceOf<InvalidDataException>().With.Message.Contains("Map.m2h"));
        });
        Assert.That(bytes, Is.LessThan(8 << 20));
    }

    /// <summary>The index cut at every length and with every byte changed once: it lists nothing, reads as it was, or says it is damaged.</summary>
    [Test]
    public void AnyDamageToTheIndexIsAnswered()
    {
        WriteArchive(Map, PackVersion.PS2F, Files);
        var path = Path.Combine(root, Map + ".m2h");
        var good = File.ReadAllBytes(path);
        var other = new List<string>();
        void Try(byte[] bytes, string what)
        {
            File.WriteAllBytes(path, bytes);
            using var packs = new PackSet(root);
            try
            {
                foreach (var name in packs.List(Map).ToList())
                    try { packs.Read(Map, name); }
                    catch (Exception e) when (e is IOException or InvalidDataException) { }
            }
            catch (InvalidDataException) { }
            catch (FileNotFoundException) { }                  // the magic of an archive of one file, which is not there
            catch (Exception e) { other.Add($"{what}: {e.GetType().Name} {e.Message}"); }
        }
        for (int n = 0; n < good.Length; n++) Try(good[..n], "cut at " + n);
        for (int i = 0; i < good.Length; i++) { var b = (byte[])good.Clone(); b[i] ^= (byte)(1 + i * 37 % 255); Try(b, "byte " + i); }
        Assert.That(other, Is.Empty);
    }

    /// <summary>An entry past the first four gigabytes of its part (the file has a hole there, no such space is taken).</summary>
    [Test]
    public void AnEntryPastFourGigabytesReads()
    {
        if (!OperatingSystem.IsLinux()) Assert.Ignore("makes a file with a hole");
        const long far = 5L << 30;
        WriteArchive(Map, PackVersion.OS2F, Files, retable: t => BinaryPrimitives.WriteInt64LittleEndian(t.AsSpan(0x28 + 0x20), far));
        var path = Path.Combine(root, Map + "_0b9.m2d");
        var all = File.ReadAllBytes(path);
        int at = Encode(PackVersion.OS2F, AesZlib, Files[0].Bytes).Encoded.Length;
        using (var fs = File.OpenWrite(path)) { fs.Position = far; fs.Write(all.AsSpan(at)); }
        using var packs = new PackSet(root);
        ReadsAll(packs);
        Assert.That(packs.MissingPart(), Is.Null);
    }

    [Test]
    public void ManyThreadsReadOneSet()
    {
        WriteArchive(Map, PackVersion.OS2F, Files);
        using var packs = new PackSet(root);
        Parallel.For(0, 2000, i =>
        {
            var f = Files[i % Files.Length];
            if (!packs.Read(Map, f.Name).AsSpan().SequenceEqual(f.Bytes)) throw new Exception(f.Name);
        });
    }

    [Test]
    public void DisposeClosesTheParts()
    {
        if (!OperatingSystem.IsLinux()) Assert.Ignore("counts /proc/self/fd");
        WriteArchive(Map, PackVersion.OS2F, Files);
        int Open() => Directory.GetFiles("/proc/self/fd").Count(f => { try { return new FileInfo(f).LinkTarget?.StartsWith(root) == true; } catch (IOException) { return false; } });
        var packs = new PackSet(root);
        packs.List(Map);
        Assert.That(Open(), Is.Zero, "no part is opened before a read from it");
        ReadsAll(packs);
        Assert.That(Open(), Is.EqualTo(4));
        packs.Dispose();
        Assert.That(Open(), Is.Zero);
    }

    /// <summary>The data set's own split archives (the Chinese files have eight; the Korean and global ones none): every part is there and
    /// a sample of each part's entries reads to its stored size without the package's reader.</summary>
    [Test]
    [GameData]
    public void EveryPartOfTheDataReads()
    {
        var data = DataSets.Dir();
        var archives = PackIndex.Archives(data).Where(a => PackIndex.IsSplit(Path.Combine(data, a + ".m2h"))).ToList();
        if (archives.Count == 0) Assert.Ignore("no archive of several files in this data");
        using var packs = new PackSet(data);
        Assert.That(packs.MissingPart(), Is.Null);
        long before = PackSet.Fallbacks;
        var bad = new List<string>();
        foreach (var a in archives)
            foreach (var part in packs.List(a).Select(n => (Name: n, Entry: packs.EntryOf(a, n))).GroupBy(e => e.Entry.Part))
                foreach (var (name, e) in part.OrderBy(e => e.Entry.FileSize).Where((_, i) => i % Math.Max(1, part.Count() / 5) == 0))
                    if (e.FileSize < 32 << 20 && packs.Read(a, name).Length != (int)e.FileSize) bad.Add($"{a}_{part.Key}: {name}");
        Assert.That(bad, Is.Empty);
        Assert.That(PackSet.Fallbacks, Is.EqualTo(before));
    }

    [Test]
    public void AnEntrysHeaderTakesThirtyTwoBytes() =>
        Assert.That(System.Runtime.CompilerServices.Unsafe.SizeOf<PackIndex.Head>(), Is.EqualTo(32), "the part's place takes no room of its own, a size four bytes");
}
