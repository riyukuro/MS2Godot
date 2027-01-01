using System.Buffers.Text;
using System.Runtime.CompilerServices;
using System.Text;

namespace Ms2.Formats.Pack;

/// <summary>
/// The asset-web catalog (Resource/asset-web-metadata.m2d, N-Triples): resolves the <c>urn:llid:&lt;id&gt;</c> asset ids
/// used by flat models (NifAsset, ...) to an archive and entry, e.g. "/Model/Map/Tria/Cube/x.nif" ->
/// ("Resource/Model/Map", "tria/cube/x.nif").
/// The two files (llid.nt, relpath.nt: about 30 MB of text, 83k llids in the KMS data) are read once a session, their lines
/// taken straight from the bytes; only the paths are kept, each folder once and the files' names one after the other.
/// </summary>
public sealed class AssetIndex
{
    public const string Archive = "Resource/asset-web-metadata";

    // The catalog is the same for every field of a pack set, so it is read once per pack set. The pack set holds the
    // cache, so it never outlives the pack set; the index itself holds no reference to it.
    static readonly PackCache<Lazy<AssetIndex>> cache = new();

    /// <summary>The catalog of a pack set, read on first use and shared afterwards (safe to call from any thread).</summary>
    public static AssetIndex For(PackSet packs) => cache.GetValue(packs, p => new Lazy<AssetIndex>(() => new AssetIndex(p))).Value;

    /// <summary>Reads the catalog in the background so a later <see cref="For"/> finds it ready.</summary>
    public static void Prefetch(PackSet packs) => System.Threading.Tasks.Task.Run(() => { try { For(packs); } catch { } });

    readonly Table table;
    readonly Dictionary<Id, string> added;      // the ids of a server's data pack; null without any

    public AssetIndex(PackSet packs)
    {
        // each file fills its own table, so the two are read side by side
        var paths = System.Threading.Tasks.Task.Run(() => PathsOf(packs.Read(Archive, "relpath.nt")));
        var uuids = UuidsOf(packs.Read(Archive, "llid.nt"));
        table = new Table(uuids, paths.GetAwaiter().GetResult());
        foreach (var a in packs.PackAssets)
        {
            var id = new Id(a.Id, null);
            if (table.Has(id)) packs.PackLog($"asset {a.Id}: the game has this id already, it stays the game's");
            else if (!(added ??= new()).TryAdd(id, $"/{a.Archive[ResourceLength..]}/{a.Entry}")) packs.PackLog($"asset {a.Id}: named more than once, the first stays");
        }
    }

    const int ResourceLength = 9;       // "Resource/"

    /// <summary>The catalog of the two files' bytes (tests).</summary>
    internal AssetIndex(byte[] llidNt, byte[] relpathNt) => table = new Table(UuidsOf(llidNt), PathsOf(relpathNt));

    /// <summary>How many llids resolve.</summary>
    internal int Count => table.Count;

    /// <summary>The bytes held for the paths, and those of the paths (tests).</summary>
    internal (long Held, long Paths) Size => table.Size;

    /// <summary>An id of the catalog: its 16 bytes in the 36-character GUID form (so case does not matter), else its text
    /// (no id of the KMS or GMS2 data).</summary>
    readonly record struct Id(Guid Guid, string Other)
    {
        public static Id Of(ReadOnlySpan<byte> text) =>
            text.Length == 36 && Utf8Parser.TryParse(text, out Guid g, out int used, 'D') && used == 36 ? new(g, null) : new(default, Encoding.UTF8.GetString(text).ToUpperInvariant());

        public static Id Of(string text) =>
            text.Length == 36 && Guid.TryParseExact(text, "D", out var g) ? new(g, null) : new(default, text.ToUpperInvariant());
    }

