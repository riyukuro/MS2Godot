namespace ServerData;

/// <summary>What the tool has to tell the author. An error keeps a pack from being built; the rest is for them to look at.</summary>
sealed class Report
{
    public readonly List<string> Errors = [], Warnings = [], Notes = [];

    public void Error(string line) => Put(Errors, line);
    public void Warning(string line) => Put(Warnings, line);
    public void Note(string line) => Put(Notes, line);

    /// <summary>A line for each file, always.</summary>
    public bool All;

    /// <summary>The author's folder, for the lines of its files; null for none.</summary>
    public string Folder;

    /// <summary>A line for each file, or one for many of a folder with the same fault.</summary>
    /// <param name="files">A file, what is said of it alone, and what is said of many like it.</param>
    /// <param name="what">What the many are, if not files.</param>
    /// <returns>Whether each has its line.</returns>
    public bool Files(Action<string> put, IEnumerable<(string File, string One, string Many)> files, string what = "file")
    {
        bool each = true;
        foreach (var group in files.GroupBy(f => (Folder: string.Join('/', f.File.Split('/')[..^1].Take(2)), f.Many)))
        {
            var same = group.ToList();
            if (All || same.Count <= 5) { foreach (var f in same) put($"{f.File}: {f.One}"); continue; }
            each = false;
            put($"{(group.Key.Folder.Length > 0 ? group.Key.Folder : "the folder itself")}: {Count(same.Count, what)} {group.Key.Many} ({same[0].File} and others)");
        }
        return each;
    }

    static void Put(List<string> to, string line) { lock (to) to.Add(line); }

    public void Write(TextWriter to)
    {
        var lines = new Lines(Folder);
        foreach (string line in Notes) to.WriteLine(Plain(line));
        foreach (string line in Warnings) to.WriteLine("warning: " + Plain(lines.Put(line)));
        foreach (string line in Errors) to.WriteLine("error: " + Plain(lines.Put(line)));
        to.WriteLine($"{Count(Errors.Count, "error")}, {Count(Warnings.Count, "warning")}");
    }

    /// <summary>Without the control characters, which can steer a terminal: names of files and words of tables are put as they are.</summary>
    static string Plain(string line) => line.Any(Steers) ? string.Concat(line.Select(c => Steers(c) ? '?' : c)) : line;
    static bool Steers(char c) => char.IsControl(c) && c is not ('\n' or '\t' or '\r');

    public static string Count(int n, string what, string many = null) => n == 1 ? "1 " + what : $"{n} {many ?? what + "s"}";
}
