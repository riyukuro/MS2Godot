using System.Globalization;
using System.Text;

namespace Ms2.Ui.DebugInfo;

/// <summary>
/// What the debug-info command copies for a bug report: the values the host reads from the running game, as plain data.
/// A null or empty text shows as "unknown"; a null <see cref="Host"/> is an offline game.
/// </summary>
public sealed class DebugInfoReport
{
    // build
    /// <summary>The commit the game was built from, as the build embedded it (see <see cref="SplitBuildVersion"/>).</summary>
    public string Commit;
    /// <summary>The tree the game was built from had changes that were not committed.</summary>
    public bool Dirty;
    public string Engine, Os, Renderer;
    public int WindowWidth, WindowHeight;

    // data
    /// <summary>The client data set: "KMS restore", "KMS" or "GMS2" (<see cref="DataSetName"/>).</summary>
    public string DataSet;
    /// <summary>The patch package's version, null when the data holds none.</summary>
    public string PatchVersion;

    // server
    /// <summary>The protocol profile of the game connection: "KMS" or "GMS2"; null offline.</summary>
    public string Profile;
    /// <summary>The login address as the player typed it in the launcher's entry (or gave on the command line); null offline.</summary>
    public string Host;

    // field
    public int MapId;
    public string MapName;
    public int Channel;
    /// <summary>The own character's position in the game's axes, and its facing (the Z rotation) in degrees.</summary>
    public float X, Y, Z, FacingDeg;
    /// <summary>The field camera: yaw and pitch in degrees, and its distance to the character.</summary>
    public float CameraYawDeg, CameraPitchDeg, CameraDistance;
    public float Fps;
    /// <summary>False outside a field (a menu or the login): the field lines then say so.</summary>
    public bool InField;

    /// <summary>The game log's last lines, oldest first, as the log file has them (<see cref="DebugInfoText"/> filters them).</summary>
    public IReadOnlyList<string> Log = Array.Empty<string>();
}

/// <summary>Builds the plain-text block of <see cref="DebugInfoReport"/> and filters the log lines that go with it.</summary>
public static class DebugInfoText
{
    /// <summary>The log lines kept, the newest ones that pass the filter.</summary>
    public const int MaxLogLines = 30;
    /// <summary>A log line longer than this is cut (a stack trace or a packet dump on one line).</summary>
    public const int MaxLineLength = 300;

    /// <summary>The data folder's marker the patch package's tool leaves: its first line is the package version.</summary>
    public const string PatchMarkerFile = "ms2patch.version";

    /// <summary>The data set of a data folder: the locale the data is written for (KR: the KMS client, NA: GMS2), and for KR whether a patch package was applied.</summary>
    public static string DataSetName(string locale, bool patched) =>
        string.Equals(locale, "NA", StringComparison.OrdinalIgnoreCase) ? "GMS2"
        : string.Equals(locale, "KR", StringComparison.OrdinalIgnoreCase) ? (patched ? "KMS restore" : "KMS")
        : string.IsNullOrEmpty(locale) ? "" : locale;

    /// <summary>
    /// The build's informational version "1.0.0+abc123-dirty" (the SDK appends "+" and the source revision; the build writes
    /// "-dirty" after the sha when the tree had changes): the sha and the dirty flag. Both empty/false when none was embedded.
    /// </summary>
    public static (string Commit, bool Dirty) SplitBuildVersion(string informational)
    {
        if (string.IsNullOrEmpty(informational)) return ("", false);
        int plus = informational.IndexOf('+');
        string rev = plus >= 0 ? informational[(plus + 1)..] : "";
        const string dirty = "-dirty";
        bool isDirty = rev.EndsWith(dirty, StringComparison.Ordinal);
        if (isDirty) rev = rev[..^dirty.Length];
        return (rev, isDirty);
    }

