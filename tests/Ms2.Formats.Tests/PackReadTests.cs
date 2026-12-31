using Maple2.File.IO;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

[DataFixture]
[NonParallelizable]   // reads the process-wide PackSet counters and runs its own parallel loop (about 4 GB on the GMS2 data)
public class PackReadTests
{
    /// <summary>PackSet.Read takes its own cheaper route to an entry's bytes; they must equal the package reader's.</summary>
    [Test]
    [GameData]
    public void ReadMatchesThePackageReaderByteForByte()
    {
        var data = DataSets.Dir();
        var packs = new PackSet(data);
        var rnd = new Random(7);
        int checkedEntries = 0;
        foreach (var archive in new[] { "Resource/Exported", "Resource/Model/Map", "Resource/Model/Character", "Resource/Image", "Resource/Gfx", "Xml", "Resource/Model/Effect", "Resource/Model/Textures" })
        {
            var path = Path.Combine(data, archive + ".m2d");
            if (!File.Exists(path)) continue;
            using var reader = new M2dReader(path);
            foreach (var entry in reader.Files.OrderBy(_ => rnd.Next()).Take(40))
            {
                var name = entry.Name.Replace('\\', '/');
                Assert.That(packs.Read(archive, name), Is.EqualTo(reader.GetBytes(entry)), $"{archive}: {name}");
                checkedEntries++;
            }
        }
        Assert.That(checkedEntries, Is.GreaterThan(0));
    }

