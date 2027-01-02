using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace Ms2.Formats.Pack;

/// <summary>
/// A server's data pack: a folder with <c>list.json</c> and the files the list names, each stored under its SHA-256 (docs/server-data.md).
/// <see cref="PackSet"/> lays it over the player's own files. An open pack has passed every rule of <see cref="ServerPackRules"/>.
/// </summary>
public sealed class ServerPack
{
    /// <summary>One file of the list: an entry of an archive, a loose file (<see cref="Archive"/> null), or row changes (<see cref="Name"/> null too).</summary>
    public readonly record struct PackFile(string Archive, string Name, int Size, string Hash)
    {
        public bool Rows => Name == null;
        public override string ToString() => Rows ? "row changes " + Hash[..8] : Archive == null ? Name : Archive + ": " + Name;
    }

    /// <summary>A model id the pack adds to the game's catalog, with the model's place.</summary>
    public readonly record struct Asset(Guid Id, string Archive, string Entry);

    public const string ListName = "list.json", FilesFolder = "files";

    /// <summary>The word of <c>requires</c> for a pack with files in <c>blocks/</c>.</summary>
    public const string Screen = "screen";

    /// <summary>The words of <c>requires</c> this client knows.</summary>
    static readonly HashSet<string> abilities = new(StringComparer.Ordinal) { Screen };

    public string Folder { get; }
    /// <summary>The SHA-256 of the list, in small hex letters: what tells packs apart.</summary>
    public string Hash { get; private set; }
    public string Id { get; private set; }
    public string Name { get; private set; }
    public long Revision { get; private set; }
    /// <summary>The game data it is made for: KMS or GMS2.</summary>
    public string Region { get; private set; }
    public bool Needed { get; private set; }
    public IReadOnlyList<PackFile> Files => files;
    public IReadOnlyList<Asset> Assets => assets;

    PackFile[] files = [];
    Asset[] assets = [];
    /// <summary>The bytes of all its files, each counted once.</summary>
    public long Size { get; private set; }

    readonly Action<string> log;
    readonly string filesFolder;
    bool[] known;                       // the files whose hash this run has compared

    /// <summary>The row changes by the name of their table, as the changes write it (with a <c>*</c>, one entry for all languages).</summary>
    internal readonly Dictionary<string, List<RowChange>> Tables = new(StringComparer.OrdinalIgnoreCase);

    ServerPack(string folder, Action<string> log) => (Folder, filesFolder, this.log) = (folder, folder == null ? null : Path.Combine(folder, FilesFolder), log);

    /// <summary>Opens the pack in <paramref name="folder"/> and checks all of it. <paramref name="log"/> is told, on any thread, what of the
    /// pack does not fit the player's files.</summary>
    /// <param name="nifXml">Gives the path of the description of the model files (nif.xml); asked for a pack with models only.</param>
    /// <exception cref="ServerPackException">It breaks a rule, or a file is missing or damaged: nothing of it is used.</exception>
    public static ServerPack Open(string folder, Action<string> log = null, Func<string> nifXml = null)
    {
        var pack = new ServerPack(folder, log);
        try
        {
            pack.ReadList(ReadFile(Path.Combine(folder, ListName), ServerPackRules.MaxList, "the list"));
            pack.ReadFiles(nifXml);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new ServerPackException("it can not be read: " + e.Message, e); }
        return pack;
    }

    /// <summary>Reads a list alone and checks what can be checked without the files: which there are, where they go and how large they are.</summary>
    /// <exception cref="ServerPackException">It breaks a rule.</exception>
    public static ServerPack OfList(byte[] list)
    {
        if (list.Length > ServerPackRules.MaxList) throw new ServerPackException($"the list is larger than {ServerPackRules.MaxList} bytes");
        var pack = new ServerPack(null, null);
        pack.ReadList(list);
        return pack;
    }

