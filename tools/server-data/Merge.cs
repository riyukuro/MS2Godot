using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Ms2.Formats.Pack;

namespace ServerData;

/// <summary>
/// <c>merge</c>: a copy of a game folder with the author's folder laid over it, for a server's import, whose own library for the archives
/// knows no packs. The row changes go through the client's code, so server and client read them alike.
/// </summary>
sealed partial class AuthorFolder
{
    const string Xml = "Xml", Pictures = "Resource/Image";

    /// <summary>What goes into the merged archives: the data of an entry by archive and name.</summary>
    sealed class Parts(PackSet plain)
    {
        public readonly SortedDictionary<string, SortedDictionary<string, Func<byte[]>>> Of = new(StringComparer.Ordinal);

        public void Put(string archive, string name, Func<byte[]> data)
        {
            if (!Of.TryGetValue(archive, out var of)) Of[archive] = of = new(StringComparer.OrdinalIgnoreCase);
            of[name] = data;
        }

        public bool Has(string archive, string name) => Of.TryGetValue(archive, out var of) && of.ContainsKey(name) || plain.Exists(archive, name);

        public byte[] Read(string archive, string name) => Of.TryGetValue(archive, out var of) && of.TryGetValue(name, out var data) ? data() : plain.Read(archive, name);

        public IEnumerable<string> Names(string archive) => Of.TryGetValue(archive, out var of) ? plain.List(archive).Concat(of.Keys) : plain.List(archive);
    }

    /// <param name="import">The folder is an import's own, with the older layout that has a file for each item, npc and map: what the pack
    /// has for the client's layout only is no fault there, and new items and maps are written as the files the import reads.</param>
    public void Merge(PackSet plain, string output, bool import, Report report)
    {
        output = Path.GetFullPath(output);
        string data = Path.GetFullPath(plain.DataDir);
        foreach (string other in (string[])[folder, data])
            if (Within(output, other) || Within(other, output)) throw new ToolException("the merged folder can not lie in the author's folder or the game folder, or around one");
        if (File.Exists(output) || Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any()) throw new ToolException($"{output} is there already: name a new folder");
        string part = output + ".part";
        if (Path.Exists(part)) throw new ToolException($"{part} is left from a merge that was broken off: delete it");
        foreach (string needed in (string[])[Xml, "Resource/Exported"])
            if (!plain.HasArchive(needed)) throw new ToolException($"{data} has no archive {needed}");

        if (!import) { Check(plain, report, pack => Write(pack, null)); return; }
        int players = files.RemoveAll(f => f.Name != null && f.Archive is null or Pictures);
        List<(string, string, string)> left = [];
        files = files.Where(f => InPlace(f, plain, left, [])).ToList();
        Say(report, report.Warning, left);
        if (players > 0) report.Note($"{Report.Count(players, "picture or sound", "pictures and sounds")} not merged: only the players need them");
        Opened(report, line => { if (!line.EndsWith(PackLayer.NoTable, StringComparison.Ordinal)) report.Warning(line); }, pack =>
        {
            CheckAssets(pack, plain, report.Warning, report);
            var tables = CheckRows(pack, plain, report.Warning, report);
            if (report.Errors.Count == 0) Write(pack, tables);
        });

        void Write(ServerPack pack, Dictionary<int, int> tables)
        {
            var parts = new Parts(plain);
            using var laid = new PackSet(plain.DataDir, pack);
            foreach (var (entry, _) in laid.ChangedTables(Xml))
                if (!laid.Read(Xml, entry).AsSpan().SequenceEqual(plain.Read(Xml, entry))) parts.Put(Xml, entry, () => laid.Read(Xml, entry));
            foreach (var f in files)
                if (f.Name != null && f.Archive is not (null or Pictures)) parts.Put(f.Archive, f.Name, () => File.ReadAllBytes(f.Path));
            if (tables != null) AddFiles(pack, tables, parts, report);
            AddServerOnly(plain, parts, report);
            if (report.Errors.Count > 0) return;
            WriteFolder(plain, parts, data, part, report);
            if (Directory.Exists(output)) Directory.Delete(output);         // empty, as seen above
            Directory.Move(part, output);
            report.Note(parts.Of.Count == 0 ? $"nothing of the pack is for this folder: {output} has links only" : $"merged in {output}");
        }
    }