    /// <summary>The in-place XOR of the movie archive's entries gives the package's own routine's bytes (CryptoManager.EncryptXor,
    /// private), for every pack version with an XOR key, at lengths around the 2048-byte key and with 0-3 tail bytes.</summary>
    [Test]
    public void TheInPlaceXorMatchesThePackagesRoutine()
    {
        var encryptXor = typeof(M2dReader).Assembly.GetType("Maple2.File.IO.Crypto.CryptoManager")!
            .GetMethod("EncryptXor", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var rnd = new Random(11);
        int versions = 0;
        foreach (var version in Enum.GetValues<Maple2.File.IO.Crypto.Common.PackVersion>())
        {
            try { Maple2.File.IO.Crypto.Keys.CipherKeys.GetXorKey(version, out var key); if (key == null) continue; }
            catch (Exception) { continue; }
            versions++;
            foreach (int length in new[] { 0, 1, 3, 4, 5, 2047, 2048, 2049, 2051, 4096, 10_003 })
            {
                var data = new byte[length];
                rnd.NextBytes(data);
                var expected = (byte[])encryptXor.Invoke(null, new object[] { version, data.Clone(), (uint)length, (uint)length })!;
                var parts = (byte[])data.Clone();
                PackSet.Xor(version, data);
                Assert.That(data, Is.EqualTo(expected), $"{version}, {length} bytes");
                Maple2.File.IO.Crypto.Keys.CipherKeys.GetXorKey(version, out var xorKey);
                for (int at = 0, n; at < length; at += n)
                    PackSet.XorAt(xorKey, parts.AsSpan(at, n = Math.Min(length - at, rnd.Next(1, 3000))), at, length);
                Assert.That(parts, Is.EqualTo(expected), $"{version}, {length} bytes in parts");
            }
        }
        Assert.That(versions, Is.GreaterThan(0));
    }

    /// <summary>A movie archive entry (XOR) reads to a whole .usm: its first chunk is the CRID directory.</summary>
    [Test]
    [GameData]
    public void AMovieEntryReadsToAUsmFile()
    {
        var packs = new PackSet(DataSets.Dir());
        string archive = MovieFiles.ArchivesOf(DataSets.Dir())[0];
        string entry = packs.List(archive).First(n => n.EndsWith(".usm", StringComparison.OrdinalIgnoreCase));
        var usm = packs.Read(archive, entry);
        Assert.That(System.Text.Encoding.ASCII.GetString(usm, 0, 4), Is.EqualTo("CRID"), entry);
    }

    /// <summary>A XORed entry's stream gives the bytes <see cref="PackSet.Read"/> gives from any place on, for any length: inside a
    /// key's run, over its end, and over the last bytes that are no whole word.</summary>
    [Test]
    [GameData]
    public void AMovieEntryReadsInPlaceFromAnywhere()
    {
        using var packs = new PackSet(DataSets.Dir());
        var random = new Random(7);
        var tails = new HashSet<int>();
        foreach (var archive in MovieFiles.ArchivesOf(DataSets.Dir()))
            foreach (var entry in packs.List(archive).Where(n => n.EndsWith(".usm", StringComparison.OrdinalIgnoreCase)).Take(12))
            {
                using var s = packs.OpenRead(archive, entry);
                Assert.That(s.CanSeek, Is.True, entry);
                if (s.Length > 30 << 20) continue;
                var whole = packs.Read(archive, entry);
                Assert.That(s.Length, Is.EqualTo(whole.Length), entry);
                tails.Add(whole.Length & 3);
                for (int i = 0; i < 300; i++)
                {
                    int at = i % 3 == 0 ? Math.Max(0, whole.Length - random.Next(1, 40)) : random.Next(whole.Length);
                    int n = Math.Min(whole.Length - at, random.Next(1, i % 2 == 0 ? 40 : 9000));
                    var part = new byte[n];
                    s.Position = at;
                    s.ReadExactly(part);
                    if (!part.AsSpan().SequenceEqual(whole.AsSpan(at, n))) Assert.Fail($"{entry}: {n} bytes at {at} of {whole.Length}");
                }
                s.Position = whole.Length;
                Assert.That(s.ReadByte(), Is.EqualTo(-1), entry);
            }
        Assert.That(tails, Is.Not.Empty);
        TestContext.Out.WriteLine("lengths past a whole word: " + string.Join(" ", tails.Order()));
    }

    /// <summary>Entry sizes a damaged or cut-off install can claim: every way to read the entry refuses it before it makes a
    /// buffer of that size, and the entry reads again with its own sizes.</summary>
    [Test]
    [GameData]
    public void AnEntryWhoseSizesDoNotFitItsArchiveIsRefused()
    {
        const string Name = "Xml";
        const System.Reflection.BindingFlags Fields = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        using var packs = new PackSet(DataSets.Dir());
        string entry = packs.List(Name).First(n => n.EndsWith(".xml", StringComparison.OrdinalIgnoreCase));
        var whole = packs.Read(Name, entry);
        var open = (System.Collections.IDictionary)typeof(PackSet).GetField("open", Fields)!.GetValue(packs)!;
        var archive = open[Name]!;
        var heads = (NameTable)archive.GetType().GetField("Names", Fields)!.GetValue(archive)!;
        int row = heads.Find(entry);
        var own = heads[row];
        // The length of the opened file: a data folder can hold links, and a link has a length of its own.
        long length;
        using (var file = File.OpenHandle(PackSet.ResolveFile(DataSets.Dir(), Name + ".m2d"))) length = RandomAccess.GetLength(file);
        var bad = new (string What, PackIndex.Head Head)[]
        {
            ("a stored size past 2 GB", own with { EncodedFileSize = 0x90000000 }),
            ("a stored size past the archive's end", own with { EncodedFileSize = 0x7fff0000 }),
            ("an offset past the archive's end", own with { Offset = (ulong)length + 1 }),
            ("an offset that wraps", own with { Offset = ulong.MaxValue - 4 }),
            ("an entry cut off by the archive's end", own with { Offset = (ulong)length - own.EncodedFileSize + 1 }),
            ("a size no inflate of its bytes gives", own with { FileSize = (ulong)own.EncodedFileSize * 1032 + 1 }),
            ("a size past 2 GB", own with { FileSize = 0x90000000 }),
        };
        foreach (var (what, head) in bad)
        {
            heads[row] = head;
            long before = GC.GetAllocatedBytesForCurrentThread();
            Assert.Throws<InvalidDataException>(() => packs.Read(Name, entry), "Read: " + what);
            Assert.Throws<InvalidDataException>(() => packs.ReadRented(Name, entry, out _, out _), "ReadRented: " + what);
            Assert.Throws<InvalidDataException>(() => packs.OpenRead(Name, entry).Dispose(), "OpenRead: " + what);
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.LessThan(1 << 20), what);
        }
        heads[row] = own;
        Assert.That(packs.Read(Name, entry), Is.EqualTo(whole));
    }