    /// <summary>The text block, one "key: value" per line, then the log's last lines.</summary>
    /// <param name="secrets">Values (the account name) that must not appear in the log lines: a line holding one is dropped.</param>
    public static string Build(DebugInfoReport r, IEnumerable<string> secrets = null)
    {
        var sb = new StringBuilder(2048);
        string commit = string.IsNullOrEmpty(r.Commit) ? "unknown" : r.Commit + (r.Dirty ? " (modified)" : "");
        Line(sb, "build", commit);
        Line(sb, "godot", r.Engine);
        Line(sb, "os", r.Os);
        Line(sb, "renderer", r.Renderer);
        Line(sb, "window", r.WindowWidth > 0 ? $"{r.WindowWidth}x{r.WindowHeight}" : "");
        Line(sb, "data", r.DataSet);
        Line(sb, "patch", string.IsNullOrEmpty(r.PatchVersion) ? "none" : r.PatchVersion);
        Line(sb, "protocol", string.IsNullOrEmpty(r.Profile) ? "offline" : r.Profile);
        Line(sb, "host", string.IsNullOrEmpty(r.Host) ? "none" : r.Host);
        if (r.InField)
        {
            Line(sb, "map", string.IsNullOrEmpty(r.MapName) ? Num(r.MapId) : $"{r.MapId} {r.MapName}");
            Line(sb, "channel", Num(r.Channel));
            Line(sb, "position", $"{F(r.X)}, {F(r.Y)}, {F(r.Z)}");
            Line(sb, "facing", F(r.FacingDeg));
            Line(sb, "camera", $"yaw {F(r.CameraYawDeg)} pitch {F(r.CameraPitchDeg)} distance {F(r.CameraDistance)}");
        }
        else
        {
            Line(sb, "map", "not in a field");
        }
        Line(sb, "fps", F(r.Fps));
        sb.Append("log:\n");
        foreach (var l in FilterLog(r.Log, secrets)) sb.Append(l).Append('\n');
        return sb.ToString();
    }

    static void Line(StringBuilder sb, string key, string value) =>
        sb.Append(key).Append(": ").Append(string.IsNullOrWhiteSpace(value) ? "unknown" : OneLine(value)).Append('\n');

    static string OneLine(string s) => s.Replace('\r', ' ').Replace('\n', ' ');
    static string Num(int v) => v.ToString(CultureInfo.InvariantCulture);
    static string F(float v) => v.ToString("0.0", CultureInfo.InvariantCulture);

    /// <summary>
    /// The newest <see cref="MaxLogLines"/> lines that are safe to paste, oldest first: a line that carries a credential
    /// (password, token, ticket, session key, an account name or one of <paramref name="secrets"/>, or a long hex key) is
    /// dropped, an absolute path is cut to its last name, a line over <see cref="MaxLineLength"/> is cut.
    /// </summary>
    public static List<string> FilterLog(IEnumerable<string> lines, IEnumerable<string> secrets = null, int max = MaxLogLines)
    {
        var known = secrets?.Where(s => !string.IsNullOrWhiteSpace(s)).ToArray() ?? Array.Empty<string>();
        var kept = new List<string>();
        if (lines == null) return kept;
        // an engine message can hold several lines: each is one line of the log file
        var all = new List<string>();
        foreach (var l in lines) if (l != null) all.AddRange(l.Split('\n'));
        for (int i = all.Count - 1; i >= 0 && kept.Count < max; i--)
        {
            string line = all[i].TrimEnd('\r', '\n', ' ');
            if (string.IsNullOrWhiteSpace(line) || CarriesCredential(line, known)) continue;
            line = Paths.Replace(line, m => "<path>/" + LastName(m.Value));
            line = line.Replace('\r', ' ').Replace('\n', ' ');
            if (line.Length > MaxLineLength) line = line[..MaxLineLength] + "...";
            kept.Add(line);
        }
        kept.Reverse();
        return kept;
    }