    /// <summary>The new rows of tables that the import's folder does not have: items and maps as the files it has in their place.</summary>
    void AddFiles(ServerPack pack, Dictionary<int, int> tables, Parts parts, Report report)
    {
        var looks = Looks(pack);
        foreach (var (table, of) in pack.Tables.OrderBy(t => t.Key, StringComparer.Ordinal))       // the items before their looks
        {
            var missed = of.Where(c => !tables.ContainsKey(c.Order) && !looks.Values.Any(l => l.Used && l.Change == c)).ToList();
            bool items = table.StartsWith("itemdata/", StringComparison.OrdinalIgnoreCase), maps = table.Equals("table/fielddata.xml", StringComparison.OrdinalIgnoreCase);
            int files = 0;
            foreach (var c in missed.ToList())
            {
                if (!(items || maps) || c.What != RowChange.Change.Add || c.In != null) continue;
                using var x = ServerPackRules.Reader(c.Row);
                x.MoveToContent();
                if (x.Name != (items ? "item" : "fieldData") || !uint.TryParse(x.GetAttribute("id"), out uint id) || id > 99_999_999) continue;
                string name = id.ToString("d8");
                name = items ? $"item/{name[0]}/{name[1..3]}/{name}.xml" : $"map/{name}.xml";
                missed.Remove(c);
                if (parts.Has(Xml, name)) { report.Warning($"{changes[c.Order]}: {c}: there is a {name} already; it stays"); continue; }
                byte[] file = Encoding.UTF8.GetBytes($"<ms2>{(items ? WithLook(c, looks, parts, report) : x.ReadInnerXml())}</ms2>");
                parts.Put(Xml, name, () => file);
                files++;
            }
            if (files > 0) report.Note($"{table}: {Report.Count(files, "new row")} written as {(files == 1 ? "a file" : "files")} in {(items ? "item/" : "map/")}");
            if (missed.Count == 0) continue;
            if (table.StartsWith("skilldata/", StringComparison.OrdinalIgnoreCase))
                report.Note($"{table}: {Report.Count(missed.Count, "change")} not written here, the server's import takes them from the played client's merged folder"
                    + " (merge the pack into that one too)");
            else
                report.Warning($"{table}: {Report.Count(missed.Count, "change")} left out, the import's folder has no such table. The import takes some of it from the played client's folder;"
                    + $" a new row may need a file in {Server}/Xml/, laid out as in the import's folder");
        }
    }

    /// <summary>An <c>ItemModel</c> row of the pack, and whether an item was written with it.</summary>
    sealed class Look(RowChange change, XElement row) { public readonly RowChange Change = change; public readonly XElement Row = row; public bool Used; }

    static Dictionary<int, Look> Looks(ServerPack pack)
    {
        var looks = new Dictionary<int, Look>();
        foreach (var c in pack.Tables.Where(t => t.Key.StartsWith("itemmodel/", StringComparison.OrdinalIgnoreCase)).SelectMany(t => t.Value).Where(c => c.What == RowChange.Change.Add && c.In == null))
        {
            var row = Root(c.Row);
            if (row.Name == "ItemModel" && int.TryParse((string)row.Attribute("id"), out int id)) looks[id] = new(c, row);
        }
        return looks;
    }

    static XElement Root(byte[] xml) { using var x = ServerPackRules.Reader(xml); return XElement.Load(x); }

    /// <summary>What is in an item's row, with the slots and colours that the client's layout has in the row of its look and the import's in
    /// the item's file: without a slot the server lets no one put the item on.</summary>
    string WithLook(RowChange c, Dictionary<int, Look> looks, Parts parts, Report report)
    {
        var item = Root(c.Row);
        var of = item.Elements("environment").ToList();
        foreach (var e in of.Count > 0 ? of : [item])
        {
            if (e.Element("slots") != null || !int.TryParse((string)e.Element("tool")?.Attribute("itemPreset"), out int id) || id <= 0) continue;
            XElement look = null;
            if (looks.TryGetValue(id, out var own)) { look = own.Row; own.Used = true; }
            string name = id.ToString("d8");
            // a look of the game: an item that wears it has it in its file, as the import reads it
            foreach (string at in (string[])["item", "itempreset"])
                if (look == null && $"{at}/{name[0]}/{name[1..3]}/{name}.xml" is var file && parts.Has(Xml, file))
                    look = Root(parts.Read(Xml, file)).DescendantsAndSelf().FirstOrDefault(n => n.Element("slots") != null);
            if (look == null) { report.Warning($"{changes[c.Order]}: {c}: neither the pack nor the import's folder has the look {id}, so the server lets no one put the item on"); continue; }
            foreach (string part in (string[])["slots", "customize"])
                if (e.Element(part) == null && look.Element(part) is { } has) e.Add(has);
            // the import reads one colour, where the newer rows may name several
            if (e.Element("customize")?.Attribute("defaultColorIndex") is { } colour) colour.Value = colour.Value.Split(',')[0].Trim();
        }
        return string.Concat(item.Nodes().Select(n => n.ToString(SaveOptions.DisableFormatting)));
    }

