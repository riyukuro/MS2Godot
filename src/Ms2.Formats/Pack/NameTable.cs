using System.Text;

namespace Ms2.Formats.Pack;

/// <summary>
/// The entries of one open archive by name, ignoring case: the file names (the part after the last '/') and the folders, each folder once,
/// in blocks of UTF-8, the header fields that differ from entry to entry in one array, and two chained hash tables, for the whole names
/// and for the file names alone (the first entry of each: a file name comes up to 2000 times in an archive). The archives a session opens
/// hold some 200k names; as strings in a dictionary and a set they were 35 MB on the heap for the whole session, here they are less than
/// half of that. A lookup allocates nothing.
/// </summary>
sealed class NameTable
{
    readonly Texts files, folders;
    readonly int[] folder;                  // each entry's place in the folders
    readonly Row[] rows;
    PackIndex.Head[] kinds;                 // the version, part and flag the entries have: an archive has a handful of them
    uint[] offsetHigh;                      // the offsets' upper halves, null when there are none (an archive under 4 GB)
    int[] ordinal;                          // null when each entry's is its row
    readonly int[] first, next;             // the rows by whole name, 1-based, 0 = none
    readonly int[] fileFirst, fileNext;     // the first row of each file name
    readonly WeakReference<string[]> names = new(null);

    public int Count => rows.Length;

    readonly record struct Row(uint Offset, uint Encoded, uint Compressed, uint Size, int Kind);

    /// <summary>The table of <paramref name="entries"/>, <paramref name="part"/> being each one's part file (null: none). A name that comes
    /// twice, ignoring case, keeps its first place and spelling and takes the later header.</summary>
    public NameTable(PackIndex.Entry[] entries, int[] part)
    {
        int n = 0, fileBytes = 0, folderBytes = 0;
        var known = new Dictionary<string, int>(StringComparer.Ordinal);
        string last = null;
        folder = new int[entries.Length];
        for (int i = 0; i < entries.Length; i++)
        {
            string name = entries[i].Name;
            int cut = FileAt(name);
            fileBytes = checked(fileBytes + Encoding.UTF8.GetByteCount(name.AsSpan(cut)));
            if (last != null && name.AsSpan(0, cut).SequenceEqual(last)) { folder[i] = folder[i - 1]; continue; }
            last = name[..cut];
            if (known.TryAdd(last, known.Count)) folderBytes = checked(folderBytes + Encoding.UTF8.GetByteCount(last));
            folder[i] = known[last];
        }
        folders = new Texts(known.Count, folderBytes);
        foreach (var (name, f) in known) folders.Put(f, name);         // in the order they were added
        files = new Texts(entries.Length, fileBytes);
        rows = new Row[entries.Length];
        next = new int[entries.Length];
        fileNext = new int[entries.Length];
        first = new int[Math.Max(entries.Length, 1)];
        fileFirst = new int[first.Length];
        for (int i = 0; i < entries.Length; i++)
        {
            var e = entries[i];
            var head = new PackIndex.Head(e, part == null ? 0 : part[i]);
            int cut = FileAt(e.Name);
            uint hash = Hash(Basis, e.Name.AsSpan(0, cut)), fileHash = Hash(Basis, e.Name.AsSpan(cut));
            hash = Hash(hash, e.Name.AsSpan(cut));
            ref int link = ref first[Place(hash)];
            while (link != 0 && !Is(link - 1, e.Name, cut)) link = ref next[link - 1];
            if (link != 0) { this[link - 1] = head; continue; }
            this[n] = head;
            folder[n] = folder[i];
            files.Put(n, e.Name.AsSpan(cut));
            link = ++n;
            ref int file = ref fileFirst[Place(fileHash)];
            while (file != 0 && !Same(files[file - 1], e.Name.AsSpan(cut))) file = ref fileNext[file - 1];
            if (file == 0) file = n;
        }
        if (n == entries.Length) return;
        Array.Resize(ref rows, n);
        if (offsetHigh != null) Array.Resize(ref offsetHigh, n);
        if (ordinal != null) Array.Resize(ref ordinal, n);
        Array.Resize(ref folder, n);
        Array.Resize(ref next, n);
        Array.Resize(ref fileNext, n);
    }

    /// <summary>What a header shares with others: the rest of it is zero.</summary>
    static PackIndex.Head Kind(in PackIndex.Head h) => new() { Version = h.Version, Part = h.Part, BufferFlag = h.BufferFlag };

    /// <summary>The row of the entry named <paramref name="name"/> ('/' separators), -1 when there is none.</summary>
    public int Find(ReadOnlySpan<char> name)
    {
        int cut = FileAt(name);
        for (int i = first[Place(Hash(Basis, name))]; i != 0; i = next[i - 1])
            if (Is(i - 1, name, cut)) return i - 1;
        return -1;
    }