    /// <summary>A path: where its file's name begins in the names, and its folder with the name's length.</summary>
    readonly record struct Row(int At, uint FolderAndLength)
    {
        const int LengthBits = 12;
        public const int LongestName = (1 << LengthBits) - 1, MostFolders = 1 << (32 - LengthBits);
        public Row(int at, int folder, int length) : this(at, (uint)folder << LengthBits | (uint)length) { }
        public int Folder => (int)(FolderAndLength >> LengthBits);
        public int Length => (int)(FolderAndLength & LongestName);
    }

    /// <summary>The paths of relpath.nt by uuid.</summary>
    sealed record Paths(Dictionary<Id, Row> Rows, string[] Folders, byte[] Names);

    static Paths PathsOf(byte[] relpathNt)
    {
        var rows = new Dictionary<Id, Row>(relpathNt.Length / 180);
        var names = new byte[relpathNt.Length / 8];
        var folders = new List<string>();
        // a folder by the hash of its bytes; one whose hash another has already is kept again for each of its files
        var known = new Dictionary<ulong, (int Folder, byte[] Text)>();
        int used = 0;
        foreach (var line in new Lines(relpathNt))
        {
            int cut = line.Value.LastIndexOf((byte)'/') + 1;
            ReadOnlySpan<byte> folder = line.Value[..cut], name = line.Value[cut..];
            if (name.Length > Row.LongestName) throw new InvalidDataException("asset catalog: a file name of " + name.Length + " bytes");
            ulong hash = 14695981039346656037;
            foreach (byte b in folder) hash = (hash ^ b) * 1099511628211;
            int at;
            if (known.TryGetValue(hash, out var had) && folder.SequenceEqual(had.Text)) at = had.Folder;
            else
            {
                at = folders.Count;
                if (at == Row.MostFolders) throw new InvalidDataException("asset catalog: too many folders");
                folders.Add(Encoding.UTF8.GetString(folder));
                known.TryAdd(hash, (at, folder.ToArray()));
            }
            if (!rows.TryAdd(Id.Of(line.Uuid), new Row(used, at, name.Length))) continue;    // the first path of a uuid stays
            if (used + name.Length > names.Length) Array.Resize(ref names, Math.Max(names.Length * 2, used + name.Length));
            name.CopyTo(names.AsSpan(used));
            used += name.Length;
        }
        Array.Resize(ref names, used);
        return new(rows, folders.ToArray(), names);
    }

    static Dictionary<Id, Id> UuidsOf(byte[] llidNt)
    {
        var uuids = new Dictionary<Id, Id>(llidNt.Length / 180);
        foreach (var line in new Lines(llidNt)) uuids.TryAdd(Id.Of(line.Value), Id.Of(line.Uuid));   // the first uuid of an llid stays
        return uuids;
    }

    /// <summary>The llids that resolve, each with its path (an llid whose uuid has no path resolves to nothing, so it is left out).</summary>
    sealed class Table
    {
        readonly Guid[] ids;                    // in order
        readonly Row[] rows;                    // each one's path
        readonly Dictionary<string, Row> others = new();    // the ids that are no GUID
        readonly string[] folders;
        readonly Cache.BlockBytes names;

        public Table(Dictionary<Id, Id> uuids, Paths paths)
        {
            (folders, names) = (paths.Folders, Cache.BlockBytes.Of(paths.Names));
            (ids, rows) = (new Guid[uuids.Count], new Row[uuids.Count]);
            int n = 0;
            foreach (var (llid, uuid) in uuids)
            {
                if (!paths.Rows.TryGetValue(uuid, out var at)) continue;
                if (llid.Other != null) others.Add(llid.Other, at);
                else (ids[n], rows[n++]) = (llid.Guid, at);
            }
            if (n < ids.Length) { Array.Resize(ref ids, n); Array.Resize(ref rows, n); }
            Array.Sort(ids, rows);
        }

        public int Count => rows.Length + others.Count;

        bool TryRow(in Id id, out Row row)
        {
            if (id.Other != null) return others.TryGetValue(id.Other, out row);
            int i = Array.BinarySearch(ids, id.Guid);
            row = i < 0 ? default : rows[i];
            return i >= 0;
        }

        public bool Has(in Id id) => TryRow(id, out _);

