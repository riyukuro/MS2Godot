using System.Buffers;
using System.Buffers.Binary;
using System.Buffers.Text;
using System.IO.Compression;
using System.Numerics;
using System.Security.Cryptography;
using System.Reflection;
using Microsoft.Win32.SafeHandles;
using Maple2.File.IO;
using Maple2.File.IO.Crypto;
using Maple2.File.IO.Crypto.Common;
using Maple2.File.IO.Crypto.Keys;
using Maple2.File.IO.Crypto.Stream;
using LoadTrace = Ms2.Formats.Cache.LoadTrace;

namespace Ms2.Formats.Pack;

/// <summary>
/// The player's own client data: opens m2d/m2h archives under the client's Data folder on demand and reads
/// entries by archive-relative name (case-insensitive).
/// </summary>
public sealed class PackSet : IDisposable
{
    public string DataDir { get; }
    readonly Dictionary<string, Archive> open = new(StringComparer.OrdinalIgnoreCase);
    readonly object gate = new();

    /// <summary>Values built from this pack set's data, keyed by their <see cref="PackCache{T}"/>; they live as long as the pack set.</summary>
    internal readonly System.Collections.Concurrent.ConcurrentDictionary<object, object> Owned = new(ReferenceEqualityComparer.Instance);

    sealed class Archive
    {
        public M2dReader Reader;                          // the package's reader, opened only for a read that falls back to it
        public string Path;
        public NameTable Names;                           // the entries' names and header fields
        public PackLayer Over;                            // what a server's data pack lays over them; null without a pack
        public SafeFileHandle Handle;                     // the archive file, opened on the first read of its own
        // a split archive (PackIndex.IsSplit) has these in place of the reader, the path and the handle
        public string Index;                              // its .m2h
        public string[] Parts;                            // its part files' names; null: the archive is one file
        public SafeFileHandle[] PartHandles;              // each opened on the first read from it
    }

    static PackSet session;
    static readonly object sessionLock = new();

    /// <summary>The pack set of this session: the client opens its archives once and keeps them across map changes, so every field
    /// load of the same Data folder gets the same one. It holds only the archive index, the open readers and pure-data caches.</summary>
    public static PackSet Shared(string dataDir)
    {
        lock (sessionLock)
        {
            if (session == null || !string.Equals(session.DataDir, dataDir, StringComparison.Ordinal))
                session = new PackSet(dataDir, string.Equals(offered.DataDir, dataDir, StringComparison.Ordinal) ? offered.Pack : null);
            return session;
        }
    }

    static (ServerPack Pack, string DataDir) offered;

    /// <summary>Takes back <see cref="Lay"/>, before the first <see cref="Shared"/>: the run is with other files after all.</summary>
    public static bool LayNone()
    {
        lock (sessionLock)
        {
            if (session != null) return false;
            offered = default;
            return true;
        }
    }

    /// <summary>From here on <see cref="Shared"/> gives the set of <paramref name="dataDir"/> with the pack laid over it. It comes before
    /// the first <see cref="Shared"/> of the run: what was read before it would stay the plain game's.</summary>
    public static void Lay(ServerPack pack, string dataDir)
    {
        lock (sessionLock)
        {
            if (session != null) throw new InvalidOperationException("the game data is open already");
            offered = (pack, dataDir);
        }
    }

    /// <summary>The data pack this run has, or null.</summary>
    public static ServerPack Offered { get { lock (sessionLock) return offered.Pack; } }

    /// <summary>The data pack this run lays over the files beside the archives in <paramref name="folder"/> (the data's <c>Sound</c>); null
    /// without one.</summary>
    public static ServerPack PackOver(string folder)
    {
        lock (sessionLock) return offered.Pack != null && Holds(offered.DataDir, folder) ? offered.Pack : null;
    }

    /// <summary>The folder is the data's own of that name.</summary>
    internal static bool Holds(string dataDir, string folder) => string.Equals(ResolveDirectory(dataDir, Path.GetFileName(folder)), folder, StringComparison.Ordinal);

    readonly ServerPack pack;
    PackSet plain;

    /// <summary>The hash of the data pack laid over the player's files, or an empty text.</summary>
    public string PackId => pack?.Hash ?? "";

    /// <summary>Writes to the pack's log what of the game its data broke; nothing without a pack.</summary>
    public void PackFailed(string what, string why) => pack?.Failed(what, why);

    /// <summary>" (with the data pack "name")" for a message about files that could not be used; empty without a pack.</summary>
    public string WithPack => pack == null ? "" : $" (with the data pack \"{pack.Name}\")";

    /// <summary>The player's own files without a server's pack: this set, or another one of the same folder.</summary>
    public PackSet Plain
    {
        get
        {
            if (pack == null) return this;
            lock (gate) return plain ??= new PackSet(DataDir);
        }
    }

    /// <param name="pack">A server's data pack that is laid over the files; null for the files alone.</param>
    public PackSet(string dataDir, ServerPack pack = null)
    {
        this.pack = pack;
        if (ResolveDirectory(dataDir, "Resource") == null)
            throw new DirectoryNotFoundException($"not a client Data folder (no Resource/ in it): {dataDir}");
        DataDir = dataDir;
    }

    /// <summary>
    /// Resolves a relative file path under <paramref name="root"/>, trying the exact path first and falling back to a
    /// cached, deterministic (ordinal-minimum) case-insensitive segment walk on case-sensitive file systems (the Windows
    /// client's CFileSystem / CPackFile::Open @0x1406af680 opens archives and folders case-insensitively). Returns the
    /// resolved path, or null when absent.
    /// </summary>
    public static string ResolveFile(string root, string relativePath) => ResolvePath(root, relativePath, directory: false, out _);

    /// <summary>Same as <see cref="ResolveFile"/> for a directory.</summary>
    public static string ResolveDirectory(string root, string relativePath) => ResolvePath(root, relativePath, directory: true, out _);

    internal static string ResolveFile(string root, string relativePath, out bool scanned) =>
        ResolvePath(root, relativePath, directory: false, out scanned);

    internal static string ResolveDirectory(string root, string relativePath, out bool scanned) =>
        ResolvePath(root, relativePath, directory: true, out scanned);

