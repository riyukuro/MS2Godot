using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui.ServerBlocks;

namespace ServerData;

/// <summary>
/// An author's folder: <c>pack.json</c>, <c>rows/*.json</c> and new files laid out like the archives. It is checked with the client's own
/// rules, all the faults at once, and then opened the way a client opens the built pack, with every changed table read.
/// </summary>
sealed partial class AuthorFolder
{
    public const string Head = "pack.json", Rows = "rows", Server = "Server", Blocks = "blocks", LeftOut = "left-out.txt";

    /// <summary>One file of the pack: row changes (<see cref="Name"/> null), an entry of an archive, or a loose file (<see cref="Archive"/> null).</summary>
    sealed record Source(string Path, string Shown, string Archive, string Name, int Size, string Hash);

    readonly string folder;
    readonly ModelFiles models;
    JsonObject head;
    List<Source> files = [];
    readonly List<(string Path, string Rel)> serverOnly = [];
    readonly List<string> changes = [];         // where each row change of the pack stands, by its order
    readonly List<RowChange> rows = [];         // the changes themselves

    AuthorFolder(string folder, ModelFiles models) => (this.folder, this.models) = (Path.GetFullPath(folder), models);

    public static AuthorFolder Read(string folder, ModelFiles models, Report report)
    {
        if (!Directory.Exists(folder)) throw new ToolException($"{folder}: there is no such folder");
        var a = new AuthorFolder(folder, models);
        a.ReadHead(report);
        a.Gather(report);
        return a;
    }

    static readonly string[] fields = ["id", "name", "revision", "base", "needed"];

    void ReadHead(Report report)
    {
        string path = Path.Combine(folder, Head);
        if (!File.Exists(path)) throw new ToolException($"{Head} is missing in {folder}");
        if (FolderFiles.Fault(path, ServerPackRules.MaxList) is { } fault) throw new ToolException($"{Head}: {fault}");
        try
        {
            byte[] b = File.ReadAllBytes(path);
            head = JsonNode.Parse(b.AsSpan(ServerPackRules.Mark(b)), null, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject
                ?? throw new ToolException($"{Head}: it is no object");
            head.ToJsonString();
            foreach (string f in fields) if (head[f] == null) report.Error($"{Head}: \"{f}\" is missing");
            foreach (string f in head.Select(f => f.Key).ToList())
            {
                if (fields.Contains(f) || f == "assets") continue;
                report.Warning($"{Head}: \"{f}\" {(f == "requires" ? "is written by this tool, by what the pack has" : "is not known")}; it is left out");
                head.Remove(f);
            }
        }
        // two fields of one name are an ArgumentException, half a character is an InvalidOperationException
        catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException) { throw new ToolException($"{Head}: {e.Message}"); }
    }