        public string Find(in Id id)
        {
            if (!TryRow(id, out var r)) return null;
            Span<byte> bytes = stackalloc byte[r.Length];
            names.Read(r.At, bytes);
            Span<char> name = stackalloc char[r.Length];
            return string.Concat(folders[r.Folder], name[..Encoding.UTF8.GetChars(bytes, name)]);
        }

        /// <summary>The bytes held for the paths, and those of the paths.</summary>
        public (long Held, long Paths) Size => (names.Held + folders.Sum(f => 30L + 2 * f.Length), rows.Concat(others.Values).Sum(r => (long)r.Length + folders[r.Folder].Length));
    }

    /// <summary>The lines of a file that name an id: "&lt;urn:uuid:ID&gt; &lt;.../llid|relpath&gt; "value" ...": the id, then a predicate ending in
    /// /llid or /relpath, then the value. Other lines are passed over.</summary>
    internal ref struct Lines(ReadOnlySpan<byte> file)
    {
        ReadOnlySpan<byte> rest = file;

        public ReadOnlySpan<byte> Uuid { get; private set; }
        public ReadOnlySpan<byte> Value { get; private set; }
        public readonly Lines Current => this;
        public readonly Lines GetEnumerator() => this;

        public bool MoveNext()
        {
            while (rest.Length > 0)
            {
                int end = rest.IndexOfAny((byte)'\n', (byte)'\r');
                var line = end < 0 ? rest : rest[..end];
                rest = end < 0 ? default : rest[(end + 1)..];
                if (Parse(line)) return true;
            }
            return false;
        }

        bool Parse(ReadOnlySpan<byte> l)
        {
            var head = "<urn:uuid:"u8;
            if (!l.StartsWith(head)) return false;
            l = l[head.Length..];
            int i = 0;
            while (i < l.Length && (char.IsAsciiHexDigit((char)l[i]) || l[i] == '-')) i++;
            if (i == 0 || i >= l.Length || l[i] != '>') return false;
            var uuid = l[..i];
            if (!Next(ref l, i + 1, (byte)'<')) return false;
            int close = l.IndexOf((byte)'>');
            if (close < 0 || !(l[..close].EndsWith("/llid"u8) || l[..close].EndsWith("/relpath"u8))) return false;
            if (!Next(ref l, close + 1, (byte)'"')) return false;
            int quote = l.IndexOf((byte)'"');
            if (quote < 0) return false;
            Uuid = uuid;
            Value = l[..quote];
            return true;
        }

        /// <summary>Past the white space at <paramref name="at"/> (at least one) and the <paramref name="open"/> after it.</summary>
        static bool Next(ref ReadOnlySpan<byte> l, int at, byte open)
        {
            int i = at;
            while (i < l.Length && (l[i] == ' ' || l[i] is >= 9 and <= 13)) i++;
            if (i == at || i >= l.Length || l[i] != open) return false;
            l = l[(i + 1)..];
            return true;
        }
    }

    /// <summary>"/Model/Map/Tria/Cube/x.nif" for "urn:llid:085d045d-..." (or the bare id), or null.</summary>
    public string RelPath(string llid)
    {
        if (string.IsNullOrEmpty(llid)) return null;
        if (llid.StartsWith("urn:llid:", StringComparison.OrdinalIgnoreCase)) llid = llid[9..];
        var id = Id.Of(llid);
        return table.Find(id) ?? (added != null && added.TryGetValue(id, out var own) ? own : null);
    }

    /// <summary>Splits a catalog path into (archive relative to Data, entry): the first two folders name the archive.</summary>
    public static (string archive, string entry) Split(string relPath)
    {
        var parts = relPath.TrimStart('/').Split('/', 3);
        if (parts.Length < 3) return (null, null);
        return ($"Resource/{parts[0]}/{parts[1]}", parts[2].ToLowerInvariant());
    }

    public (string archive, string entry) Resolve(string llid)
    {
        var p = RelPath(llid);
        return p == null ? (null, null) : Split(p);
    }
}
