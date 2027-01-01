namespace Ms2.Formats.Pack;

/// <summary>What a server's data pack lays over one open archive: its own files, and the changes to the archive's tables, by the entry's row.</summary>
sealed class PackLayer
{
    /// <summary>An entry the pack has a say in: one of its files, or changes to the archive's own bytes.</summary>
    internal sealed class Laid
    {
        internal int File = -1;
        internal readonly List<List<RowChange>> Changes = [];
        internal volatile int Size = -1;                                // of the changed table, known after its first read
        internal readonly WeakReference<byte[]> Table = new(null);      // the changed table, until a full collection
    }

    const int MostTables = 100_000;

    readonly ServerPack pack;
    readonly Dictionary<int, Laid> rows = [];

    PackLayer(ServerPack pack) => this.pack = pack;

    public Laid Of(int row) => rows.GetValueOrDefault(row);

    /// <summary>The rows of the tables that changes were laid over, with those changes.</summary>
    public IEnumerable<(int Row, IEnumerable<RowChange> Changes)> Changed() => rows.Where(r => r.Value.File < 0).Select(r => (r.Key, r.Value.Changes.SelectMany(c => c)));

    /// <summary>The names of an archive with the pack's laid over them; null when the pack has nothing for it. A new file of the pack is an
    /// entry behind the archive's own, so a search by file name alone finds the game's first.</summary>
    /// <param name="part">Each entry's part file, null for an archive of one file.</param>
    public static PackLayer Over(ServerPack pack, string archive, PackIndex.Entry[] entries, int[] part, ref NameTable names)
    {
        archive = ServerPackRules.OwnSpelling(archive.Replace('\\', '/'));
        if (archive == null) return null;
        var layer = new PackLayer(pack);
        if (archive == "Xml") layer.LayTables(names);       // first: a change is for the game's tables, not for a file of the pack
        List<PackIndex.Entry> added = null;
        for (int i = 0; i < pack.Files.Count; i++)
        {
            var f = pack.Files[i];
            if (f.Archive != archive) continue;
            int row = names.Find(f.Name);
            if (row >= 0 && ServerPackRules.KindOf(f.Name) == ServerPackRules.Kind.Xml && !f.Name.EndsWith(".xblock", StringComparison.OrdinalIgnoreCase))
            {
                pack.Log($"{f}: the game has this file already; it is left out (tables are changed by rows)");
                continue;
            }
            if (row < 0)
            {
                row = names.Count + (added ??= []).Count;
                added.Add(new PackIndex.Entry { Name = f.Name, Ordinal = -1, FileSize = (ulong)f.Size });
            }
            layer.rows[row] = new Laid { File = i };
        }
        if (added != null)
        {
            // the archive's own entries keep their rows: a name that comes twice in it is one row, there as here
            if (part != null) Array.Resize(ref part, entries.Length + added.Count);
            names = new NameTable([.. entries, .. added], part);
        }
        return layer.rows.Count > 0 ? layer : null;
    }

    void LayTables(NameTable names)
    {
        Dictionary<string, HashSet<string>> folders = null;
        foreach (var (file, changes) in pack.Tables)
        {
            int star = changes[0].Star;
            if (star < 0) { if (!Lay(names, file, changes)) NotThere(changes); continue; }
            folders ??= Folders(names);
            var inside = folders[file[..star]];
            if (inside.Count > ServerPackRules.MaxStar)
            {
                pack.Log($"{file}: its * fits more than {ServerPackRules.MaxStar} folders; it changes nothing");
                continue;
            }
            bool any = false;
            foreach (string folder in inside) any |= Lay(names, string.Concat(file.AsSpan(0, star), folder, file.AsSpan(star + 1)), changes);
            if (!any) NotThere(changes);
        }
    }

    void NotThere(List<RowChange> changes)
    {
        foreach (var c in changes) pack.Log($"{c}: the game data has no such table");
    }

    bool Lay(NameTable names, string file, List<RowChange> changes)
    {
        int row = names.Find(file);
        if (row < 0) return false;
        if (!rows.TryGetValue(row, out var laid))
        {
            if (rows.Count == MostTables)
            {
                pack.Log($"{file}: more than {MostTables} tables would change; this one does not");
                return true;
            }
            rows[row] = laid = new Laid();
        }
        laid.Changes.Add(changes);
        return true;
    }

    /// <summary>The folders directly in each folder a <c>*</c> stands in, one more than a <c>*</c> may fit at most.</summary>
    Dictionary<string, HashSet<string>> Folders(NameTable names)
    {
        var found = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (string file in pack.Tables.Keys)
            if (file.IndexOf('*') is >= 0 and var star) found.TryAdd(file[..star], new(StringComparer.OrdinalIgnoreCase));
        string last = null;
        foreach (string name in names.Names())
        {
            int end = name.LastIndexOf('/') + 1;
            if (last != null && last.Length == end && name.AsSpan().StartsWith(last)) continue;
            last = name[..end];
            for (int at = 0, next; (next = last.IndexOf('/', at)) >= 0; at = next + 1)
                if (found.TryGetValue(last[..at], out var inside) && inside.Count <= ServerPackRules.MaxStar) inside.Add(last[at..next]);
        }
        return found;
    }

    public long SizeOf(Laid laid, string entry, Func<byte[]> own) => laid.File >= 0 ? pack.Files[laid.File].Size : laid.Size is >= 0 and var size ? size : Read(laid, entry, own).Length;

    /// <summary>The bytes of an entry the pack has a say in, the caller's own array. <paramref name="own"/> reads the archive's.</summary>
    public byte[] Read(Laid laid, string entry, Func<byte[]> own)
    {
        if (laid.File >= 0) return pack.Read(laid.File);
        if (laid.Table.TryGetTarget(out var kept)) return kept.AsSpan().ToArray();
        // a change for one language counts over one for all of them, and of two alike the later one
        var changes = laid.Changes.SelectMany(c => c).OrderBy(c => c.Star < 0).ThenBy(c => c.Order).ToList();
        bool told = laid.Size >= 0;
        var table = RowTable.Apply(own(), changes, told ? null : (change, note) => pack.Note(entry, change, note), out string fault);
        if (fault != null && !told) pack.Log($"{entry}: it is not changed: {fault}");
        laid.Size = table.Length;
        laid.Table.SetTarget(table);
        return table.AsSpan().ToArray();
    }

    internal static string Words(RowNote note) => note switch
    {
        RowNote.NoRow => "no row has this name",
        RowNote.NoParent => "there is no such parent; the row is not added",
        RowNote.AtTheEnd => "the row it stands beside is not there; it goes to the end",
        RowNote.Several => "several rows have this name; none is changed",
        RowNote.Address => "the row has a web address, which a pack can not change",
        RowNote.Overruled => "a later change counts over it",
        _ => note.ToString(),
    };
}