    /// <summary><c>Server/</c> and <c>rows/server/</c>: for the archive that only a server has, and in their <c>Xml/</c> for the tables of the
    /// folder that has it.</summary>
    void AddServerOnly(PackSet plain, Parts parts, Report report)
    {
        if (serverOnly.Count == 0) return;
        if (!plain.HasArchive(Server)) { report.Note($"{Report.Count(serverOnly.Count, "file")} for the server only left out: the game folder has no archive {Server}"); return; }
        var rows = new Dictionary<string, (List<RowChange> Changes, List<string> Places)>();
        foreach (var (path, rel) in serverOnly.OrderBy(f => f.Rel, StringComparer.Ordinal))
        {
            bool isRows = !Under(rel, Server);
            string name = rel[((isRows ? Rows.Length + 1 : 0) + Server.Length + 1)..], archive = Under(name, Xml) ? Xml : Server;
            if (FolderFiles.Fault(path, ServerPackRules.MaxFile) is { } fault) { report.Error($"{rel}: {fault}"); continue; }
            byte[] b = File.ReadAllBytes(path);
            try
            {
                if (isRows)
                {
                    if (!rel.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) { report.Warning($"{rel}: it is left out; {Rows}/ has .json files only"); continue; }
                    if (!rows.TryGetValue(archive, out var of)) rows[archive] = of = ([], []);
                    RowChange.Parse(rel, b, of.Changes, report.Warning);
                    for (int i = 1, first = of.Places.Count; first + i <= of.Changes.Count; i++) of.Places.Add($"{rel}: change {i}");
                    continue;
                }
                if (archive == Xml) name = name[(Xml.Length + 1)..];
                if (name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) using (var x = ServerPackRules.Reader(b)) while (x.Read()) { }
                parts.Put(archive, name, () => File.ReadAllBytes(path));
            }
            catch (ServerPackException e) { report.Error(e.Message); }
            catch (Exception e) when (e is XmlException or DecoderFallbackException) { report.Error($"{rel}: {e.Message}"); }
        }
        report.Note($"{Report.Count(serverOnly.Count, "file")} for the server only merged too");
        // the files first: a row may be for one of them
        foreach (var (archive, (list, places)) in rows) Apply(archive, list, places, parts, report);
    }

    static void Apply(string archive, List<RowChange> changes, List<string> places, Parts parts, Report report)
    {
        var tables = new SortedDictionary<string, List<RowChange>>(StringComparer.OrdinalIgnoreCase);
        // as the client has it: those with a * first
        foreach (var c in changes.OrderBy(c => c.Star < 0).ThenBy(c => c.Order))
        {
            string before = c.Star < 0 ? null : c.File[..c.Star], after = c.File[(c.Star + 1)..];
            var of = before == null ? (parts.Has(archive, c.File) ? [c.File] : []) : parts.Names(archive).Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(n => n.StartsWith(before, StringComparison.OrdinalIgnoreCase) && n.IndexOf('/', before.Length) is var end and > 0 && n[end..].Equals(after, StringComparison.OrdinalIgnoreCase)).ToList();
            if (of.Count == 0) report.Error($"{places[c.Order]}: {archive} has no table {c.File}");
            foreach (string table in of)
            {
                if (!tables.TryGetValue(table, out var list)) tables[table] = list = [];
                list.Add(c);
            }
        }
        var notes = new List<(RowChange Change, RowNote Note, string Table)>();
        var missed = new Dictionary<int, int>();
        foreach (var (table, list) in tables)
        {
            byte[] now = RowTable.Apply(parts.Read(archive, table), list, (c, note) => notes.Add((c, note, table)), out string fault);
            if (fault != null) report.Error($"{archive}/{table}: {fault}");
            else parts.Put(archive, table, () => now);
        }
        foreach (var n in notes.Where(n => n.Note is RowNote.NoRow or RowNote.NoParent)) missed[n.Change.Order] = missed.GetValueOrDefault(n.Change.Order) + 1;
        foreach (var (c, note, table) in notes.OrderBy(n => n.Change.Order))
        {
            // as for the players' rows: a table of one language may lack a row that the others have
            bool bad = note switch { RowNote.Several or RowNote.Address => true, RowNote.NoRow or RowNote.NoParent => missed[c.Order] == tables.Values.Count(l => l.Contains(c)), _ => false };
            string line = $"{places[c.Order]}: {c}: {PackLayer.Words(note)} ({archive}/{table})";
            if (bad) report.Error(line); else report.Warning(line);
        }
    }