    /// <summary>Opens a pack of <see cref="ServerPackStore"/>. <paramref name="checkedBefore"/>: its files have passed the check once, so their
    /// names and sizes are looked at only, and a file's hash when it is first read.</summary>
    /// <param name="passed">Told the size of each file that the check is through with, on any thread.</param>
    internal static ServerPack OpenKept(string root, string listPath, bool checkedBefore, Action<string> log, Func<string> nifXml, Action<string> damaged,
        Action<int> passed = null, CancellationToken stop = default)
    {
        var pack = new ServerPack(root, log) { damaged = damaged, kept = true };
        try
        {
            pack.ReadList(ReadFile(listPath, ServerPackRules.MaxList, "the list"));
            if (!checkedBefore) pack.ReadFiles(nifXml, passed, stop);
            else pack.LookAtFiles();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new ServerPackException("it can not be read: " + e.Message, e); }
        return pack;
    }

    bool kept;                          // from a server, not from its author's folder: the player's log says nothing of what is in it
    Action<string> damaged;             // told the hash of each file whose content is not that of the list, on any thread

    static byte[] ReadFile(string path, int most, string what)
    {
        using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1);
        if (f.Length > most) throw new ServerPackException($"{what} is larger than {most} bytes");
        var b = new byte[f.Length];
        f.ReadExactly(b);
        return b;
    }

    void ReadList(byte[] list)
    {
        Hash = Convert.ToHexString(SHA256.HashData(list)).ToLowerInvariant();
        try
        {
            using var doc = JsonDocument.Parse(list.AsMemory(ServerPackRules.Mark(list)), new JsonDocumentOptions { MaxDepth = 8 });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw new FormatException("it is no object");
            // the format and the abilities come first: what follows may look different in a later one
            if (Whole(root, "format") is not 1 and var format) throw new ServerPackException($"it has format {format}, this client knows format 1") { Newer = format > 1 };
            if (root.TryGetProperty("requires", out var requires))
                foreach (var word in Of(requires, "requires", JsonValueKind.Array).EnumerateArray())
                    if (!abilities.Contains(Of(word, "requires", JsonValueKind.String).GetString())) throw new ServerPackException($"it needs a client that knows \"{Shown(word.GetString())}\"") { Newer = true };
            Id = Text(root, "id");
            if (Id.Length is 0 or > 64 || !Id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')) throw new FormatException("\"id\" has letters, digits and - _ . only, 64 at most");
            Name = Text(root, "name");
            if (string.IsNullOrWhiteSpace(Name) || Name.Length > 100 || !Showable(Name)) throw new FormatException("\"name\" is empty, longer than 100 characters or has characters that do not show");
            Revision = Whole(root, "revision");
            if (Revision < 0) throw new FormatException("\"revision\" is below 0");
            var data = Member(root, "base", JsonValueKind.Object);
            Region = Text(data, "region");
            long version = Whole(data, "version");
            if (!(Region == "KMS" && version == 2525 || Region == "GMS2" && version == 12)) throw new ServerPackException($"it is made for game data this client does not read ({Shown(Region)} {version})");
            Needed = Member(root, "needed", JsonValueKind.Undefined).ValueKind switch
            {
                JsonValueKind.True => true, JsonValueKind.False => false, _ => throw new FormatException("\"needed\" is not true or false"),
            };
            ReadPlaces(Member(root, "files", JsonValueKind.Array));
            if (root.TryGetProperty("assets", out var ids)) ReadAssets(Of(ids, "assets", JsonValueKind.Array));
        }
        // a lone half of a surrogate pair is an InvalidOperationException
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException) { throw new ServerPackException($"{ListName}: {e.Message}", e); }
    }

    void ReadPlaces(JsonElement list)
    {
        int count = list.GetArrayLength();
        if (count > ServerPackRules.MaxFiles) throw new ServerPackException($"it has {count} files; at most {ServerPackRules.MaxFiles}");
        files = new PackFile[count];
        known = new bool[count];
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sizes = new Dictionary<string, long>(StringComparer.Ordinal);
        long all = 0, rows = 0;
        int n = 0, panels = 0;
        foreach (var f in list.EnumerateArray())
        {
            string at = $"files, {n + 1}";
            Of(f, at, JsonValueKind.Object);
            bool isRows = f.TryGetProperty("rows", out var r) && r.ValueKind != JsonValueKind.False;
            if (isRows && r.ValueKind != JsonValueKind.True) throw new FormatException($"{at}: \"rows\" is not true or false");
            bool inArchive = f.TryGetProperty("archive", out _) || f.TryGetProperty("entry", out _), loose = f.TryGetProperty("path", out _);
            if ((isRows ? 1 : 0) + (inArchive ? 1 : 0) + (loose ? 1 : 0) != 1) throw new FormatException($"{at}: it needs one place: \"rows\", \"archive\" with \"entry\", or \"path\"");
            string archive = null, name = null;
            if (inArchive)
            {
                (archive, name) = (Text(f, "archive"), Text(f, "entry"));
                archive = ServerPackRules.OwnSpelling(archive) ?? throw new ServerPackException($"a pack can not add to {Shown(archive)}");
            }
            else if (loose) name = Text(f, "path");
            long size = Whole(f, "size");
            string hash = Text(f, "sha256");
            if (hash.Length != 64 || !hash.All(char.IsAsciiHexDigitLower)) throw new FormatException($"{at}: \"sha256\" is no hash in small letters");
            if (name != null)
            {
                if (ServerPackRules.PlaceFault(archive, name) is { } fault) throw new ServerPackException($"{Shown(name)}: {fault}");
                if (!names.Add(archive + ":" + name)) throw new ServerPackException($"{name} comes twice");
            }
            if (name != null && ServerPackRules.IsBlock(name))
            {
                if (size > ServerPackRules.MaxBlock) throw new ServerPackException($"{name}: a file of {size} bytes; at most {ServerPackRules.MaxBlock}");
                if (ServerPackRules.IsBlockPanel(name) && ++panels > ServerPackRules.MaxBlockPanels) throw new ServerPackException($"it has more than {ServerPackRules.MaxBlockPanels} panels");
            }
            if (!Needed && (name == null || !ServerPackRules.MayBeOptional(archive, name)))
                throw new ServerPackException($"{(name ?? "a file with row changes")} can only be in a pack that every player needs");
            if (size is < 1 or > ServerPackRules.MaxFile) throw new ServerPackException($"{name ?? at}: a file of {size} bytes; at most {ServerPackRules.MaxFile}");
            if ((all += size) > ServerPackRules.MaxAll) throw new ServerPackException($"its files have more than {ServerPackRules.MaxAll} bytes");
            if (isRows && (rows += size) > ServerPackRules.MaxRowBytes) throw new ServerPackException($"its row changes have more than {ServerPackRules.MaxRowBytes} bytes");
            if (sizes.TryAdd(hash, size)) Size += size;
            else if (sizes[hash] != size) throw new ServerPackException($"{name ?? at}: the same file with two sizes");
            files[n++] = new(archive, name, (int)size, hash);
        }
    }

    void ReadAssets(JsonElement list)
    {
        int count = list.GetArrayLength(), n = 0;
        if (count > ServerPackRules.MaxAssets) throw new ServerPackException($"it has {count} model ids; at most {ServerPackRules.MaxAssets}");
        assets = new Asset[count];
        var ids = new HashSet<Guid>();
        foreach (var a in list.EnumerateArray())
        {
            string at = $"assets, {n + 1}";
            Of(a, at, JsonValueKind.Object);
            string id = Text(a, "id"), archive = Text(a, "archive"), entry = Text(a, "entry");
            if (!Guid.TryParseExact(id, "D", out var guid)) throw new FormatException($"{at}: \"{Shown(id)}\" is no id (8-4-4-4-12 hex digits)");
            if (!ids.Add(guid)) throw new FormatException($"{at}: {guid} comes twice");
            // the game's catalog names a model by its path under Resource/, whose first two parts are the archive
            if (ServerPackRules.OwnSpelling(archive) is not { } own || !own.StartsWith("Resource/Model/", StringComparison.Ordinal)) throw new ServerPackException($"{at}: {Shown(archive)} has no models");
            if (ServerPackRules.PlaceFault(own, entry) is { } fault) throw new ServerPackException($"{at}: {Shown(entry)}: {fault}");
            assets[n++] = new(guid, own, entry);
        }
    }

    // files over this size are checked one after the other: what a check holds is a multiple of the file
    const int Large = 1 << 20;

    void ReadFiles(Func<string> nifXml, Action<int> passed = null, CancellationToken stop = default)
    {
        var models = files.Any(f => !f.Rows && ServerPackRules.IsModel(f.Name)) ? ModelFiles(nifXml) : null;
        var changes = new List<RowChange>();
        var small = new List<int>();
        void Check(int i, byte[] b)
        {
            ServerPackRules.CheckContent(files[i].Name, b, models, files[i].Archive + "/" + files[i].Name);
            passed?.Invoke(b.Length);
        }
        for (int i = 0; i < files.Length; i++)
        {
            if (!files[i].Rows && files[i].Size <= Large) { small.Add(i); continue; }
            stop.ThrowIfCancellationRequested();
            var b = ReadChecked(i);
            if (files[i].Rows)
            {
                RowChange.Parse(files[i].ToString(), b, changes);
                passed?.Invoke(b.Length);
            }
            else Check(i, b);
        }
        // of several faults the first one of the list is told, however the threads run
        ServerPackException fault = null;
        int first = int.MaxValue;
        Parallel.For(0, small.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Min(Environment.ProcessorCount, 4), CancellationToken = stop }, (k, loop) =>
        {
            try { Check(small[k], ReadChecked(small[k])); }
            catch (Exception e)
            {
                loop.Break();
                lock (small) if (k < first) (first, fault) = (k, e as ServerPackException ?? new ServerPackException($"{files[small[k]]}: {e.Message}", e));
            }
        });
        if (fault != null) throw fault;
        Sort(changes);
    }

    void LookAtFiles()
    {
        var changes = new List<RowChange>();
        for (int i = 0; i < files.Length; i++)
        {
            if (files[i].Rows) RowChange.Parse(files[i].ToString(), ReadChecked(i), changes);
            else if (new FileInfo(PathOf(i)) is var f && (!f.Exists || f.Length != files[i].Size)) throw new ServerPackException($"{files[i]}: the file is missing or has another size");
        }
        Sort(changes);
    }

    void Sort(List<RowChange> changes)
    {
        foreach (var c in changes)
        {
            if (!Tables.TryGetValue(c.File, out var of))
            {
                if (Tables.Count == ServerPackRules.MaxTables) throw new ServerPackException($"it changes more than {ServerPackRules.MaxTables} tables");
                Tables[c.File] = of = [];
            }
            of.Add(c);
        }
    }

    static Nif.NifSpec ModelFiles(Func<string> nifXml)
    {
        const string missing = "the description of the model files (nif.xml) to check its models with ";
        if (nifXml?.Invoke() is not { Length: > 0 } path) throw new ServerPackException(missing + "is missing");
        try { return new(path); }
        catch (Exception e) { throw new ServerPackException(missing + "can not be read: " + e.Message, e); }
    }

    byte[] ReadChecked(int file)
    {
        try { return Read(file); }
        catch (InvalidDataException e) { throw new ServerPackException(e.Message, e); }
    }

    string PathOf(int file) => Path.Combine(filesFolder, files[file].Hash);

    /// <summary>The bytes of a file of the list, the caller's own array. Its hash is compared the first time, and each time with <paramref name="again"/>.</summary>
    /// <exception cref="InvalidDataException">The file on the disk is not the one of the list.</exception>
    internal byte[] Read(int file, bool again = false)
    {
        var f = files[file];
        var b = ReadFile(PathOf(file), ServerPackRules.MaxFile, f.ToString());
        if (b.Length != f.Size) throw new InvalidDataException($"{f}: {b.Length} bytes instead of {f.Size}");
        if (again || !Volatile.Read(ref known[file]))
        {
            if (Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant() != f.Hash)
            {
                damaged?.Invoke(f.Hash);
                throw new InvalidDataException($"{f}: its content is not that of the list");
            }
            Volatile.Write(ref known[file], true);
        }
        return b;
    }

    /// <summary>The pack's loose files in a folder (<c>Sound</c>): each one's name there and the file it lies in. They count before the player's.</summary>
    public IEnumerable<(string Name, string Path)> LooseFiles(string folder)
    {
        for (int i = 0; i < files.Length; i++)
            if (files[i] is { Archive: null, Name: { } name } && name.Length > folder.Length + 1 && name[folder.Length] == '/' && name.StartsWith(folder, StringComparison.OrdinalIgnoreCase))
                yield return (name[(folder.Length + 1)..], PathOf(i));
    }

    /// <summary>A file of <c>blocks/</c> without the byte order mark an editor may have begun it with; null when the pack has none of this name.</summary>
    /// <exception cref="InvalidDataException">The file on the disk is not the one of the list.</exception>
    public byte[] Block(string name)
    {
        for (int i = 0; i < files.Length; i++)
            if (files[i].Archive == null && files[i].Name == name && ServerPackRules.IsBlock(name))
                return Read(i, again: true) is var b && ServerPackRules.Mark(b) is > 0 and var mark ? b[mark..] : b;
        return null;
    }

    /// <summary>What is wrong with laying the pack over <paramref name="plain"/> (the player's files without it), or null.</summary>
    public string Fits(PackSet plain)
    {
        string has = Ms2.Ui.LobbyFeatures.LocaleOf(plain) switch { "KR" => "KMS", "NA" => "GMS2", var other => other };
        if (has != Region) return $"it is made for {Region} game data, this is {has} data";
        foreach (string archive in files.Where(f => f.Archive != null).Select(f => f.Archive).Distinct())
            if (!plain.HasArchive(archive)) Log($"{archive}: the game data has no such archive; the files for it are left out");
        return null;
    }

    /// <summary>The author's tool: gets each note about a change with the table it was for, all of them, in place of the line in the log.</summary>
    internal Action<string, RowChange, RowNote> Noted;

    /// <summary>What became of a change in a table.</summary>
    internal void Note(string table, RowChange change, RowNote note)
    {
        if (Noted != null) Noted(table, change, note);
        else if (note != RowNote.Overruled) Log($"{table}: {change}: {PackLayer.Words(note)}");
    }

    internal int MostLines = 200;
    int lines;

    /// <summary>One line about something of the pack that does not fit the player's files.</summary>
    public void Log(string line)
    {
        if (log == null) return;
        int n = Interlocked.Increment(ref lines);
        if (kept)
        {
            if (n == 1) log("some of it does not fit these game files and is left out");
        }
        else if (n <= MostLines) log(line);
        else if (n == MostLines + 1) log("more of these are not written");
    }

    /// <summary>One line about a reader the pack broke; it is written after any number of the others.</summary>
    internal void Failed(string what, string why) => log?.Invoke($"{what}{(kept ? "" : ": " + why)} (with the data pack \"{Name}\")");

    static bool Showable(string text) => !text.EnumerateRunes().Any(r => System.Text.Rune.GetUnicodeCategory(r) is UnicodeCategory.Control or UnicodeCategory.Format
        or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.Surrogate or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned);

    /// <summary>A text of the list as a message may show it.</summary>
    static string Shown(string text) => !Showable(text) ? "a name with characters that do not show" : text.Length > 80 ? text[..80] + "..." : text;

    static JsonElement Of(JsonElement v, string what, JsonValueKind kind) => v.ValueKind == kind ? v : throw new FormatException($"\"{what}\" is of another kind");

    static JsonElement Member(JsonElement of, string name, JsonValueKind kind) => !of.TryGetProperty(name, out var v) ? throw new FormatException($"\"{name}\" is missing")
        : kind == JsonValueKind.Undefined ? v : Of(v, name, kind);

    static string Text(JsonElement of, string name) => Member(of, name, JsonValueKind.String).GetString();

    static long Whole(JsonElement of, string name) => Member(of, name, JsonValueKind.Number).TryGetInt64(out long v) ? v : throw new FormatException($"\"{name}\" is no whole number");
}
