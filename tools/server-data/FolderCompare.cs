using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ms2.Formats.Pack;

namespace ServerData;

/// <summary>Makes an author's folder from a game folder and a changed copy of it, and says what a pack can not carry.</summary>
static class FolderCompare
{
    const int LargestRowFile = 16 << 20;

    public static void Run(string game, string changed, string output, ModelFiles models, Report report)
    {
        output = Path.GetFullPath(output);
        if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any()) throw new ToolException($"{output} has things in it: name an empty folder");
        using var a = new PackSet(FolderFiles.Data(game));
        using var b = new PackSet(FolderFiles.Data(changed));
        var lost = new List<(string What, string Why)>();
        void Lost(string what, string why) { lock (lost) lost.Add((what, why)); }

        var had = PackIndex.Archives(game).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var has = PackIndex.Archives(changed).ToList();
        foreach (string archive in had.Except(has, StringComparer.OrdinalIgnoreCase)) Lost(archive, "the changed folder does not have this archive");
        var rows = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        int files = 0;
        foreach (string archive in has)
        {
            if (!had.Contains(archive)) { Lost(archive, "a new archive"); continue; }
            if (SameFiles(a.FilesOf(archive), b.FilesOf(archive))) continue;
            string own = ServerPackRules.OwnSpelling(archive);
            var old = a.List(archive).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var entries = b.List(archive).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            foreach (string gone in old.Except(entries, StringComparer.OrdinalIgnoreCase)) Lost($"{archive}/{gone}", "the changed folder does not have it; a pack takes no file away");
            var differ = entries.AsParallel().Where(e => !old.Contains(e) || a.SizeOf(archive, e) != b.SizeOf(archive, e) || !a.Read(archive, e).AsSpan().SequenceEqual(b.Read(archive, e))).ToList();
            if (differ.Count == 0) continue;
            if (own == null) { Lost(archive, archive == AuthorFolder.Server ? $"{differ.Count} of its entries differ; only the server reads it" : $"{differ.Count} of its entries differ; a pack can not change this archive"); continue; }
            Parallel.ForEach(differ, e =>
            {
                string shown = $"{archive}/{e}";
                byte[] now = b.Read(archive, e);
                if (old.Contains(e) && ServerPackRules.KindOf(e) == ServerPackRules.Kind.Xml && !e.EndsWith(".xblock", StringComparison.OrdinalIgnoreCase))
                {
                    if (own != "Xml") { Lost(shown, "a changed XML file outside the archive Xml"); return; }
                    var d = RowDiff.Of(e, a.Read(archive, e), now);
                    foreach (string what in d.Lost.Take(20)) Lost(shown, what);
                    if (d.Lost.Count > 20) Lost(shown, $"{d.Lost.Count - 20} more");
                    if (d.Changes.Count > 0) lock (rows) rows[e] = d.Changes;
                    return;
                }
                if (Whole(shown, own, e, now, Lost) && Write(output, own + "/" + e, now)) Interlocked.Increment(ref files);
            });
        }
        CompareLoose(game, changed, had.Concat(has), (rel, path) =>
        {
            string fault = ServerPackRules.PlaceFault(null, rel);
            if (fault != null) { Lost(rel, fault); return; }
            if (FolderFiles.Fault(path, ServerPackRules.MaxFile) is { } unread) { Lost(rel, unread); return; }
            byte[] now = File.ReadAllBytes(path);
            if (Whole(rel, null, rel, now, Lost) && Write(output, rel, now)) files++;
        }, Lost);

