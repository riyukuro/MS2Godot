using System.Text;
using System.Xml;
using Ms2.Formats.Pack;

namespace ServerData;

/// <summary>Shows an author what the game has: names of its files, and the rows of its tables, each with the name that a row change gives it.</summary>
static class TableRows
{
    const int MostRows = 20, MostNames = 60, Whole = 3, Cut = 300;

    /// <param name="table">An entry of the Xml archive, or a part of the names of several. Another archive's name stands before it, as in an author's folder.</param>
    /// <param name="find">A text in a value of the row; the rows with exactly that value go before all others. Null: the first rows.</param>
    public static void Show(PackSet packs, string table, string find, Report report)
    {
        string name = table.Replace('\\', '/').TrimStart('/');
        string archive = PackIndex.Archives(packs.DataDir).Where(a => ServerPackRules.ArchiveAllowed(a) && name.StartsWith(a + "/", StringComparison.OrdinalIgnoreCase)).MaxBy(a => a.Length);
        if (archive != null) name = name[(archive.Length + 1)..];
        else archive = "Xml";
        var tables = packs.List(archive).Where(e => e.Contains(name, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal).ToList();
        if (tables.Find(e => e.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } one) tables = [one];
        if (tables.Count == 0) throw new ToolException($"{table}: the game has no file with that in its name, in the archives a pack may add to");
        bool Rows(string entry) => Path.GetExtension(entry).ToLowerInvariant() is ".xml" or ".flat" or ".xblock";
        if (find == null && (tables.Count > 1 || !Rows(tables[0])))
        {
            foreach (string t in Some(tables, MostNames, "names", report)) report.Note(t);
            return;
        }
        tables.RemoveAll(t => !Rows(t));
        var exact = new List<(string Table, string Row, string Text)>();
        var part = new List<(string Table, string Row, string Text)>();
        foreach (string t in tables)
        {
            RowDiff.Node root;
            try { root = RowDiff.Load(packs.Read(archive, t)); }
            catch (Exception e) when (e is XmlException or DecoderFallbackException) { if (tables.Count == 1) throw new ToolException($"{t}: it is no whole XML file: {e.Message}"); continue; }
            if (root == null) continue;
            foreach (var (row, node) in RowDiff.Named(root, n => find == null || n.Values.Any(v => v.Value.Contains(find, StringComparison.OrdinalIgnoreCase))))
                (find == null || node.Values.Any(v => v.Value.Equals(find, StringComparison.OrdinalIgnoreCase)) ? exact : part).Add((t, row, RowDiff.Written(node)));
        }
        var rows = exact.Concat(part).ToList();
        if (rows.Count == 0) { report.Note(find == null ? $"{tables[0]} has no rows" : $"no row has \"{find}\" in a value"); return; }
        int shown = 0;
        foreach (var (t, row, text) in Some(rows, MostRows, "rows", report))
            report.Note($"{t}: {row}\n    {(report.All || shown++ < Whole || text.Length <= Cut ? text : text[..Cut] + " ... (--all shows it whole)")}");
    }

    static List<T> Some<T>(List<T> of, int most, string what, Report report)
    {
        if (report.All || of.Count <= most) return of;
        report.Warning($"{of.Count - most} more {what} are not shown; --all shows them");
        return of[..most];
    }
}