    static readonly System.Text.RegularExpressions.Regex Credential = new(
        @"pass\s*word|passwd|\bpwd\b|token|ticket|secret|credential|authoriz|\baccount|\blogin\s*(id|name)|\buser\s*(id|name)\b|session\s*(key|id)|sessionkey|api[-_ ]?key|\bcookie|[0-9a-f]{32,}",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    const int ShortSecret = 4;

    static bool CarriesCredential(string line, string[] known)
    {
        if (Credential.IsMatch(line)) return true;
        foreach (var k in known)
        {
            // a short secret ("ab") would match inside ordinary words, so it must stand alone
            if (k.Length < ShortSecret
                ? System.Text.RegularExpressions.Regex.IsMatch(line, @"(?<![\w])" + System.Text.RegularExpressions.Regex.Escape(k) + @"(?![\w])", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)
                : line.Contains(k, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    // A folder name of an absolute path: it may hold spaces ("John Smith", "Program Files (x86)") but neither starts nor ends
    // with one, so "copy /a/b.txt to /c/d.txt" stays two paths. The file URI form also lets a drive's ":" through.
    const string NameEdge = @"[^\s\\/""'<>|*?:]", NameInner = @"[^\\/\r\n""'<>|*?:]";
    const string Dir = NameEdge + "(?:" + NameInner + "*" + NameEdge + ")?" + @"[\\/]";
    const string UriDir = @"[^\s\\/""'<>|*?](?:[^\\/\r\n""'<>|*?]*[^\s\\/""'<>|*?])?[\\/]";
    const string Leaf = @"[^\s\\/""'<>|*?:()\[\],;]+";

    // a file URI, a UNC share (\\host\share or //host/share), a Windows drive path, or a unix path of two or more names; a
    // resource or web address (res://, user://, http://) and a relative "ui/hud.tscn" (it follows a letter) are no paths
    static readonly System.Text.RegularExpressions.Regex Paths = new(
        @"\bfile:/+(?:" + UriDir + ")*(?:" + Leaf + ")?"
        + @"|(?<![\w:/\\])(?:\\\\|//)[\w.$\-]+[\\/](?:" + Dir + ")*(?:" + Leaf + ")?"
        + @"|(?<!\w)[A-Za-z]:[\\/](?:" + Dir + ")*(?:" + Leaf + ")?"
        + @"|(?<![\w./:\\])/(?:" + Dir + ")+" + Leaf,
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>A path's last name; none for a folder (a trailing separator) or a user's own folder (/home/name, C:\Users\name).</summary>
    static string LastName(string path)
    {
        var parts = path.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || path.EndsWith('/') || path.EndsWith('\\')) return "";
        if (parts.Length >= 2 && (parts[^2].Equals("home", StringComparison.OrdinalIgnoreCase) || parts[^2].Equals("Users", StringComparison.OrdinalIgnoreCase))) return "";
        return parts[^1];
    }

    /// <summary>A data folder's name for the report: its last two names ("MapleStory2/Data"), never the full path.</summary>
    public static string FolderName(string path)
    {
        if (string.IsNullOrEmpty(path)) return "";
        var parts = path.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 ? parts[^2] + "/" + parts[^1] : parts.Length == 1 ? parts[0] : "";
    }
}

/// <summary>
/// The newest log lines in a fixed ring (the engine logs from any thread, so a lock guards it). Adding stores the reference
/// of the line; nothing is formatted or copied until <see cref="Snapshot"/>.
/// </summary>
public sealed class LogTail
{
    readonly string[] ring;
    readonly object gate = new();
    int next, count;

    public LogTail(int capacity = 200) { ring = new string[capacity]; }

    public void Add(string line)
    {
        lock (gate)
        {
            ring[next] = line;
            next = (next + 1) % ring.Length;
            if (count < ring.Length) count++;
        }
    }

    /// <summary>The kept lines, oldest first.</summary>
    public List<string> Snapshot()
    {
        lock (gate)
        {
            var list = new List<string>(count);
            int start = (next - count + ring.Length) % ring.Length;
            for (int i = 0; i < count; i++) list.Add(ring[(start + i) % ring.Length]);
            return list;
        }
    }
}