        bool all = report.Files(report.Warning, lost.Distinct().Order().Select(l => (l.What, "can not be in a pack: " + l.Why, "can not be in a pack: " + l.Why)));
        report.Note($"{Report.Count(rows.Sum(r => r.Value.Count), "row change")} in {Report.Count(rows.Count, "table")} and {Report.Count(files, "whole file")} differ");
        if (rows.Count == 0 && files == 0) { report.Note("nothing for a pack: no folder is written"); return; }
        WriteRows(output, rows);
        WriteHead(output, b);
        if (!all)
        {
            File.WriteAllLines(Path.Combine(output, AuthorFolder.LeftOut), lost.Distinct().Order().Select(l => $"{l.What}: {l.Why}"));
            report.Note($"{AuthorFolder.LeftOut} names all that can not be in a pack");
        }
        AuthorFolder.Read(output, models, report).Check(a, report);
        report.Note($"written to {output}; {AuthorFolder.Head} has the names to fill in");
    }

    /// <summary>Whether a new or changed file may be in a pack as a whole.</summary>
    static bool Whole(string shown, string archive, string name, byte[] b, Action<string, string> lost)
    {
        string fault = ServerPackRules.PlaceFault(archive, name) ?? (b.Length is < 1 or > ServerPackRules.MaxFile ? $"a file of {b.Length} bytes" : null);
        try { if (fault == null) ServerPackRules.CheckContent(name, b, null, archive + "/" + name); }
        catch (ServerPackException e) { fault = e.Message[(name.Length + 2)..]; }
        if (fault != null) lost(shown, fault);
        return fault == null;
    }

    static bool Write(string output, string rel, byte[] b)
    {
        string path = Path.Combine(output, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, b);
        return true;
    }

    /// <summary>The loose files that are new, changed or gone. Archives are compared by their entries, and folders whose name begins with ! or . are the user's.</summary>
    static void CompareLoose(string game, string changed, IEnumerable<string> archives, Action<string, string> differs, Action<string, string> lost)
    {
        var packed = archives.ToHashSet(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> Of(string root) => FolderFiles.Below(root)
            .Select(f => (f.Path, Rel: Path.GetRelativePath(root, f.Path).Replace('\\', '/')))
            .Where(f => !f.Rel.Split('/').Any(p => p[0] is '!' or '.') && Path.GetExtension(f.Rel).ToLowerInvariant() is not (".m2d" or ".m2h") && !packed.Any(p => f.Rel.StartsWith(p + ".", StringComparison.OrdinalIgnoreCase)))
            .GroupBy(f => f.Rel, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Path, StringComparer.OrdinalIgnoreCase);
        var a = Of(game);
        var b = Of(changed);
        foreach (var (rel, path) in b.OrderBy(f => f.Key, StringComparer.Ordinal))
            if (!a.TryGetValue(rel, out var old) || !SameFiles([old], [path])) differs(rel, path);
        foreach (string gone in a.Keys.Except(b.Keys, StringComparer.OrdinalIgnoreCase)) lost(gone, "the changed folder does not have it; a pack takes no file away");
    }

    static bool SameFiles(string[] a, string[] b) => a.Length == b.Length && a.Zip(b).All(f => SameFile(f.First, f.Second));

    static bool SameFile(string a, string b)
    {
        var (x, y) = (Real(a), Real(b));
        if (x.FullName == y.FullName) return true;
        if (!x.Exists || !y.Exists || x.Length != y.Length) return false;
        if (x.Length == 0) return true;         // a device and a pipe have that size too: they are not opened
        using var s = x.OpenRead();
        using var t = y.OpenRead();
        var (p, q) = (new byte[1 << 20], new byte[1 << 20]);
        while (true)
        {
            int n = s.ReadAtLeast(p, p.Length, false), m = t.ReadAtLeast(q, q.Length, false);
            if (n != m || !p.AsSpan(0, n).SequenceEqual(q.AsSpan(0, m))) return false;
            if (n < p.Length) return true;
        }
        static FileInfo Real(string f) => File.ResolveLinkTarget(f, true) as FileInfo ?? new FileInfo(f);
    }

    /// <summary>One change on a line, the tables of a folder in one file.</summary>
    static void WriteRows(string output, SortedDictionary<string, List<string>> rows)
    {
        string folder = Path.Combine(output, AuthorFolder.Rows);
        Directory.CreateDirectory(folder);
        foreach (var group in rows.GroupBy(r => string.Join('-', r.Key.Split('/')[..^1].Take(2)) is { Length: > 0 } name ? name.ToLowerInvariant() : "tables"))
        {
            var text = new StringBuilder();
            int n = 0;
            void Close()
            {
                n++;
                File.WriteAllText(Path.Combine(folder, n == 1 ? group.Key + ".json" : $"{group.Key}-{n}.json"), "{ \"changes\": [\n" + text + "\n] }\n");
                text.Clear();
            }
            foreach (string change in group.SelectMany(t => t.Value))
            {
                if (text.Length > 0 && text.Length + change.Length > LargestRowFile / 3) Close();       // a letter is three bytes at most
                text.Append(text.Length > 0 ? ",\n  " : "  ").Append(change);
            }
            Close();
        }
    }

    static void WriteHead(string output, PackSet data)
    {
        bool korean = Ms2.Ui.LobbyFeatures.LocaleOf(data) == "KR";
        string name = Path.GetFileName(output);
        string id = new(name.ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-').ToArray());
        var head = new JsonObject
        {
            ["id"] = id.Trim('-') is { Length: > 0 } s ? s : "pack", ["name"] = name, ["revision"] = 1,
            ["base"] = new JsonObject { ["region"] = korean ? "KMS" : "GMS2", ["version"] = korean ? 2525 : 12 },
            ["needed"] = true,
        };
        File.WriteAllText(Path.Combine(output, AuthorFolder.Head), head.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n");
    }
}