    /// <summary>The row of the first entry whose file name is that of <paramref name="path"/> (a path or a bare file name), or -1.</summary>
    public int FindFile(ReadOnlySpan<char> path)
    {
        var file = path[(path.LastIndexOfAny('/', '\\') + 1)..];
        for (int i = fileFirst[Place(Hash(Basis, file))]; i != 0; i = fileNext[i - 1])
            if (Same(files[i - 1], file)) return i - 1;
        return -1;
    }

    public PackIndex.Head this[int row]
    {
        get
        {
            var p = rows[row];
            return kinds[p.Kind] with
            {
                Offset = p.Offset | (offsetHigh == null ? 0 : (ulong)offsetHigh[row] << 32),
                EncodedFileSize = p.Encoded, CompressedFileSize = p.Compressed, FileSize = p.Size,
                Ordinal = ordinal == null ? row : ordinal[row],
            };
        }
        set
        {
            var kind = Kind(value);
            int k = 0, have = kinds?.Length ?? 0;
            while (k < have && !(kinds[k].Version == kind.Version && kinds[k].Part == kind.Part && kinds[k].BufferFlag == kind.BufferFlag)) k++;
            if (k == have)
            {
                var more = new PackIndex.Head[have + 1];
                kinds?.CopyTo(more, 0);
                more[k] = kind;
                kinds = more;
            }
            rows[row] = new Row((uint)value.Offset, value.EncodedFileSize, (uint)value.CompressedFileSize, (uint)value.FileSize, k);
            uint high = (uint)(value.Offset >> 32);
            if (high != 0) offsetHigh ??= new uint[rows.Length];
            if (offsetHigh != null) offsetHigh[row] = high;
            if (value.Ordinal != row && ordinal == null)
            {
                ordinal = new int[rows.Length];
                for (int i = 0; i < ordinal.Length; i++) ordinal[i] = i;
            }
            if (ordinal != null) ordinal[row] = value.Ordinal;
        }
    }

    public string Name(int row)
    {
        ReadOnlySpan<byte> a = folders[folder[row]], b = files[row];
        Span<byte> all = a.Length + b.Length <= 512 ? stackalloc byte[512] : new byte[a.Length + b.Length];
        a.CopyTo(all);
        b.CopyTo(all[a.Length..]);
        return Encoding.UTF8.GetString(all[..(a.Length + b.Length)]);
    }

    /// <summary>All names in the entries' order. The strings are made for the asker and kept only until a full collection: some thirty
    /// tables go through them one after the other while the game starts, and none does in play.</summary>
    public IEnumerable<string> Names()
    {
        if (names.TryGetTarget(out var list)) return list;
        list = new string[Count];
        for (int i = 0; i < list.Length; i++) list[i] = Name(i);
        names.SetTarget(list);
        return list;
    }

    bool Is(int row, ReadOnlySpan<char> name, int cut) =>
        Same(files[row], name[cut..]) && Same(folders[folder[row]], name[..cut]);

    static int FileAt(ReadOnlySpan<char> name) => name.LastIndexOf('/') + 1;

    /// <summary>Equal as <see cref="StringComparison.OrdinalIgnoreCase"/> has it.</summary>
    static bool Same(ReadOnlySpan<byte> name, ReadOnlySpan<char> key)
    {
        if (name.Length < key.Length) return false;             // a UTF-8 text has no fewer bytes than chars
        if (Ascii.EqualsIgnoreCase(name, key)) return true;
        return !Ascii.IsValid(name) && SameWide(name, key);
    }

    static bool SameWide(ReadOnlySpan<byte> name, ReadOnlySpan<char> key)
    {
        Span<char> wide = name.Length <= 512 ? stackalloc char[512] : new char[name.Length];
        return ((ReadOnlySpan<char>)wide[..Encoding.UTF8.GetChars(name, wide)]).Equals(key, StringComparison.OrdinalIgnoreCase);
    }

    int Place(uint hash) => (int)((ulong)((hash ^ hash >> 15) * 0x9e3779b1u) * (uint)first.Length >> 32);

    const uint Basis = 2166136261;

    static uint Hash(uint h, ReadOnlySpan<char> name)
    {
        foreach (char c in name)
        {
            uint u = c < 0x80 ? char.IsAsciiLetterLower(c) ? c - 32u : c : char.IsSurrogate(c) ? 0xd800u : char.ToUpperInvariant(c);
            h = (h ^ u) * 16777619;
        }
        return h;
    }

    /// <summary>Texts one behind the other in a block of UTF-8, put in their order.</summary>
    readonly struct Texts(int count, int bytes)
    {
        readonly byte[] text = new byte[bytes];
        readonly int[] start = new int[count + 1];

        public void Put(int i, ReadOnlySpan<char> s) => start[i + 1] = start[i] + Encoding.UTF8.GetBytes(s, text.AsSpan(start[i]));

        public ReadOnlySpan<byte> this[int i] => text.AsSpan(start[i], start[i + 1] - start[i]);
    }
}