    /// <summary>OpenRead's inflate is held to the entry's size, as Read's exact-size buffer and its one-byte overrun read are.</summary>
    [Test]
    public void TheStreamedInflateChecksTheEntrySize()
    {
        var text = System.Text.Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("<ms2><skill id=\"1\"/></ms2>", 500)));
        var packed = new MemoryStream();
        using (var z = new System.IO.Compression.ZLibStream(packed, System.IO.Compression.CompressionLevel.Optimal, true)) z.Write(text);
        byte[] ReadAll(long size)
        {
            using var s = new PackSet.InflateStream(packed.ToArray(), size);
            var o = new MemoryStream();
            s.CopyTo(o, 777);
            return o.ToArray();
        }
        Assert.That(ReadAll(text.Length), Is.EqualTo(text));
        Assert.Throws<InvalidDataException>(() => ReadAll(text.Length + 1), "fewer bytes than the size");
        Assert.Throws<InvalidDataException>(() => ReadAll(text.Length - 1), "more bytes than the size");
    }

    /// <summary>Every table file read in parts (more packed bytes than one part) gives the bytes <see cref="PackSet.Read"/> gives.</summary>
    [Test]
    [GameData]
    public void TheTableFilesReadInPartsAreTheWholeReads()
    {
        using var packs = new PackSet(DataSets.Dir());
        var large = packs.List("Xml").Where(n => packs.EntryOf("Xml", n) is { } e && e.EncodedFileSize > PackSet.PackedPart && ((uint)e.BufferFlag & 0xff000009) == 0xee000009).ToArray();
        Assert.That(large, Is.Not.Empty);
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.ForEach(large, new ParallelOptions { MaxDegreeOfParallelism = 4 }, name =>
        {
            var whole = packs.Read("Xml", name);
            using var s = packs.OpenRead("Xml", name);
            var piece = new byte[32 << 10];
            int at = 0;
            for (int n; (n = s.Read(piece, 0, piece.Length)) > 0; at += n)
                if (at + n > whole.Length || !piece.AsSpan(0, n).SequenceEqual(whole.AsSpan(at, n))) { failures.Add($"{name} at {at}"); return; }
            if (at != whole.Length) failures.Add($"{name}: {at} of {whole.Length}");
        });
        Assert.That(failures, Is.Empty);
        TestContext.Out.WriteLine($"{large.Length} entries");
    }

    /// <summary>What lies behind the point a reader stops at is not read; a reader that comes to a damaged part gets the data error the
    /// tables take for a file that does not read.</summary>
    [Test]
    public void AStreamReadInPartsStopsWithItsReader()
    {
        var random = new Random(3);
        var noise = new byte[300_000];
        random.NextBytes(noise);
        string text = Convert.ToHexString(noise);
        using var small = new SmallPack(("a.xml", text));
        small.Damage("a.xml", b => b.Span[^1000..].Fill((byte)'*'));       // no base64
        using var packs = small.Open();
        Assert.That(packs.EntryOf("Xml", "a.xml").EncodedFileSize, Is.GreaterThan(3 * PackSet.PackedPart));
        var first = new byte[50_000];
        using (var s = packs.OpenRead("Xml", "a.xml"))
        {
            s.ReadExactly(first);
            Assert.That(System.Text.Encoding.ASCII.GetString(first), Is.EqualTo(text[..first.Length]));
            Assert.Throws<InvalidDataException>(() => s.CopyTo(Stream.Null));
        }
    }

    /// <summary>Entries whose packed bytes end around the end of a part and around a cipher block after it, read in pieces of several
    /// sizes: the last part may be a single group of base64, or end inside a block.</summary>
    [TestCase(1)]
    [TestCase(2)]
    public void AnEntryThatEndsAtTheEdgeOfAPartReadsWhole(int parts)
    {
        const int part = PackSet.PackedPart / 4 * 3;
        foreach (int over in new[] { -16, -1, 0, 1, 2, 3, 15, 16, 17 })
        {
            string text = SmallPack.TextOfPacked(parts * part + over);
            using var small = new SmallPack(("a.xml", text));
            using var packs = small.Open();
            var want = System.Text.Encoding.ASCII.GetBytes(text);
            Assert.That(packs.EntryOf("Xml", "a.xml").CompressedFileSize, Is.EqualTo(parts * part + over));
            Assert.That(packs.Read("Xml", "a.xml"), Is.EqualTo(want), $"{over}");
            foreach (int piece in new[] { 1, 4099, want.Length + 1 })
            {
                using var s = packs.OpenRead("Xml", "a.xml");
                var got = new byte[want.Length + 1];
                int at = 0;
                for (int n; (n = s.Read(got, at, Math.Min(piece, got.Length - at))) > 0;) at += n;
                Assert.That(at, Is.EqualTo(want.Length), $"{over}, pieces of {piece}");
                Assert.That(got.AsSpan(0, at).SequenceEqual(want), $"{over}, pieces of {piece}");
                Assert.That(s.Read(got, 0, 1), Is.Zero, "read again at the end");
            }
        }
    }

    /// <summary>A streamed entry with a wrong byte anywhere, or whose archive ends inside it, gives an error the tables take for a file
    /// that does not read, never the end of a shorter file; and however a reader ends, its buffer goes back to the pool.</summary>
    [Test]
    public void ADamagedEntryReadInPartsIsAnErrorAndGivesItsBufferBack()
    {
        string text = SmallPack.TextOfPacked(PackSet.PackedPart / 4 * 3 * 3 + 5);
        void Damaged(string what, Action<SmallPack> damage)
        {
            var pool = (Ms2.Formats.Cache.SparePool<byte>)PackSet.Buffers;
            int held = -1;
            for (int time = 0; time < 6; time++)                  // more readers than the pool holds buffers of a size
            {
                using var small = new SmallPack(("a.xml", text));
                using var packs = small.Open();
                var s = packs.OpenRead("Xml", "a.xml");           // before the damage: an archive too short for the entry gives no stream
                damage(small);
                var error = Assert.Catch(() => s.CopyTo(Stream.Null), what);
                Assert.That(Ms2.Formats.Text.TableXml.Unreadable(error), $"{what}: {error}");
                s.Dispose();
                s.Dispose();
                if (held < 0) held = pool.Held(PackSet.PackedPart);
                Assert.That(pool.Held(PackSet.PackedPart), Is.EqualTo(held).And.Positive, what);
            }
        }
        foreach (int at in new[] { 0, 1000, PackSet.PackedPart - 1, PackSet.PackedPart, 2 * PackSet.PackedPart + 7 })
        {
            Damaged($"another letter at {at}", p => p.Damage("a.xml", b => b.Span[at] = b.Span[at] == (byte)'A' ? (byte)'B' : (byte)'A'));
            Damaged($"no letter at {at}", p => p.Damage("a.xml", b => b.Span[at] = (byte)'*'));
            Damaged($"an end of the text at {at / 4 * 4}", p => p.Damage("a.xml", b => "AA=="u8.CopyTo(b.Span[(at / 4 * 4)..])));
        }
        foreach (int left in new[] { 0, 5000, PackSet.PackedPart, 2 * PackSet.PackedPart + 1 })
            Damaged($"the archive ends after {left}", p => p.Cut(left));
    }

    /// <summary>Readers of one entry side by side, each at its own pace, and one that is closed in the middle: every one gets the entry.</summary>
    [Test]
    public void ReadersOfOneEntryDoNotDisturbEachOther()
    {
        string text = SmallPack.TextOfPacked(PackSet.PackedPart / 4 * 3 * 4 + 11);
        using var small = new SmallPack(("a.xml", text));
        using var packs = small.Open();
        var want = System.Text.Encoding.ASCII.GetBytes(text);
        var wrong = new System.Collections.Concurrent.ConcurrentBag<int>();
        Parallel.For(0, 64, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            using var s = packs.OpenRead("Xml", "a.xml");
            var got = new byte[want.Length];
            int at = 0, end = i % 3 == 0 ? want.Length / 3 : want.Length;
            for (int n; at < end && (n = s.Read(got, at, Math.Min(500 + i * 777, end - at))) > 0;) at += n;
            if (at != end || !got.AsSpan(0, at).SequenceEqual(want.AsSpan(0, end))) wrong.Add(i);
        });
        Assert.That(wrong, Is.Empty);
    }

    /// <summary>The platform-AES route (and <see cref="PackSet.OpenRead"/>'s streamed inflate) against the package reader over
    /// 4000+ entries of every archive under the data folder.</summary>
    [TestCase(4096)]
    [TestCase(256 << 10)]   // Android's
    [GameData]
    public void PlatformAesMatchesThePackageReaderOverEveryArchive(int piece)
    {
        int was = PackSet.KeystreamPiece;
        PackSet.KeystreamPiece = piece;
        try { MatchesThePackageReader(); }
        finally { PackSet.KeystreamPiece = was; }
    }

    static void MatchesThePackageReader()
    {
        var data = DataSets.Dir();
        var packs = new PackSet(data);
        // the counters are static and other tests read through PackSet too: this test checks only what its own reads add
        // (the fixture is NonParallelizable, so no other fixture reads meanwhile)
        long hits0 = PackSet.FastAesHits, misses0 = PackSet.FastAesMisses, fallbacks0 = PackSet.Fallbacks;
        int total = 0, skipped = 0;
        // archives whose index the client does not open (empty XmlDebug on KMS2_DEV) have nothing to read
        var files = Directory.GetFiles(data, "*.m2d", SearchOption.AllDirectories)
            .Where(f => PackIndex.Opens(Path.ChangeExtension(f, ".m2h")))
            .Where(f => !PackIndex.IsSplit(Path.ChangeExtension(f, ".m2h"))).ToArray();   // the package opens no archive of several files (SplitArchiveTests)
        Assert.That(files, Is.Not.Empty);
        Array.Sort(files, StringComparer.Ordinal);
        // one task per archive: each has its own reader and its own seeded shuffle, so the sample does not depend on the schedule
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(0, files.Length, i =>
        {
            var path = files[i];
            var archive = Path.ChangeExtension(Path.GetRelativePath(data, path), null).Replace('\\', '/');
            var rnd = new Random(11 + i);
            using var reader = new M2dReader(path);
            var all = reader.Files.ToList();
            int take = Math.Min(all.Count, Math.Max(250, 12000 / files.Length));
            int done = 0, skip = 0;
            foreach (var entry in all.OrderBy(_ => rnd.Next()).Take(take))
            {
                var name = entry.Name.Replace('\\', '/');
                byte[] want;
                try { want = reader.GetBytes(entry); }
                catch (Exception) { skip++; continue; }   // the package cannot read it either (no baseline to compare)
                var got = packs.Read(archive, name);
                if (got == null || !got.AsSpan().SequenceEqual(want)) { failures.Add($"{archive}: {name}"); break; }
                // the streamed form: the same bytes, read in small pieces
                using (var s = packs.OpenRead(archive, name))
                {
                    var streamed = new MemoryStream();
                    var piece = new byte[1000];
                    for (int n; (n = s.Read(piece, 0, piece.Length)) > 0;) streamed.Write(piece, 0, n);
                    if (!streamed.ToArray().AsSpan().SequenceEqual(want)) { failures.Add($"{archive}: {name} (stream)"); break; }
                }
                done++;
            }
            Interlocked.Add(ref total, done);
            Interlocked.Add(ref skipped, skip);
        });
        Assert.That(failures, Is.Empty, "entries whose bytes differ from the package reader's");
        TestContext.Out.WriteLine($"skipped {skipped}");
        long hits = PackSet.FastAesHits - hits0, misses = PackSet.FastAesMisses - misses0, fallbacks = PackSet.Fallbacks - fallbacks0;
        TestContext.Out.WriteLine($"entries {total}, fast {hits}, AES misses {misses}, package fallbacks {fallbacks}");
        Assert.That(total, Is.GreaterThanOrEqualTo(4000));
        Assert.That(hits, Is.GreaterThan(0));
        // every route off the fast path is counted (a null from the AES route for any reason, any read that ends in GetBytes)
        Assert.That(misses, Is.EqualTo(0));
        Assert.That(fallbacks, Is.EqualTo(0));
    }

    /// <summary>What an entry's stamp rests on (<see cref="PackSet.StampOf"/>): the picture entries are deflated, and the last four
    /// bytes a deflated entry stores, decoded, are the Adler-32 of its own bytes. A sample of every archive's textures.</summary>
    [Test]
    [GameData]
    public void AStoredTextureEndsInItsOwnChecksum()
    {
        var root = DataSets.Dir();
        using var packs = new PackSet(root);
        var sample = new List<(string Archive, string Name)>();
        int all = 0, none = 0;
        foreach (var archive in PackIndex.Archives(Path.GetFullPath(root)))
        {
            var dds = packs.List(archive).Where(n => n.EndsWith(".dds", StringComparison.OrdinalIgnoreCase)).ToList();
            all += dds.Count;
            for (int i = 0; i < dds.Count; i += Math.Max(1, dds.Count / 60)) sample.Add((archive, dds[i]));
        }
        Assert.That(sample, Has.Count.GreaterThan(200));
        var bad = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.ForEach(sample, at =>
        {
            if (packs.StampOf(at.Archive, at.Name) is not { } stamp) { Interlocked.Increment(ref none); return; }
            var plain = packs.Read(at.Archive, at.Name);
            var stored = packs.PackedEnd(at.Archive, at.Name);
            uint a = 1, b = 0;
            foreach (byte x in plain) { a = (a + x) % 65521; b = (b + a) % 65521; }
            if (stored != (b << 16 | a)) bad.Add($"{at.Archive}/{at.Name}: {stored:x8}, its bytes {b << 16 | a:x8}");
            if (stamp.Size != plain.Length) bad.Add($"{at.Archive}/{at.Name}: size {stamp.Size} of {plain.Length}");
        });
        TestContext.Out.WriteLine($"{all} textures, {sample.Count} read, {none} without a stamp");
        Assert.That(bad, Is.Empty);
        Assert.That(none, Is.LessThan(sample.Count / 20));
    }

    /// <summary>An entry the platform-AES route turns down before its in-place decode (not an AES flag, no key) still holds
    /// the bytes as read, so the package's decrypt runs on them without a second read from the archive file.</summary>
    [Test]
    [GameData]
    public void AMissBeforeTheDecodeReadsTheEntryOnce()
    {
        var data = DataSets.Dir();
        var packs = new PackSet(data);
        var name = packs.List("Xml").OrderBy(n => n, StringComparer.Ordinal)
            .First(n => packs.EntryOf("Xml", n) is { } e && ((uint)e.BufferFlag & 0xff000000) != 0xff000000 && ((uint)e.BufferFlag & 9) == 9
                && ((uint)e.BufferFlag & 0xee000000) == 0xee000000);
        var entry = packs.EntryOf("Xml", name);
        var flag = entry.BufferFlag;
        try
        {
            packs.SetBufferFlag("Xml", name, (Maple2.File.IO.Crypto.Common.Encryption)((uint)flag & ~0xee000000u));
            long misses0 = PackSet.FastAesMisses, reads0 = PackSet.EncodedReads;
            try { packs.Read("Xml", name); } catch (Exception) { }   // whatever the package's decrypt makes of the flag
            Assert.That((PackSet.FastAesMisses - misses0, PackSet.EncodedReads - reads0), Is.EqualTo((1L, 1L)), name);
        }
        finally { packs.SetBufferFlag("Xml", name, flag); }
    }

    /// <summary>A read costs its output only: the encoded bytes are read into a pooled buffer, the base64 decodes in place
    /// and the AES keystream is made a chunk at a time, so no array as large as the entry is made besides the result (the
    /// streamed read: none, its buffer goes back to the pool when the stream is disposed).</summary>
    [Test]
    [GameData]
    public void ALargeEntryReadAllocatesTheOutputOnly()
    {
        var data = DataSets.Dir();
        var packs = new PackSet(data);
        int checkedEntries = 0;
        var piece = new byte[4096];
        foreach (var archive in new[] { "Xml", "Resource/Exported", "Resource/Model/Map" })
        {
            var path = Path.Combine(data, archive + ".m2d");
            if (!File.Exists(path)) continue;
            using var reader = new M2dReader(path);
            var big = reader.Files.Where(f => f.FileHeader.EncodedFileSize > 256 * 1024 && f.FileHeader.FileSize < 64 << 20)
                .OrderByDescending(f => f.FileHeader.EncodedFileSize).Take(4).ToList();
            foreach (var entry in big)
            {
                var name = entry.Name.Replace('\\', '/');
                long encoded = entry.FileHeader.EncodedFileSize, size = (long)entry.FileHeader.FileSize;
                packs.Read(archive, name);   // the archive's index is opened once, not counted
                // The read pool holds its large spares weakly, so a full collection from another fixture's memory pressure
                // frees the warm one and the read below would make its buffer anew. Holding the spare here keeps it in
                // the pool for both reads; what is measured is the same (a read that takes the pool's buffer).
                var spare = PackSet.Buffers.Rent(checked((int)encoded));
                PackSet.Buffers.Return(spare);
                long before = GC.GetAllocatedBytesForCurrentThread();
                var got = packs.Read(archive, name);
                long read = GC.GetAllocatedBytesForCurrentThread() - before;
                Assert.That(got, Has.Length.EqualTo(size), name);
                Assert.That(read, Is.LessThan(size + 64 * 1024), $"{archive}: {name} read ({encoded} encoded, {size} out)");
                before = GC.GetAllocatedBytesForCurrentThread();
                long streamed = 0;
                using (var s = packs.OpenRead(archive, name))
                    for (int n; (n = s.Read(piece, 0, piece.Length)) > 0;) streamed += n;
                long open = GC.GetAllocatedBytesForCurrentThread() - before;
                Assert.That(streamed, Is.EqualTo(size), name);
                Assert.That(open, Is.LessThan(64 * 1024), $"{archive}: {name} stream ({encoded} encoded)");
                GC.KeepAlive(spare);
                checkedEntries++;
            }
        }
        Assert.That(checkedEntries, Is.GreaterThan(0));
    }

    /// <summary>A rented read (a texture upload's bytes) holds the entry's bytes as Read gives them, for stored and
    /// zlib entries alike, and read again it makes no array the size of the entry (the buffer comes from the read pool
    /// and goes back after the upload).</summary>
    [Test]
    [GameData]
    public void ARentedReadMatchesReadWithoutANewArray()
    {
        var data = DataSets.Dir();
        var packs = new PackSet(data);
        var rnd = new Random(5);
        int rentedCount = 0;
        foreach (var archive in new[] { "Resource/Model/Textures", "Resource/Image", "Xml" })
        {
            var path = Path.Combine(data, archive + ".m2d");
            if (!File.Exists(path)) continue;
            using var reader = new M2dReader(path);
            foreach (var entry in reader.Files.Where(f => f.FileHeader.FileSize is > 64 * 1024 and < 4 << 20).OrderBy(_ => rnd.Next()).Take(20))
            {
                var name = entry.Name.Replace('\\', '/');
                var expected = packs.Read(archive, name);
                var first = packs.ReadRented(archive, name, out _, out bool firstRented);   // fills the pool's bucket for this size
                if (firstRented) PackSet.Return(first);
                long before = GC.GetAllocatedBytesForCurrentThread();
                var got = packs.ReadRented(archive, name, out int length, out bool rented);
                long made = GC.GetAllocatedBytesForCurrentThread() - before;
                Assert.That(got.AsSpan(0, length).SequenceEqual(expected), Is.True, $"{archive}: {name}");
                if (rented)
                {
                    rentedCount++;
                    PackSet.Return(got);
                    Assert.That(made, Is.LessThan(32 * 1024), $"{archive}: {name} rented read of {length} bytes");
                }
            }
        }
        Assert.That(rentedCount, Is.GreaterThan(0));
    }

    /// <summary>The read buffers stay bounded: reads on every core at once (a field load) leave at most the read pool's
    /// arrays held (4 of each size up to 4 MB, under 32 MB), where the shared pool kept an array per core and size (~95 MB
    /// after this burst on a 32-core box) until gen2 collections trimmed them.</summary>
    [Test]
    [GameData]
    public void ParallelReadsLeaveABoundedPool()
    {
        var data = DataSets.Dir();
        var packs = new PackSet(data);
        var sample = new List<(string Archive, string Name)>();
        var rnd = new Random(11);
        foreach (var archive in new[] { "Resource/Model/Textures", "Resource/Model/Map", "Resource/Model/Character", "Resource/Model/Effect", "Resource/Image" })
        {
            var path = Path.Combine(data, archive + ".m2d");
            if (!File.Exists(path)) continue;
            using var reader = new M2dReader(path);
            var all = reader.Files.Where(f => f.FileHeader.FileSize < 64 << 20).Select(f => f.Name.Replace('\\', '/')).ToList();
            foreach (var name in all.OrderBy(_ => rnd.Next()).Take(600)) sample.Add((archive, name));
            packs.Read(archive, sample[^1].Name);   // the archive's index is opened before the count
        }
        Assert.That(sample, Is.Not.Empty);
        long Live() { GC.Collect(2, GCCollectionMode.Forced, true, true); GC.WaitForPendingFinalizers(); GC.Collect(2, GCCollectionMode.Forced, true, true); return GC.GetTotalMemory(true); }
        long before = Live();
        for (int round = 0; round < 3; round++)
            Parallel.ForEach(sample, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(Environment.ProcessorCount, 16) }, s => packs.Read(s.Archive, s.Name));
        long held = Live() - before;
        GC.KeepAlive(packs);
        Assert.That(held, Is.LessThan(40L << 20), $"held after {sample.Count * 3} parallel reads on {Environment.ProcessorCount} cores");
    }

    /// <summary>Archives opened side by side by Prefetch (and by reads from several threads at once) hold the same entries and bytes as opened one by one.</summary>
    [Test]
    [GameData]
    public void ArchivesOpenedSideBySideReadTheSameAsOneByOne()
    {
        var data = DataSets.Dir();
        var names = new[] { "Resource/Exported", "Resource/Model/Map", "Resource/Model/Effect", "Resource/Model/Npc", "Resource/Image", "Xml" }
            .Where(n => File.Exists(Path.Combine(data, n + ".m2d"))).ToArray();
        Assert.That(names, Is.Not.Empty);
        var serial = new PackSet(data);
        var side = new PackSet(data);
        side.Prefetch(names);
        side.Prefetch(names);   // a second request while the first is still opening
        foreach (var n in names)
        {
            var want = serial.List(n).OrderBy(x => x, StringComparer.Ordinal).ToList();
            var got = side.List(n).OrderBy(x => x, StringComparer.Ordinal).ToList();
            Assert.That(got, Is.EqualTo(want), n);
            var pick = want.Where((_, i) => i % Math.Max(1, want.Count / 12) == 0).Take(12);
            Parallel.ForEach(pick, e => Assert.That(side.Read(n, e), Is.EqualTo(serial.Read(n, e)), $"{n}: {e}"));
        }
    }

    [Test]
    public void PrefetchOfAMissingArchiveLeavesTheReadToReport()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ms2pf-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "Resource"));
        try
        {
            var packs = new PackSet(dir);
            packs.Prefetch("Resource/Nope", "Resource/Nope");
            Thread.Sleep(100);
            Assert.Throws<FileNotFoundException>(() => packs.Read("Resource/Nope", "a.txt"));
            Assert.Throws<FileNotFoundException>(() => packs.List("Resource/Nope"));
        }
        finally { Directory.Delete(dir, true); }
    }
}