    void WriteFolder(PackSet plain, Parts parts, string data, string part, Report report)
    {
        var archives = parts.Of.Select(p => (Archive: p.Key, Files: plain.FilesOf(p.Key))).ToList();
        foreach (var (archive, old) in archives)
            if (old.Length != 2 || PackIndex.IsSplit(old[1])) throw new ToolException($"{archive} is an archive in several parts, which the tool can not write");
        var paths = System.OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var changed = archives.SelectMany(a => a.Files).Select(Path.GetFullPath).ToHashSet(paths);
        var around = new HashSet<string>(paths);
        foreach (string file in changed)
            for (string at = Path.GetDirectoryName(file); at != null && around.Add(at);) at = Path.GetDirectoryName(at);

        Directory.CreateDirectory(Path.GetDirectoryName(part));
        bool whole = false;
        try
        {
            Link(data, part);
            foreach (var (archive, old) in archives)
            {
                string To(string file) => Path.Combine(part, Path.GetRelativePath(data, Path.GetFullPath(file)));
                var named = Named(plain, archive, parts.Of[archive]);
                int replaced = named.Keys.Count(n => plain.Exists(archive, n));
                ArchiveCopy.Write(old[0], old[1], To(old[0]), To(old[1]), named);
                report.Note($"{archive}: {Report.Count(replaced, "entry", "entries")} changed, {named.Count - replaced} new");
            }
            using (var merged = new PackSet(part))
                foreach (var (archive, old) in archives)
                {
                    int count = plain.List(archive).Count() + parts.Of[archive].Keys.Count(n => !plain.Exists(archive, n));
                    if (merged.List(archive).Count() != count) throw new ToolException($"{archive}: the merged archive does not read back whole");
                    foreach (var (name, read) in parts.Of[archive])
                        if (!merged.Read(archive, name).AsSpan().SequenceEqual(read())) throw new ToolException($"{archive}: {name} does not read back from the merged archive");
                }
            whole = true;
        }
        finally { if (!whole && Directory.Exists(part)) Directory.Delete(part, true); }

        void Link(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (string e in Directory.EnumerateFileSystemEntries(from))
            {
                string at = Path.Combine(to, Path.GetFileName(e));
                if (changed.Contains(e)) continue;
                if (around.Contains(e)) { Link(e, at); continue; }
                try { if (Directory.Exists(e)) Directory.CreateSymbolicLink(at, e); else File.CreateSymbolicLink(at, e); }
                catch (Exception x) when (System.OperatingSystem.IsWindows() && x is IOException or UnauthorizedAccessException)
                {
                    throw new ToolException($"no link to {e} ({x.Message}). Windows lets you make links in its developer mode, or as an administrator");
                }
            }
        }
    }

    /// <summary>The new names as the archive writes them: its folders in their own spelling, the rest in small letters, which the import looks for.
    /// The server's archive keeps capital letters.</summary>
    static Dictionary<string, Func<byte[]>> Named(PackSet plain, string archive, SortedDictionary<string, Func<byte[]>> files)
    {
        var folders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string name in plain.List(archive))
            for (int end = name.LastIndexOf('/'); end > 0 && folders.TryAdd(name[..end], name[..end]);) end = name.LastIndexOf('/', end - 1);
        var named = new Dictionary<string, Func<byte[]>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, data) in files)
        {
            int end = name.LastIndexOf('/');
            while (end > 0 && !folders.ContainsKey(name[..end])) end = name.LastIndexOf('/', end - 1);
            string rest = end > 0 ? name[end..] : name;
            named[(end > 0 ? folders[name[..end]] : "") + (archive == Server ? rest : rest.ToLowerInvariant())] = data;
        }
        return named;
    }
}