    readonly record struct ResolvedEntry(string Path, string StampDir, long StampTicks);
    static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Root, string Rel, bool Dir), ResolvedEntry> resolveCache = new();
    const int MaxResolveCache = 4096;
    const long MissFreshWindowTicks = TimeSpan.TicksPerMillisecond * 50;

    static void CacheResolved((string Root, string Rel, bool Dir) key, ResolvedEntry entry)
    {
        if (resolveCache.Count >= MaxResolveCache) resolveCache.Clear();
        resolveCache[key] = entry;
    }

    static string ResolvePath(string root, string relativePath, bool directory, out bool scanned)
    {
        scanned = false;
        if (string.IsNullOrEmpty(root) || string.IsNullOrEmpty(relativePath)) return null;
        var normalized = relativePath.Replace('\\', '/');
        var direct = Path.Combine(root, normalized);
        if (directory ? Directory.Exists(direct) : File.Exists(direct)) return direct;
        if (OperatingSystem.IsWindows()) return null;

        var key = (root, normalized, directory);
        if (resolveCache.TryGetValue(key, out var cached))
        {
            if (cached.Path != null)
            {
                if (directory ? Directory.Exists(cached.Path) : File.Exists(cached.Path)) return cached.Path;
            }
            else if (cached.StampDir == null)
            {
                if (!Directory.Exists(root)) return null;
            }
            else if (Directory.Exists(cached.StampDir))
            {
                try
                {
                    long nowTicks = Directory.GetLastWriteTimeUtc(cached.StampDir).Ticks;
                    if (nowTicks == cached.StampTicks && (DateTime.UtcNow.Ticks - nowTicks) >= MissFreshWindowTicks)
                        return null;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        if (!Directory.Exists(root))
        {
            CacheResolved(key, new ResolvedEntry(null, null, 0));
            return null;
        }
        var cur = root;
        var parts = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return directory ? root : null;
        for (int i = 0; i < parts.Length; i++)
        {
            bool last = i == parts.Length - 1;
            var seg = parts[i];
            var exact = Path.Combine(cur, seg);
            if ((last && !directory) ? File.Exists(exact) : Directory.Exists(exact))
            {
                cur = exact;
                continue;
            }
            scanned = true;
            string best = null, bestName = null;
            try
            {
                var entries = (last && !directory) ? Directory.EnumerateFiles(cur) : Directory.EnumerateDirectories(cur);
                foreach (var e in entries)
                {
                    var name = Path.GetFileName(e);
                    if (!string.Equals(name, seg, StringComparison.OrdinalIgnoreCase)) continue;
                    if (bestName == null || StringComparer.Ordinal.Compare(name, bestName) < 0) { best = e; bestName = name; }
                }
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            if (best == null)
            {
                long stamp = 0;
                try { stamp = Directory.GetLastWriteTimeUtc(cur).Ticks; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                CacheResolved(key, new ResolvedEntry(null, cur, stamp));
                return null;
            }
            cur = best;
        }
        CacheResolved(key, new ResolvedEntry(cur, null, 0));
        return cur;
    }

    /// <param name="archive">archive path relative to the Data folder without extension, e.g. "Resource/Model/Character"</param>
    Archive Get(string archive)
    {
        // The index of one archive takes tens of milliseconds to open. It is built under a lock of its own, so other
        // archives open (and open ones are read) meanwhile; the pack set's lock is held only for the table lookups.
        object mine;
        lock (gate)
        {
            if (open.TryGetValue(archive, out var done)) return done;
            if (!opening.TryGetValue(archive, out mine)) opening[archive] = mine = new object();
        }
        lock (mine)
        {
            lock (gate) if (open.TryGetValue(archive, out var done)) return done;
            var rel = archive.Replace('\\', '/') + ".m2d";
            var path = ResolveFile(DataDir, rel);
            var index = path != null ? PackIndex.CompanionPath(path, ".m2h") : SplitIndex(archive);
            if (path == null && index == null) throw new FileNotFoundException("archive not found", Path.Combine(DataDir, rel));
            var entries = PackIndex.Load(path ?? Path.ChangeExtension(index, ".m2d"));
            var a = new Archive { Path = path };
            int[] at = null;
            if (index != null && PackIndex.IsSplit(index))
            {
                a.Index = index;
                a.Parts = PackIndex.PartNames(entries, out at);
                a.PartHandles = new SafeFileHandle[a.Parts.Length];
            }
            a.Names = new NameTable(entries, at);
            if (pack != null) a.Over = PackLayer.Over(pack, archive, entries, at, ref a.Names);
            lock (gate) open[archive] = a;
            return a;
        }
    }

    /// <summary>Whether the folder has the archive; it is not opened.</summary>
    public bool HasArchive(string archive) => ResolveFile(DataDir, archive.Replace('\\', '/') + ".m2d") != null || SplitIndex(archive) != null;

    /// <summary>The archive's index file when the archive is split over part files, else null.</summary>
    string SplitIndex(string archive) =>
        ResolveFile(DataDir, archive.Replace('\\', '/') + ".m2h") is { } index && PackIndex.IsSplit(index) ? index : null;

    /// <summary>
    /// The files the archive's bytes lie in, its index last: what a cache built from the archive is keyed by. The one .m2d and its
    /// .m2h, named and not opened, or a split archive's parts (<see cref="PackIndex.IsSplit"/>) in the order its index first names them.
    /// A file that is not there is named all the same, for the caller's read to report.
    /// </summary>
    public string[] FilesOf(string archive)
    {
        var own = Path.Combine(DataDir, archive.Replace('\\', '/').Replace('/', Path.DirectorySeparatorChar));
        if (SplitIndex(archive) == null) return new[] { own + ".m2d", own + ".m2h" };
        var a = Get(archive);
        return a.Parts.Select(p => PackIndex.PartPath(a.Index, p) ?? MissingPath(a, p)).Append(a.Index).ToArray();
    }

    /// <summary>The first part file that a split archive's index names and the folder lacks or has only the beginning of (a copy or a
    /// download that stopped), relative to the folder; null when all are there. The client opens no archive that lacks one (CMS2FileString::Open @0x1406bd250 says so in a message box). Here the archive
    /// opens and the reads of the missing part's entries fail; the check of a picked folder asks this first.</summary>
    public string MissingPart()
    {
        foreach (var archive in PackIndex.Archives(DataDir))
        {
            if (SplitIndex(archive) == null) continue;
            var a = Get(archive);
            var ends = new ulong[a.Parts.Length];
            for (int row = 0; row < a.Names.Count; row++)
            {
                var h = a.Names[row];
                ends[h.Part] = Math.Max(ends[h.Part], h.Offset > long.MaxValue ? ulong.MaxValue : h.Offset + h.EncodedFileSize);
            }
            for (int i = 0; i < ends.Length; i++)
                if (PackIndex.PartPath(a.Index, a.Parts[i]) is not { } file || SizeOf(file) is not { } size || (ulong)size < ends[i])
                    return Path.GetRelativePath(DataDir, MissingPath(a, a.Parts[i])).Replace('\\', '/');
        }
        return null;
    }

    /// <summary>The bytes a read of the file finds: of the file a link leads to, not of the link itself; null when it leads nowhere.</summary>
    static long? SizeOf(string path)
    {
        var file = new FileInfo(path);
        if (file.LinkTarget != null) file = file.ResolveLinkTarget(true) as FileInfo;
        return file is { Exists: true } ? file.Length : null;
    }

    static string MissingPath(Archive a, string part) => Path.Combine(Path.GetDirectoryName(a.Index)!, PackIndex.PartName(a.Index, part));

    readonly Dictionary<string, object> opening = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Opens the named archives on background threads, side by side, so later reads find them open. A name that
    /// is missing or fails to open is left for the read that needs it to report.</summary>
    public void Prefetch(params string[] archives)
    {
        foreach (var name in archives)
            System.Threading.Tasks.Task.Run(() => { try { Get(name); } catch (Exception) { } });
    }

    public IEnumerable<string> List(string archive) => Get(archive).Names.Names();

    /// <summary>The name at a place of <see cref="List"/>, made for the caller.</summary>
    internal string NameAt(string archive, int place) => Get(archive).Names.Name(place);
    /// <summary>The tables of the archive that the data pack changes by rows, with the changes laid over each (the author's tool).</summary>
    internal List<(string Entry, List<RowChange> Changes)> ChangedTables(string archive)
    {
        var a = Get(archive);
        var names = a.Names.Names().ToArray();
        return a.Over == null ? [] : a.Over.Changed().Select(c => (names[c.Row], c.Changes.ToList())).ToList();
    }

    /// <summary>The index entry of <paramref name="entry"/>, null when the archive has none.</summary>
    internal PackIndex.Entry EntryOf(string archive, string entry)
    {
        var name = entry.Replace('\\', '/');
        var a = Get(archive);
        if (a.Names.Find(name) is not (>= 0 and var row)) return null;
        var h = a.Names[row];
        var e = h.ToEntry(name);
        if (a.Parts != null) e.Part = a.Parts[h.Part];
        return e;
    }

    /// <summary>Sets the stored encryption flag of <paramref name="entry"/> (a test's way to send a read down another route).</summary>
    internal void SetBufferFlag(string archive, string entry, Encryption flag)
    {
        var a = Get(archive);
        var name = entry.Replace('\\', '/');
        int row = a.Names.Find(name);
        lock (gate) a.Names[row] = a.Names[row] with { BufferFlag = flag };
    }

    public bool Exists(string archive, string entry) => Get(archive).Names.Find(entry.Replace('\\', '/')) >= 0;

    /// <summary>The entry, its sizes checked against the archive file, or with <paramref name="laid"/> one that a server's data pack
    /// has a say in, which only <see cref="ReadLaid"/> reads.</summary>
    PackIndex.Head Find(string archive, string entry, out Archive a, out PackLayer.Laid laid)
    {
        a = Get(archive);
        int row = a.Names.Find(entry.Replace('\\', '/'));
        if (row < 0) throw new FileNotFoundException($"{entry} not in {archive}");
        laid = null;
        if (a.Over != null && (laid = a.Over.Of(row)) != null) return a.Names[row];
        return Checked(archive, entry, a, a.Names[row]);
    }

    /// <summary>The bytes of an entry that a server's data pack has a say in, the caller's own array.</summary>
    byte[] ReadLaid(string archive, string entry, Archive a, PackLayer.Laid laid, PackIndex.Head e) =>
        a.Over.Read(laid, entry, () => ReadOwn(a, Checked(archive, entry, a, e)));

    long SizeOfLaid(string archive, string entry, Archive a, PackLayer.Laid laid, PackIndex.Head e) =>
        a.Over.SizeOf(laid, entry, () => ReadOwn(a, Checked(archive, entry, a, e)));

    /// <summary>The header, its sizes compared with the archive file's. They come from the archive's header file, and in a
    /// damaged or cut-off install can say anything up to 4 GB: no buffer is sized by them before this.</summary>
    PackIndex.Head Checked(string archive, string entry, Archive a, PackIndex.Head e)
    {
        ulong length = (ulong)RandomAccess.GetLength(HandleOf(a, e));
        if (e.Offset > length || e.EncodedFileSize > length - e.Offset || e.FileSize > (ulong)e.EncodedFileSize * MaxInflate)
            throw new InvalidDataException($"{entry}: its header does not fit {archive} (a damaged or incomplete game data file)");
        return e;
    }

    /// <summary>
    /// What says that an entry still holds the bytes it held, without reading them: its file and name (hashed, with how it is
    /// packed), its place and sizes from the archive's index, the length and the write time of the file it lies in, and its last
    /// stored bytes. Those end in the checksum (Adler-32) of the entry's own bytes, which every deflated entry closes with.
    /// </summary>
    public readonly record struct EntryStamp(ulong Name, long Offset, uint Encoded, uint Packed, uint Size, long FileLength, long FileTime, UInt128 End);

    /// <summary>The entry's stamp (two questions about the open archive file and one read of 16 bytes); null for one that is not
    /// deflated, whose end says nothing of the rest, that a data pack has a say in, or that is not there or does not fit its
    /// archive: its read says so.</summary>
    public EntryStamp? StampOf(string archive, string entry)
    {
        const int End = 16;
        try
        {
            var a = Get(archive);
            var name = entry.Replace('\\', '/');
            if (a.Names.Find(name) is not (>= 0 and var row)) return null;
            if (a.Over?.Of(row) != null) return null;       // a data pack's own bytes: what is kept for the game's is not for them
            var e = a.Names[row];
            if (((uint)e.BufferFlag & ZlibFlag) != ZlibFlag || e.EncodedFileSize < End || e.Offset > long.MaxValue) return null;
            var file = HandleOf(a, e);
            long length = RandomAccess.GetLength(file);
            Span<byte> end = stackalloc byte[End];
            if (RandomAccess.Read(file, end, (long)e.Offset + e.EncodedFileSize - End) != End) return null;
            ulong hash = Fnv(Fnv(14695981039346656037, a.Index ?? a.Path), a.Parts == null ? "" : a.Parts[e.Part]);
            hash = Fnv(hash, name);
            hash = (hash ^ (uint)e.Version) * FnvPrime;
            hash = (hash ^ (uint)e.BufferFlag) * FnvPrime;
            return new EntryStamp(hash, (long)e.Offset, e.EncodedFileSize, (uint)e.CompressedFileSize, (uint)e.FileSize,
                length, File.GetLastWriteTimeUtc(file).Ticks, BinaryPrimitives.ReadUInt128LittleEndian(end));
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or InvalidDataException) { return null; }
    }

    /// <summary>The last four bytes of an entry as it is packed, decrypted (tests: what <see cref="StampOf"/> rests on).</summary>
    internal uint PackedEnd(string archive, string entry)
    {
        var e = Find(archive, entry, out var a, out _);
        var packed = Decrypted(a, e, out int length, out bool pooled);
        uint end = BinaryPrimitives.ReadUInt32BigEndian(packed.AsSpan(length - 4, 4));
        if (pooled) Buffers.Return(packed);
        return end;
    }

    const ulong FnvPrime = 1099511628211;

    /// <summary>FNV-1a over the text's characters and one more for its end, so that two texts in a row have one reading.</summary>
    static ulong Fnv(ulong hash, string text)
    {
        foreach (char c in text) hash = (hash ^ c) * FnvPrime;
        return (hash ^ 0xffff) * FnvPrime;
    }

    /// <summary>Told of every entry read, on the reading thread: the checks count what the main thread reads. Null in the game.</summary>
    public interface IReadWatch { void Begin(string archive, string entry); void End(); }

    public static IReadWatch Watch;

    readonly struct Watched : IDisposable
    {
        readonly IReadWatch watch;
        public Watched(string archive, string entry) { watch = Watch; watch?.Begin(archive, entry); }
        public void Dispose() => watch?.End();
    }

    /// <summary>The trace's row of a whole entry.</summary>
    static LoadTrace.Span Entry(string archive, string entry, in PackIndex.Head e) =>
        LoadTrace.On ? LoadTrace.In("entry", archive + "|" + entry, e.EncodedFileSize) with { Out = (long)e.FileSize } : default;

    /// <summary>More than a deflated byte can inflate to (a match of 258 bytes takes two bits or more: under 1032).</summary>
    internal const ulong MaxInflate = 1032;

    public byte[] Read(string archive, string entry)
    {
        using var watched = new Watched(archive, entry);
        var e = Find(archive, entry, out var a, out var laid);
        using var whole = Entry(archive, entry, e);
        return laid == null ? ReadOwn(a, e) : ReadLaid(archive, entry, a, laid, e);
    }

    byte[] ReadOwn(Archive a, PackIndex.Head e) => ((uint)e.BufferFlag & XorFlag) == XorFlag ? ReadXor(a, e) : ReadPlain(a, e);

    /// <summary>The entry's bytes as <see cref="Read"/> gives them, for a reader done with them before it lets go: the first
    /// <paramref name="length"/> bytes of the array. With <paramref name="rented"/> the array is one of <see cref="Buffers"/>
    /// (an entry up to 4 MB, read the platform-AES way), handed back through <see cref="Return"/> and not used after; the
    /// caller may change the bytes. Without it the array is the caller's, as from <see cref="Read"/>.</summary>
    public byte[] ReadRented(string archive, string entry, out int length, out bool rented)
    {
        using var watched = new Watched(archive, entry);
        var e = Find(archive, entry, out var a, out var laid);
        using var whole = Entry(archive, entry, e);
        rented = false;
        if (laid == null && ((uint)e.BufferFlag & XorFlag) != XorFlag && e.FileSize > 0 && e.FileSize <= MaxRented && RentPlain(a, e) is { } got)
        {
            length = (int)e.FileSize;
            rented = true;
            return got;
        }
        var b = Read(archive, entry);
        length = b.Length;
        return b;
    }

    /// <summary>The bytes <see cref="Read(string, string)"/> gives for an entry, from the archive's index alone.</summary>
    public long SizeOf(string archive, string entry)
    {
        var e = Find(archive, entry, out var a, out var laid);
        return laid == null ? (long)e.FileSize : SizeOfLaid(archive, entry, a, laid, e);
    }

    /// <summary>Reads the entry as it lies in the archive through <paramref name="buffer"/> and keeps nothing: the file's pages are then in
    /// the system's cache. Nothing is decrypted or inflated, and <see cref="Watch"/> is not told. The bytes read.</summary>
    public long ReadThrough(string archive, string entry, byte[] buffer)
    {
        var e = Find(archive, entry, out var a, out var laid);
        if (laid != null) return 0;      // a data pack's file: small and read once, nothing to warm
        var h = HandleOf(a, e);
        long done = 0;
        while (done < e.EncodedFileSize)
        {
            int n = RandomAccess.Read(h, buffer.AsSpan(0, (int)Math.Min(buffer.Length, e.EncodedFileSize - done)), (long)e.Offset + done);
            if (n == 0) break;
            done += n;
        }
        return done;
    }

    /// <summary>The entry's bytes as <see cref="Read(string, string)"/> gives them, in the caller's own array: the first bytes of
    /// <paramref name="buffer"/>, which is made larger (another array) when they do not fit. Their count.</summary>
    public int Read(string archive, string entry, ref byte[] buffer)
    {
        using var watched = new Watched(archive, entry);
        var e = Find(archive, entry, out var a, out var laid);
        using var whole = Entry(archive, entry, e);
        if (laid == null && ((uint)e.BufferFlag & XorFlag) != XorFlag && ((uint)e.BufferFlag & ZlibFlag) == ZlibFlag && e.FileSize is > 0 and <= int.MaxValue)
        {
            int size = (int)e.FileSize;
            byte[] plain = null;
            bool pooled = false;
            try
            {
                plain = Decrypted(a, e, out int length, out pooled);
                if (plain != null)
                {
                    using var step = LoadTrace.In("inflate", null, length) with { Out = size };
                    if (buffer == null || buffer.Length < size) buffer = GC.AllocateUninitializedArray<byte>(size);
                    using var z = new ZLibStream(new MemoryStream(plain, 0, length, false), CompressionMode.Decompress);
                    z.ReadExactly(buffer.AsSpan(0, size));
                    Span<byte> more = stackalloc byte[1];
                    if (z.Read(more) == 0) return size;
                }
            }
            catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException) { }    // as Read: the package's reader has the last word
            finally { if (pooled && plain != null) Buffers.Return(plain); }
        }
        var b = Read(archive, entry);
        buffer = b;
        return b.Length;
    }

    /// <summary>The model ids a server's data pack adds.</summary>
    internal IReadOnlyList<ServerPack.Asset> PackAssets => pack?.Assets ?? [];

    /// <summary>One line in the log about a part of the pack that does not fit the player's files.</summary>
    internal void PackLog(string line) => pack?.Log(line);

    /// <summary>Hands back an array <see cref="ReadRented"/> gave with its rented flag set.</summary>
    public static void Return(byte[] rented) => Buffers.Return(rented);

    const ulong MaxRented = 4 << 20;

    /// <summary><see cref="ReadPlain"/> into an array of <see cref="Buffers"/> (exactly the entry's size at its start), or null
    /// where the platform-AES route did not read it (the caller reads it the usual way then).</summary>
    byte[] RentPlain(Archive a, PackIndex.Head e)
    {
        int size = (int)e.FileSize;
        byte[] plain = null, output = null;
        bool pooled = false;
        try
        {
            plain = Decrypted(a, e, out int length, out pooled);
            if (plain == null || !pooled) return null;
            if (((uint)e.BufferFlag & ZlibFlag) != ZlibFlag)
            {
                if (length != size) return null;
                var r = plain; plain = null;
                return r;
            }
            using var step = LoadTrace.In("inflate", null, length) with { Out = size };
            output = Buffers.Rent(size);
            using (var z = new ZLibStream(new MemoryStream(plain, 0, length, false), CompressionMode.Decompress))
            {
                z.ReadExactly(output.AsSpan(0, size));
                Span<byte> more = stackalloc byte[1];
                if (z.Read(more) != 0) return null;
            }
            var o = output; output = null;
            return o;
        }
        catch (Exception) { return null; }
        finally
        {
            if (pooled && plain != null) Buffers.Return(plain);
            if (output != null) Buffers.Return(output);
        }
    }

    /// <summary>The entry's bytes as <see cref="Read"/> gives them, as a stream that inflates them as it is read (no array of
    /// the whole entry). A stream whose inflated length is not the entry's size throws <see cref="InvalidDataException"/>
    /// at its end, where <see cref="Read"/> would fall back to the package's reader. An entry that is only XORed (every movie)
    /// is read from its archive as the stream is read, and the stream can seek; it ends with the set. So does the stream of a deflated
    /// entry of more than <see cref="PackedPart"/> packed bytes: they are read and decrypted a part at a time as they are inflated, so
    /// a reader that stops early pays for what it took only.</summary>
    public Stream OpenRead(string archive, string entry)
    {
        using var watched = new Watched(archive, entry);
        var e = Find(archive, entry, out var a, out var laid);
        using var whole = Entry(archive, entry, e);
        if (laid != null) return new MemoryStream(ReadLaid(archive, entry, a, laid, e), false);
        if (((uint)e.BufferFlag & XorFlag) == XorFlag && ((uint)e.BufferFlag & ZlibFlag) != ZlibFlag)
            return new XorStream(HandleOf(a, e), e.Version, (long)e.Offset, (long)e.EncodedFileSize);
        if (AesStream.Open(this, a, e) is { } packed)
            return new InflateStream(packed, (long)e.FileSize);
        if (((uint)e.BufferFlag & XorFlag) != XorFlag && ((uint)e.BufferFlag & ZlibFlag) == ZlibFlag && Decrypted(a, e, out int length, out bool pooled) is { } plain)
            return new InflateStream(plain, length, (long)e.FileSize, pooled);
        return new MemoryStream(Read(archive, entry), false);
    }

    /// <summary>A XORed entry read in place: positioned reads of the archive file into the caller's span, unXORed there.</summary>
    sealed class XorStream : Stream
    {
        readonly SafeFileHandle handle;
        readonly byte[] key;
        readonly long offset, size;
        long at;
        public XorStream(SafeFileHandle handle, PackVersion version, long offset, long size)
        {
            (this.handle, this.offset, this.size) = (handle, offset, size);
            CipherKeys.GetXorKey(version, out key);
        }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        {
            long left = size - at;
            if (left <= 0 || buffer.Length == 0) return 0;
            if (buffer.Length > left) buffer = buffer[..(int)left];
            int n = RandomAccess.Read(handle, buffer, offset + at);
            if (n == 0) throw new EndOfStreamException("the archive ends inside the entry");
            XorAt(key, buffer[..n], at, size);
            at += n;
            return n;
        }
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => size;
        public override long Position { get => at; set => at = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value)); }
        public override long Seek(long to, SeekOrigin origin) =>
            Position = to + origin switch { SeekOrigin.Current => at, SeekOrigin.End => size, _ => 0 };
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>The base64 text <see cref="AesStream"/> reads at a time: whole groups of four, and whole cipher blocks once decoded.</summary>
    internal const int PackedPart = 64 << 10;

    /// <summary>
    /// An AES entry's packed bytes (base64 over the cipher, <see cref="FastAes"/>) decrypted in parts as they are read. The part is
    /// small enough that its buffer stays in the pool (<see cref="Buffers"/> keeps larger ones weakly: after a full collection the first
    /// row of a table read in play made a new array of the file's whole packed size, 2 MB for the largest npc file).
    /// </summary>
    sealed class AesStream : Stream
    {
        readonly SafeFileHandle handle;
        readonly string file;
        readonly Aes aes;
        readonly byte[] iv;
        readonly long offset, size;
        long taken;
        byte[] part;
        int at, have;

        AesStream(SafeFileHandle handle, string file, byte[] key, byte[] iv, long offset, long size)
        {
            (this.handle, this.file, this.iv, this.offset, this.size) = (handle, file, iv, offset, size);
            aes = Aes.Create();
            aes.Key = key;
            part = Buffers.Rent(PackedPart);
        }

        /// <summary>Null for an entry of one part, one that is not deflated under AES, and one whose key only the package knows how to use.</summary>
        public static AesStream Open(PackSet packs, Archive a, in PackIndex.Head e)
        {
            uint flag = (uint)e.BufferFlag;
            if ((flag & XorFlag) == XorFlag || (flag & ZlibFlag) != ZlibFlag || (flag & AesFlag) != AesFlag) return null;
            if (e.EncodedFileSize <= PackedPart || e.FileSize == 0 || e.FileSize > int.MaxValue) return null;
            CipherKeys.GetKeyAndIV(e.Version, (uint)e.CompressedFileSize, out var key, out var iv);
            if (!Usable(key, iv)) return null;
            Interlocked.Increment(ref EncodedReads);
            return new AesStream(packs.HandleOf(a, e), a.Parts == null ? a.Path : PackIndex.PartName(a.Index, a.Parts[e.Part]), key, iv, (long)e.Offset, (long)e.EncodedFileSize);
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        {
            if (buffer.Length == 0 || (at == have && !Next())) return 0;
            int n = Math.Min(buffer.Length, have - at);
            part.AsSpan(at, n).CopyTo(buffer);
            at += n;
            return n;
        }

        bool Next()
        {
            ObjectDisposedException.ThrowIf(part == null, this);
            int text = (int)Math.Min(PackedPart, size - taken);
            if (text == 0) return false;
            for (int got = 0; got < text;)
            {
                int n = RandomAccess.Read(handle, part.AsSpan(got, text - got), offset + taken + got);
                if (n == 0) throw new EndOfStreamException("the archive ends inside the entry");
                got += n;
            }
            taken += text;
            at = have = 0;
            // anything but the last part gives all its bytes, or the next one would not start at a cipher block
            if (Base64.DecodeFromUtf8InPlace(part.AsSpan(0, text), out int bytes) != System.Buffers.OperationStatus.Done || (taken < size && bytes != PackedPart / 4 * 3))
                throw new InvalidDataException(Unread(file));
            Decipher(aes, iv, part.AsSpan(0, bytes));
            have = bytes;
            return bytes > 0;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && part != null)
            {
                aes.Dispose();
                Buffers.Return(part);
                part = null;
                at = have = 0;
            }
            base.Dispose(disposing);
        }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>An entry's inflate, checked against its size: more bytes, or fewer at the end, throw.</summary>
    internal sealed class InflateStream : Stream
    {
        readonly ZLibStream z;
        readonly long size;
        long read;
        byte[] rented;
        public InflateStream(byte[] deflated, long size) : this(deflated, deflated.Length, size, false) { }
        /// <summary>The inflate of the first <paramref name="length"/> bytes of <paramref name="deflated"/>; a
        /// <paramref name="pooled"/> array goes back to the shared pool when the stream is disposed.</summary>
        public InflateStream(byte[] deflated, int length, long size, bool pooled)
        {
            z = new ZLibStream(new MemoryStream(deflated, 0, length, false), CompressionMode.Decompress);
            this.size = size;
            if (pooled) rented = deflated;
        }
        /// <summary>The inflate of <paramref name="deflated"/>, which is disposed with this stream.</summary>
        public InflateStream(Stream deflated, long size)
        {
            z = new ZLibStream(deflated, CompressionMode.Decompress);
            this.size = size;
        }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        {
            int n;
            using (LoadTrace.In("inflate stream")) n = z.Read(buffer);
            read += n;
            if (read > size || (n == 0 && buffer.Length > 0 && read != size)) throw new InvalidDataException($"inflated {read} bytes of an entry of {size}");
            return n;
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                z.Dispose();
                if (rented != null) { Buffers.Return(rented); rented = null; }
            }
            base.Dispose(disposing);
        }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => size;
        public override long Position { get => read; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    // M2dReader.GetBytes allocates about six times the entry's size on the way (copies of the encrypted block, the
    // decrypted block, a growing inflate buffer). The same bytes come from the package's own decrypt (which is kept: the
    // cipher is not reimplemented here) over exactly the entry's encoded bytes, then an inflate into a buffer of the
    // exact size. Anything unexpected falls back to GetBytes, which is the baseline.
    static MethodInfo decrypt;
    static bool noDecrypt;

    // The package's AES entries are base64 text of a CTR-style stream: keystream block i is AES-ECB(key) of the 128-bit
    // big-endian counter iv + i (CipherKeys.GetKeyAndIV gives key and iv), xored over the decoded bytes. The package makes one
    // transform call and one 16-byte array per block and runs over the base64 length (a third more blocks than bytes). Here
    // the same standard AES (System.Security.Cryptography.Aes, AES-NI) makes exactly the needed blocks, a piece at a time into
    // one buffer (KeystreamPiece), and the xor is vectorized. The base64 is decoded in place, so the entry's encoded bytes are the only
    // array. Returns the decrypted length at the start of src, or -1 for anything else (not an AES entry, any exception);
    // decoded says whether the in-place decode ran, after which src may be overwritten and the package's decrypt runs on a
    // fresh read (a miss before it leaves src as read).
    // FastAesMisses counts every entry the platform-AES route did not decrypt (a -1 return for any reason); Fallbacks every
    // read that ended in the package's GetBytes. Zero of both over a test run means every entry took the fast path.
    // EncodedReads counts the reads of an entry's encoded bytes from its archive file, AesCalls the calls of the platform's AES.
    internal static long FastAesHits, FastAesMisses, Fallbacks, EncodedReads, AesCalls;

    static int Miss() { Interlocked.Increment(ref FastAesMisses); return -1; }

    const int StackPiece = 4096;

    /// <summary>The keystream bytes made by one call of the platform's AES. On Android each call crosses into Java, which costs
    /// more than the cipher's own work on 4 KB (a map's load made 19,000 of them), so a piece is large there, in a rented array;
    /// elsewhere it is one that fits the stack and the processor's nearest cache. A multiple of 16; the tests set it.</summary>
    internal static int KeystreamPiece = OperatingSystem.IsAndroid() ? 256 << 10 : StackPiece;

    /// <summary>The pool of the encoded bytes a read decrypts in. Not ArrayPool.Shared: that one keeps an array per thread
    /// and per core for each size, freed only by gen2 collections a minute after its last use, so a burst of reads on all
    /// cores (a field load) left ~95 MB of buffers held on a 32-core box. This one keeps at most 4 arrays of each size up
    /// to 4 MB (under 32 MB in all); an entry encoded larger gets a new array. Its arrays of 128 KB and more are kept weakly
    /// (<see cref="Cache.SparePool{T}"/>): a full collection after the load frees them, where the plain pool held them all.</summary>
    internal static readonly ArrayPool<byte> Buffers = new Cache.SparePool<byte>(4 << 20, 4);

    /// <summary>A coded block decoded in place (base64 over AES), without its inflate: the bytes it gives, or -1.</summary>
    internal static int Decode(PackVersion version, ulong packed, Encryption flag, Span<byte> block) => FastAes(version, packed, flag, block, out _);

    static int FastAes(PackVersion version, ulong packed, Encryption flag, Span<byte> src, out bool decoded)
    {
        decoded = false;
        try
        {
            if (((uint)flag & AesFlag) != AesFlag) return Miss();
            CipherKeys.GetKeyAndIV(version, (uint)packed, out var key, out var iv);
            if (!Usable(key, iv)) return Miss();
            decoded = true;
            int written;
            using (LoadTrace.In("base64", null, src.Length))
                if (Base64.DecodeFromUtf8InPlace(src, out written) != System.Buffers.OperationStatus.Done) return Miss();
            using var step = LoadTrace.In("aes", null, written);
            using var aes = Aes.Create();
            aes.Key = key;
            Decipher(aes, iv, src[..written]);
            Interlocked.Increment(ref FastAesHits);
            return written;
        }
        catch (Exception) { return Miss(); }
    }

    /// <summary>Fills whole 16-byte blocks with the counter, big-endian, and leaves it at the block after them.</summary>
    internal static void Counters(Span<byte> blocks, ref ulong hi, ref ulong lo)
    {
        for (; blocks.Length >= 16; blocks = blocks[16..])
        {
            BinaryPrimitives.WriteUInt64BigEndian(blocks, hi);
            BinaryPrimitives.WriteUInt64BigEndian(blocks[8..], lo);
            if (++lo == 0) hi++;
        }
    }

    static bool Usable(byte[] key, byte[] iv) => iv is { Length: 16 } && key is { Length: 16 or 24 or 32 };

    /// <summary>The cipher's stream over <paramref name="data"/>, which starts at a block of it, a <see cref="KeystreamPiece"/> at a
    /// time; <paramref name="iv"/> is left at the block after.</summary>
    static void Decipher(Aes aes, byte[] iv, Span<byte> data)
    {
        if (data.Length == 0) return;
        int piece = Math.Min(KeystreamPiece, (data.Length + 15) / 16 * 16);
        byte[] rented = null;
        try
        {
            Span<byte> chunk = piece <= StackPiece ? stackalloc byte[StackPiece] : (rented = Buffers.Rent(piece));
            ulong hi = BinaryPrimitives.ReadUInt64BigEndian(iv), lo = BinaryPrimitives.ReadUInt64BigEndian(iv.AsSpan(8));
            int vs = Vector<byte>.Count;
            Interlocked.Add(ref AesCalls, (data.Length + piece - 1) / piece);
            for (int at = 0; at < data.Length; at += piece)
            {
                int n = Math.Min(piece, data.Length - at);
                var ks = chunk[..((n + 15) / 16 * 16)];
                Counters(ks, ref hi, ref lo);
                aes.EncryptEcb(ks, ks, PaddingMode.None);
                var d = data.Slice(at, n);
                int i = 0;
                for (; i + vs <= n; i += vs)
                    (new Vector<byte>(d[i..]) ^ new Vector<byte>(ks[i..])).CopyTo(d[i..]);
                for (; i < n; i++) d[i] ^= ks[i];
            }
            BinaryPrimitives.WriteUInt64BigEndian(iv, hi);
            BinaryPrimitives.WriteUInt64BigEndian(iv.AsSpan(8), lo);
        }
        finally { if (rented != null) Buffers.Return(rented); }
    }

    byte[] ReadPlain(Archive a, PackIndex.Head e)
    {
        var h = e;
        try
        {
            var plain = Decrypted(a, e, out int length, out bool pooled);
            if (plain != null)
            {
                try
                {
                    if (((uint)h.BufferFlag & ZlibFlag) != ZlibFlag)
                        return length != (int)h.FileSize ? Fallback(a, e) : !pooled && length == plain.Length ? plain : plain.AsSpan(0, length).ToArray();
                    using var step = LoadTrace.In("inflate", null, length) with { Out = (long)h.FileSize };
                    var output = new byte[(int)h.FileSize];
                    using var z = new ZLibStream(new MemoryStream(plain, 0, length, false), CompressionMode.Decompress);
                    z.ReadExactly(output);
                    Span<byte> more = stackalloc byte[1];
                    if (z.Read(more) != 0) return Fallback(a, e);
                    return output;
                }
                finally { if (pooled) Buffers.Return(plain); }
            }
        }
        catch (Exception) { }
        return Fallback(a, e);
    }

    /// <summary>The entry's decrypted bytes (deflated when its flag has the zlib bit), the first <paramref name="length"/> of the
    /// array, or null where only the package's reader can read it. A <paramref name="pooled"/> array is rented from the shared
    /// pool (the platform-AES route reads and decrypts in it): the caller returns it once done with the bytes and keeps no
    /// reference to it after.</summary>
    byte[] Decrypted(Archive a, PackIndex.Head e, out int length, out bool pooled)
    {
        var h = e;
        length = 0;
        pooled = false;
        try
        {
            if (!noDecrypt)
            {
                decrypt ??= typeof(M2dReader).Assembly.GetType("Maple2.File.IO.Crypto.CryptoManager")
                    ?.GetMethod("Decrypt", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
                var ps = decrypt?.GetParameters();
                if (ps == null || ps.Length != 5 || ps[0].ParameterType != typeof(PackVersion) || ps[1].ParameterType != typeof(uint)
                    || ps[2].ParameterType != typeof(uint) || ps[3].ParameterType != typeof(Encryption) || ps[4].ParameterType != typeof(byte[]))
                    noDecrypt = true;
            }
            // an empty entry goes to the package reader, whatever it does with it (none in the KMS2 archives: 0 of 210645)
            if (!noDecrypt && h.EncodedFileSize > 0 && h.FileSize > 0 && h.FileSize <= int.MaxValue)
            {
                int size = checked((int)h.EncodedFileSize);
                var buf = Buffers.Rent(size);
                bool give = false;
                try
                {
                    var span = buf.AsSpan(0, size);
                    if (!ReadEncoded(a, in h, span)) return null;
                    var flag = (Encryption)((uint)h.BufferFlag & ~ZlibFlag);   // the package's decrypt, without its inflate
                    length = FastAes(h.Version, h.CompressedFileSize, flag, span, out bool decoded);
                    if (length >= 0) { give = pooled = true; return buf; }
                    // the package's decrypt takes an array of exactly the encoded bytes
                    byte[] exact;
                    if (!decoded) exact = span.ToArray();
                    else if (!ReadEncoded(a, in h, exact = new byte[size])) return null;   // the in-place decode overwrote them
                    byte[] plain;
                    lock (gate) plain = (byte[])decrypt.Invoke(null, new object[] { h.Version, (uint)h.EncodedFileSize, (uint)h.CompressedFileSize, flag, exact });
                    length = plain?.Length ?? 0;
                    return plain;
                }
                finally { if (!give) Buffers.Return(buf); }
            }
        }
        catch (Exception) { }
        return null;
    }

    bool ReadEncoded(Archive a, in PackIndex.Head h, Span<byte> buf)
    {
        Interlocked.Increment(ref EncodedReads);
        using var step = LoadTrace.In("read", LoadTrace.On ? $"{a.Path}@{h.Offset}" : null, buf.Length);
        return RandomAccess.Read(HandleOf(a, h), buf, (long)h.Offset) == buf.Length;
    }

    // only the handle's first open takes the set's lock: a positioned read needs none, and a worker's read of a big
    // entry (tens of milliseconds on a busy disk) would otherwise hold up every lookup and read the main thread makes
    SafeFileHandle HandleOf(Archive a, in PackIndex.Head h)
    {
        if (a.Parts == null)
            lock (gate) return a.Handle ??= OpenData(a.Path);
        lock (gate) return a.PartHandles[h.Part] ??= OpenData(PathOf(a, h));
    }

    static SafeFileHandle OpenData(string path) => File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

    /// <summary>The file the entry lies in.</summary>
    static string PathOf(Archive a, in PackIndex.Head h)
    {
        if (a.Parts == null) return a.Path;
        var part = a.Parts[h.Part];
        return PackIndex.PartPath(a.Index, part) ?? throw new FileNotFoundException("a part of the game data is missing", MissingPath(a, part));
    }

    byte[] Fallback(Archive a, PackIndex.Head e)
    {
        Interlocked.Increment(ref Fallbacks);
        if (a.Parts != null) return PartFallback(a, e);
        lock (gate)
        {
            a.Reader ??= PackIndex.OpenReader(a.Path);
            return a.Reader.GetBytes(PackIndex.PackageEntry(a.Reader, e));
        }
    }

    static string Unread(string file) => $"{file}: an entry does not read (a damaged file, or one of another version)";

    /// <summary>The package's read of an entry of a split archive: its reader opens no part file, so it is handed the entry's encoded
    /// bytes alone, as a map that starts with them.</summary>
    byte[] PartFallback(Archive a, PackIndex.Head e)
    {
        var encoded = new byte[e.EncodedFileSize];
        if (!ReadEncoded(a, e, encoded)) throw new EndOfStreamException("the archive ends inside the entry");
        using var map = System.IO.MemoryMappedFiles.MemoryMappedFile.CreateNew(null, Math.Max(1, encoded.Length));
        using (var view = map.CreateViewStream()) view.Write(encoded);
        try { return CryptoManager.DecryptData((e with { Offset = 0 }).ToEntry(""), map); }
        // the part does not belong to this index (another version's, or two swapped) or is damaged: whatever the package makes of its bytes
        catch (Exception why) when (why is not OutOfMemoryException)
        {
            throw new InvalidDataException(Unread(PackIndex.PartName(a.Index, a.Parts[e.Part])), why);
        }
    }

    // Encryption.Xor (0xff000000) contains the Aes bits (0xee000000), so the reader's decrypt takes such entries for
    // AES and returns garbage (the movie archive, Resource/Movie, stores its .usm files this way). They are read here
    // with the package's XOR (CryptoManager.EncryptXor, which it does not expose), done in place by Xor below.
    const uint XorFlag = 0xff000000, AesFlag = 0xee000000, ZlibFlag = 9;

    static byte[] ReadXor(Archive a, PackIndex.Head e)
    {
        var h = e;
        var buf = new byte[h.EncodedFileSize];
        using (var fs = new FileStream(PathOf(a, h), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            fs.Position = (long)h.Offset;
            fs.ReadExactly(buf);
        }
        Xor(h.Version, buf);
        if (((uint)h.BufferFlag & ZlibFlag) == ZlibFlag)
        {
            using var z = new ZLibStream(new MemoryStream(buf), CompressionMode.Decompress);
            using var ms = new MemoryStream();
            z.CopyTo(ms);
            buf = ms.ToArray();
        }
        return buf;
    }

    /// <summary>CryptoManager.EncryptXor (Maple2.File.IO) in place: the whole 4-byte words XORed with the version's 2048-byte key
    /// over and over (a little-endian word XOR is the bytes' XOR), then the last 0-3 bytes with the key's first bytes. The package
    /// makes a 4-byte array per word (BitConverter.GetBytes): about 8 times a movie's size in garbage, 190 MB for a 24 MB guide video.</summary>
    internal static void Xor(PackVersion version, Span<byte> data)
    {
        CipherKeys.GetXorKey(version, out byte[] key);
        XorAt(key, data, 0, data.Length);
    }

    /// <summary><see cref="Xor"/> of a part: <paramref name="data"/> is what stands at <paramref name="from"/> of an entry of
    /// <paramref name="size"/> bytes.</summary>
    internal static void XorAt(byte[] key, Span<byte> data, long from, long size)
    {
        int words = (int)Math.Clamp((size & ~3L) - from, 0, data.Length);     // the part of it in whole words
        for (int at = 0; at < words;)
        {
            int inKey = (int)((from + at) % key.Length);
            var d = data[at..Math.Min(words, at + key.Length - inKey)];
            ReadOnlySpan<byte> k = key.AsSpan(inKey, d.Length);
            at += d.Length;
            int i = 0;
            if (Vector.IsHardwareAccelerated)
                for (; i <= d.Length - Vector<byte>.Count; i += Vector<byte>.Count)
                    (new Vector<byte>(d[i..]) ^ new Vector<byte>(k[i..])).CopyTo(d[i..]);
            for (; i < d.Length; i++) d[i] ^= k[i];
        }
        for (int i = words; i < data.Length; i++) data[i] ^= key[(int)(from + i - (size & ~3L))];
    }

    /// <summary>Finds an entry by file name alone (texture references carry no folder). Returns null if absent.</summary>
    public string FindByFileName(string archive, string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        var names = Get(archive).Names;
        return names.FindFile(fileName) is >= 0 and var row ? names.Name(row) : null;
    }

    public void Dispose()
    {
        lock (gate)
        {
            foreach (var a in open.Values)
            {
                a.Reader?.Dispose();
                a.Handle?.Dispose();
                foreach (var h in a.PartHandles ?? Array.Empty<SafeFileHandle>()) h?.Dispose();
            }
            open.Clear();
            plain?.Dispose();
        }
    }
}