    void Gather(Report report)
    {
        bool optional = head["needed"] is JsonValue v && v.TryGetValue(out bool needed) && !needed;
        var found = new List<(string Path, string Rel)>();
        var outside = new Dictionary<string, string>();
        string home = new DirectoryInfo(folder).ResolveLinkTarget(true)?.FullName ?? folder;
        foreach (var (path, real) in FolderFiles.Below(folder))
        {
            string rel = Path.GetRelativePath(folder, path).Replace('\\', '/');
            if (rel.Split('/').Any(p => p.StartsWith('.')) || rel is Head or LeftOut) continue;
            if (real != null && !Within(real, home)) outside[rel] = real;
            if (Under(rel, Server) || Under(rel, Rows + "/" + Server)) serverOnly.Add((path, rel));
            else found.Add((path, rel));
        }

        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (path, rel) in found.OrderBy(f => f.Rel, StringComparer.Ordinal))
        {
            string archive = null, name = null;
            if (Under(rel, Rows))
            {
                if (!rel.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) { report.Warning($"{rel}: it is left out; {Rows}/ has .json files only"); continue; }
            }
            else if (Under(rel, Blocks)) name = rel;
            else if (Under(rel, "Sound")) name = "Sound" + rel[5..];
            else if (Under(rel, "Xml") || Under(rel, "Resource"))
            {
                var parts = rel.Split('/');
                int depth = Under(rel, "Xml") ? 1 : Under(rel, "Resource/Model") ? 3 : 2;
                if (parts.Length <= depth) { report.Warning($"{rel}: it is left out; it lies in no archive"); continue; }
                archive = string.Join('/', parts[..depth]);
                if (ServerPackRules.OwnSpelling(archive) is not { } own) { report.Error($"{rel}: a pack can not add to {archive}"); continue; }
                (archive, name) = (own, string.Join('/', parts[depth..]));
            }
            else { report.Warning($"{rel}: it is left out; a pack has {Head}, {Rows}/, Xml/, Resource/, Sound/ and {Blocks}/"); continue; }

            string fault = name == null ? null : ServerPackRules.PlaceFault(archive, name);
            if (fault == null && optional && (name == null || !ServerPackRules.MayBeOptional(archive, name))) fault = "it can only be in a pack that every player needs (\"needed\": true)";
            if (fault == null && name != null && !names.TryAdd(archive + ":" + name, rel)) fault = $"it has the same name as {names[archive + ":" + name]}";
            fault ??= FolderFiles.Fault(path, ServerPackRules.MaxFile);
            if (fault != null) { report.Error($"{rel}: {fault}"); continue; }

            byte[] b = File.ReadAllBytes(path);
            try
            {
                if (name != null)
                {
                    ServerPackRules.CheckContent(rel, b);
                    if (ServerPackRules.KindOf(rel) == ServerPackRules.Kind.Block) CheckBlock(name, b[ServerPackRules.Mark(b)..], report);
                    if (ServerPackRules.IsModel(rel)) ServerPackRules.CheckContent(rel, b, models.Spec);
                }
                else ReadRows(rel, b, report);
                files.Add(new(path, rel, archive, name, b.Length, Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant()));
            }
            catch (ServerPackException e) { report.Error(e.Message); }
        }
        Say(report, report.Warning, files.Select(f => f.Shown).Concat(serverOnly.Select(f => f.Rel)).Where(outside.ContainsKey)
            .Select(f => (f, $"it lies outside this folder, at {outside[f]}, and is taken from there", "lie outside this folder, behind a link, and are taken from there")).ToList());
    }

    /// <summary>Reads a panel or the words the way the client does when the server shows them.</summary>
    static void CheckBlock(string name, byte[] b, Report report)
    {
        foreach (string fault in ServerBlockPack.Faults(ServerBlockTable.Client, name, b)) report.Error($"{name}: {fault}");
    }

    void ReadRows(string rel, byte[] b, Report report)
    {
        var own = new List<RowChange>();
        RowChange.Parse(rel, b, own, odd => report.Warning(odd));
        for (int i = 0; i < own.Count; i++) changes.Add($"{rel}: change {i + 1}");
        rows.AddRange(own);
    }

    static bool Under(string rel, string folder) => rel.Length > folder.Length && rel[folder.Length] == '/' && rel.StartsWith(folder, StringComparison.OrdinalIgnoreCase);

    /// <summary>Checks the folder against the game's data: each file, each model id and each row change.</summary>
    /// <param name="then">What is done with the opened pack when nothing is wrong.</param>
    public void Check(PackSet plain, Report report, Action<ServerPack> then = null)
    {
        if (then == null && serverOnly.Count > 0) report.Note($"{Report.Count(serverOnly.Count, "file")} for the server only: not in the pack the players get");
        List<(string, string, string)> errors = [], warnings = [];
        files = files.Where(f => InPlace(f, plain, errors, warnings)).ToList();
        FindCopies(plain, errors);
        var refused = errors.Select(e => e.Item1).ToHashSet();
        warnings.RemoveAll(w => refused.Contains(w.Item1));
        foreach (var f in files) CheckMap(f, plain, warnings);
        Say(report, report.Warning, warnings);
        Say(report, report.Error, errors);
        Opened(report, line => report.Error(Placed(line)), pack =>
        {
            if (pack.Fits(plain) is { } fault) { fault = $"{Head}: \"base\": {fault}"; report.Error(then == null ? fault : fault + "; the data folder of a server's import is merged with --import"); return; }
            CheckAssets(pack, plain, report.Error, report);
            var tables = CheckRows(pack, plain, report.Error, report);
            report.Note($"{Report.Count(changes.Count, "row change")} in {Report.Count(tables.Count == 0 ? 0 : pack.Tables.Count, "table")}");
            if (then == null)
            {
                using var laid = new PackSet(plain.DataDir, pack);
                CheckNames(laid, report);
            }
            else if (report.Errors.Count == 0) then(pack);
        });
    }

    /// <summary>A client's line about a change for a table that is not there, with the change's place in the folder.</summary>
    string Placed(string line)
    {
        int i = line.EndsWith(PackLayer.NoTable, StringComparison.Ordinal) ? rows.FindIndex(r => line.StartsWith(r + ": ", StringComparison.Ordinal)) : -1;
        return i < 0 ? line : $"{changes[i]}: {line}";
    }

    /// <summary>Opens the folder the way a client opens the built pack.</summary>
    void Opened(Report report, Action<string> log, Action<ServerPack> use)
    {
        string stage = Directory.CreateTempSubdirectory("ms2-server-data-").FullName;
        try
        {
            Write(stage, link: true);
            ServerPack pack;
            try { pack = ServerPack.Open(stage, log, () => models.Path); }
            catch (ServerPackException e)
            {
                report.Error(e.Message.StartsWith(ServerPack.ListName, StringComparison.Ordinal) ? Head + e.Message[ServerPack.ListName.Length..] : e.Message);
                return;
            }
            pack.MostLines = int.MaxValue;
            use(pack);
        }
        finally { Directory.Delete(stage, true); }
    }

    /// <summary>A file against the names the game has; false when it can not be in the pack.</summary>
    static bool InPlace(Source f, PackSet plain, List<(string, string, string)> errors, List<(string, string, string)> warnings)
    {
        const string may = "; give away a changed copy only if you may", names = "have a name that the game uses";
        if (f.Name == null) return true;
        if (f.Archive == null)
        {
            if (PackSet.ResolveFile(plain.DataDir, f.Name) != null) warnings.Add((f.Shown, "the game has a file of this name" + may, names + may));
            return true;
        }
        if (!plain.HasArchive(f.Archive)) { errors.Add((f.Shown, "the game data has no archive " + f.Archive, "lie in an archive the game data does not have")); return false; }
        if (plain.Exists(f.Archive, f.Name))
        {
            if (ServerPackRules.IsTable(f.Name))
            {
                const string rows = "; change it by rows (\"compare\" writes them from two game folders)";
                errors.Add((f.Shown, "the game has this file" + rows, "are files the game has" + rows));
                return false;
            }
            warnings.Add((f.Shown, "it takes the place of a file of the game" + may, "take the place of files of the game" + may));
        }
        else if (plain.FindByFileName(f.Archive, Path.GetFileName(f.Name)) is { } other)
            warnings.Add((f.Shown, $"the game has a file of this name, {other}{may}", names + may));
        return true;
    }

    /// <summary>What a map needs to be played in. All of the game's maps have it, and a client says nothing when it is missing.</summary>
    void CheckMap(Source f, PackSet plain, List<(string, string, string)> warnings)
    {
        const string bounds = "MS2Bounding", start = "SpawnPointPC", folder = "xblock/", end = ".xblock";
        if (f.Archive != XBlock.Archive || !f.Name.StartsWith(folder, StringComparison.OrdinalIgnoreCase) || !f.Name.EndsWith(end, StringComparison.OrdinalIgnoreCase)) return;
        var models = XBlock.Parse(File.ReadAllBytes(f.Path)).Entities.Select(e => e.ModelName).ToList();
        if (models.Count(m => m == bounds) < 2) Say($"needs two {bounds} objects, a low corner and a high one: without them nobody can take a step", $"need two {bounds} objects each");
        if (!models.Any(m => m?.StartsWith(start, StringComparison.Ordinal) == true)) Say($"has no {start}: there is no place where a player arrives", $"have no {start}");
        string sky = $"mapxblock/{f.Name[folder.Length..^end.Length]}.xml";
        if (!files.Any(o => o.Archive == "Xml" && o.Name.Equals(sky, StringComparison.OrdinalIgnoreCase)) && !(plain.HasArchive("Xml") && plain.Exists("Xml", sky)))
            Say($"has no Xml/{sky}: its sky is black", "have no file in Xml/mapxblock/: their sky is black");
        void Say(string one, string many) => warnings.Add((f.Shown, "the map " + one, many));
    }

    /// <summary>Refuses each file whose content is that of a file of the game, under whatever name. The archives' lists give the sizes, so only
    /// entries as large as a file of the pack are read.</summary>
    void FindCopies(PackSet plain, List<(string, string, string)> errors)
    {
        var sizes = files.Where(f => f.Name != null).ToLookup(f => (long)f.Size);
        if (sizes.Count == 0) return;
        var alike = PackIndex.Archives(plain.DataDir).AsParallel().SelectMany(a => plain.List(a).Where(e => sizes.Contains(plain.SizeOf(a, e))).Select(e => (Archive: a, Entry: e))).ToList();
        var copies = new System.Collections.Concurrent.ConcurrentDictionary<Source, string>();
        void Compare(string place, byte[] b)
        {
            string hash = Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
            foreach (var f in sizes[b.Length])
                if (f.Hash == hash) copies.AddOrUpdate(f, place, (_, first) => string.CompareOrdinal(place, first) < 0 ? place : first);
        }
        Parallel.ForEach(alike, a =>
        {
            byte[] b;
            try { b = plain.Read(a.Archive, a.Entry); }
            catch (InvalidDataException) { return; }            // a damaged entry of the author's own game folder is a copy of nothing
            Compare(a.Archive + "/" + a.Entry, b);
        });
        if (PackSet.ResolveDirectory(plain.DataDir, "Sound") is { } sounds)
            foreach (string s in Directory.EnumerateFiles(sounds))
                if (Path.GetExtension(s).ToLowerInvariant() is ".fsb" or ".fev" && sizes.Contains(new FileInfo(s).Length)) Compare("Sound/" + Path.GetFileName(s), File.ReadAllBytes(s));
        foreach (var f in files) if (copies.TryGetValue(f, out var place)) errors.Add((f.Shown, $"it is the game's own {place}; the players have it, so name that one", "are the game's own; the players have them, so name those"));
    }

    /// <param name="bad">Takes what keeps a pack from being built.</param>
    static void CheckAssets(ServerPack pack, PackSet plain, Action<string> bad, Report report)
    {
        if (pack.Assets.Count == 0) return;
        var game = plain.HasArchive(AssetIndex.Archive) ? AssetIndex.For(plain) : null;
        var own = pack.Files.Where(f => f.Archive != null).Select(f => f.Archive + ":" + f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var a in pack.Assets)
        {
            if (game?.RelPath(a.Id.ToString("D")) is { } path) bad($"{Head}: the game has the model id {a.Id} already, for {path}");
            if (!own.Contains(a.Archive + ":" + a.Entry) && !(plain.HasArchive(a.Archive) && plain.Exists(a.Archive, a.Entry))) bad($"{Head}: model id {a.Id}: there is no {a.Archive}/{a.Entry}");
            // a server's import does not read the catalog: it knows a model by this number, which the game's own ids begin with
            string begins = PathHash($"{a.Archive["Resource".Length..]}/{a.Entry}".ToLowerInvariant());
            if (ServerPackRules.KindOf(a.Entry) == ServerPackRules.Kind.Model && !a.Id.ToString("D").StartsWith(begins, StringComparison.Ordinal))
                report.Warning($"{Head}: model id {a.Id}: a server finds the shape of {a.Archive}/{a.Entry} only under an id that begins with {begins}");
        }
    }

    /// <summary>Warns of names of files that are nowhere. Only a warning: the game's own tables have some too.</summary>
    void CheckNames(PackSet laid, Report report)
    {
        var names = new NamedFiles(laid);
        List<(string, string, string)> inRows = [], inFiles = [];
        void Find(List<(string, string, string)> missing, string where, IEnumerable<string> of, string part = "")
        {
            var some = of.Distinct().ToList();
            if (some.Count == 0) return;
            missing.Add((where, $"names {part}{(part.Length > 0 && some.Count > 1 ? "s" : "")}{(part.Length > 0 ? " " : "")}{string.Join(", ", some.Take(5))}{(some.Count > 5 ? ", ..." : "")}, which neither the game nor the pack has", "name files that neither the game nor the pack has"));
        }
        for (int i = 0; i < rows.Count; i++) Find(inRows, changes[i], names.Missing(rows[i]));
        foreach (var f in files.Where(f => f.Archive != null && ServerPackRules.KindOf(f.Name) == ServerPackRules.Kind.Xml))
        {
            byte[] b = File.ReadAllBytes(f.Path);
            if (f.Name.EndsWith(".xblock", StringComparison.OrdinalIgnoreCase)) Find(inFiles, f.Shown, names.MissingParts(b), "the map part");
            else Find(inFiles, f.Shown, names.Missing(b));
        }
        Say(report, report.Warning, inRows, "change");
        Say(report, report.Warning, inFiles);
    }

    static void Say(Report report, Action<string> put, List<(string, string, string)> files, string what = "file")
    {
        const string all = "\"check\" with --all has a line for each";
        if (!report.Files(put, files, what) && !report.Notes.Contains(all)) report.Note(all);
    }

    /// <summary>Lays the pack over the game's data as the client does, reads every changed table, and says what did not go as written.</summary>
    /// <returns>The number of tables each change was laid over, by its order.</returns>
    Dictionary<int, int> CheckRows(ServerPack pack, PackSet plain, Action<string> bad, Report report)
    {
        const string xml = "Xml";
        var tables = new Dictionary<int, int>();
        if (pack.Tables.Count == 0) return tables;
        if (!plain.HasArchive(xml)) { report.Error("the game data has no archive Xml"); return tables; }
        var notes = new SortedDictionary<int, (RowChange Change, List<(string Table, RowNote Note)> Of)>();
        pack.Noted = (table, change, note) =>
        {
            lock (notes)
            {
                if (!notes.TryGetValue(change.Order, out var n)) notes[change.Order] = n = (change, []);
                if (!n.Of.Contains((table, note))) n.Of.Add((table, note));
            }
        };
        using (var laid = new PackSet(plain.DataDir, pack))
        {
            var changed = laid.ChangedTables(xml);
            foreach (var c in changed.SelectMany(t => t.Changes)) tables[c.Order] = tables.GetValueOrDefault(c.Order) + 1;
            Parallel.ForEach(changed, t => laid.Read(xml, t.Entry));
        }
        foreach (var (order, (change, of)) in notes)
        {
            of.Sort((x, y) => string.CompareOrdinal(x.Table, y.Table));
            string at = $"{changes[order]}: {change}: ";
            foreach (var kind in of.GroupBy(n => n.Note))
            {
                var where = kind.Select(n => n.Table).ToList();
                string says = at + PackLayer.Words(kind.Key);
                if (change.Star >= 0) says += $" ({string.Join(", ", where.Take(8))}{(where.Count > 8 ? ", ..." : "")})";
                switch (kind.Key)
                {
                    case RowNote.Several:
                        bad(says + ": add a condition" + string.Concat(SeveralRows(change, plain.Read(xml, where[0])).Select(r => "\n    " + r)));
                        break;
                    case RowNote.Address: bad(says); break;
                    case RowNote.Overruled: report.Warning(says); break;
                    // a table of one language may lack a row that the others have
                    default: if (where.Count < tables.GetValueOrDefault(order)) report.Warning(says); else bad(says); break;
                }
            }
        }
        return tables;
    }

    /// <summary>FNV-1a of a model's path, as eight hex digits.</summary>
    internal static string PathHash(string path)
    {
        uint hash = 2166136261;
        foreach (char c in path) hash = (hash ^ c) * 16777619;
        return hash.ToString("x8");
    }

    /// <summary>The start tags of the first rows that a change's name fits where it must fit one.</summary>
    internal static IEnumerable<string> SeveralRows(RowChange c, byte[] table)
    {
        XElement root;
        using (var x = ServerPackRules.Reader(table)) root = XElement.Load(x);
        List<XElement> rows;
        if (c.Path != null) rows = Find(root, c.Path);
        else
        {
            rows = c.In == null ? [root] : Find(root, c.In);
            if (rows.Count == 1 && c.Same != null && Fitting(rows[0], c.Same).ToList() is { Count: > 1 } same) rows = same;
            else if (rows.Count == 1 && (c.Before ?? c.After) is { } beside) rows = Find(root, beside);
        }
        return rows.Take(5).Select(StartTag).Concat(rows.Count > 5 ? [$"... {rows.Count} rows"] : []);
    }

    static List<XElement> Find(XElement root, RowPath path)
    {
        List<XElement> at = [root];
        foreach (var step in path.Steps) at = at.SelectMany(e => Fitting(e, step)).ToList();
        return at;
    }

    static IEnumerable<XElement> Fitting(XElement parent, RowPath.Step step)
    {
        var fit = parent.Elements().Where(e => e.Name.LocalName == step.Element && step.Conditions.All(c => e.Attribute(c.Name)?.Value is var v && c.Test switch
        {
            RowPath.Test.Equal => v == c.Value,
            RowPath.Test.Has => v != null,
            _ => v == null,
        }));
        return step.Nth == 0 ? fit : fit.Skip(step.Nth - 1).Take(1);
    }

    static string StartTag(XElement e)
    {
        string tag = $"<{e.Name.LocalName}{string.Concat(e.Attributes().Select(a => $" {a.Name.LocalName}=\"{RowChange.Quoted(a.Value)}\""))}>";
        return tag.Length > 200 ? tag[..200] + "..." : tag;
    }

    /// <summary>Writes the pack for the players. The list comes last, so a build that stops leaves the earlier pack's list or none.</summary>
    public void Build(string output, Report report)
    {
        output = Path.GetFullPath(output);
        if (Within(output, folder) || Within(folder, output)) throw new ToolException("the built pack can not lie in the author's folder, or around it");
        if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any() && !File.Exists(Path.Combine(output, ServerPack.ListName)))
            throw new ToolException($"{output} has other things in it: name an empty folder or an earlier built pack");
        Write(output, link: false);
        var used = files.Select(f => f.Hash).ToHashSet();
        foreach (string old in Directory.GetFiles(Path.Combine(output, ServerPack.FilesFolder)))
            if (Path.GetFileName(old) is { Length: 64 } name && name.All(char.IsAsciiHexDigitLower) && !used.Contains(name)) File.Delete(old);
        report.Note($"{Report.Count(used.Count, "file")}, {files.DistinctBy(f => f.Hash).Sum(f => (long)f.Size)} bytes, in {output}");
    }

    static bool Within(string path, string folder) => Path.GetRelativePath(folder, path) is var rel && (rel == "." || !Path.IsPathRooted(rel) && rel != ".." && !rel.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal));

    /// <param name="link">Links to the author's files in place of copies, where the system has them.</param>
    void Write(string to, bool link)
    {
        string at = Path.Combine(to, ServerPack.FilesFolder);
        Directory.CreateDirectory(at);
        foreach (var f in files.DistinctBy(f => f.Hash))
        {
            string path = Path.Combine(at, f.Hash);
            if (link)
                try { File.CreateSymbolicLink(path, f.Path); continue; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { link = false; }
            File.Copy(f.Path, path, true);
        }
        string list = Path.Combine(to, ServerPack.ListName);
        using (var o = File.Create(list + ".new")) WriteList(o);
        File.Move(list + ".new", list, true);
    }

    /// <summary>The same folder is the same list on every system: no line ends of the system's own.</summary>
    static readonly JsonWriterOptions written = new()
    {
        Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
#if NET9_0_OR_GREATER
        NewLine = "\n",
#endif
    };

    void WriteList(Stream to)
    {
        using var w = new Utf8JsonWriter(to, written);
        w.WriteStartObject();
        w.WriteNumber("format", 1);
        if (files.Any(f => f.Archive == null && f.Name != null && ServerPackRules.KindOf(f.Name) == ServerPackRules.Kind.Block))
        {
            w.WriteStartArray("requires");
            w.WriteStringValue(ServerPack.Screen);
            w.WriteEndArray();
        }
        foreach (string f in fields) if (head[f] is { } value) { w.WritePropertyName(f); value.WriteTo(w); }
        w.WriteStartArray("files");
        foreach (var f in files)
        {
            w.WriteStartObject();
            if (f.Name == null) w.WriteBoolean("rows", true);
            else if (f.Archive == null) w.WriteString("path", f.Name);
            else { w.WriteString("archive", f.Archive); w.WriteString("entry", f.Name); }
            w.WriteNumber("size", f.Size);
            w.WriteString("sha256", f.Hash);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        if (head["assets"] is { } assets) { w.WritePropertyName("assets"); assets.WriteTo(w); }
        w.WriteEndObject();
    }
}
