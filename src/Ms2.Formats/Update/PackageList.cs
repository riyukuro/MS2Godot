using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Ms2.Formats.Update;

/// <summary>One file of a release package: its path in the package, its size and its SHA-256 (64 small hex digits).</summary>
public readonly record struct PackageFile(string Path, long Size, string Sha256, bool Program);

/// <summary>
/// The list of the files of one release package, <see cref="FileName"/> in it (made by tools/release/package.py, checked by
/// package-check.py). It names everything of the package but itself, so an update knows which files of the game folder are ours; what
/// is not on it is the player's. A list that does not read in full is no list.
/// </summary>
public sealed class PackageList
{
    public const string FileName = "MS2Godot-files.txt";
    public const string Head = "# The files of this MS2Godot package. An update of the game reads it to tell them from yours.";
    /// <summary>The most a list or a package may hold; a package has about 260 files and 380 MB.</summary>
    public const int MostFiles = 5000;
    public const long MostBytes = 2L << 30;
    public const int MostListBytes = 2 << 20;

    readonly Dictionary<string, PackageFile> byName = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The release's tag (version-0.827, client-0123abcde; <see cref="ReleaseName"/>).</summary>
    public string Tag { get; private init; }
    /// <summary>The repository whose release job made the package (owner/name), null for a package made anywhere else.</summary>
    public string Repository { get; private init; }
    /// <summary>The time of the release's commit in seconds since 1970, 0 = not told.</summary>
    public long Time { get; private init; }
    public IReadOnlyCollection<PackageFile> Files => byName.Values;
    public long Bytes { get; private set; }

    /// <summary>Whether this package is known to be no newer than the one that lies there.</summary>
    public bool IsNoNewerThan(PackageList there) => Time > 0 && there is { Time: > 0 } && Time <= there.Time;

    /// <summary>The file of this path; systems that tell no capitals apart are the measure, so Data and data are one name.</summary>
    public bool TryGet(string path, out PackageFile file) => byName.TryGetValue(path, out file);

    /// <summary>The names in the package's own folder: files, and folders with everything in them.</summary>
    public IEnumerable<string> Top => byName.Keys.Select(p => p.Split('/')[0]).Append(FileName).Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>The list in <paramref name="folder"/>; null when there is none or it is not one.</summary>
    public static PackageList Read(string folder)
    {
        try
        {
            var file = new FileInfo(Path.Combine(folder, FileName));
            return file.Exists && file.Length <= MostListBytes ? Parse(File.ReadAllText(file.FullName)) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Lines of "tag", "repository", "time" and "file sha256 size x|- path"; null for anything else.</summary>
    public static PackageList Parse(string text)
    {
        string tag = null, repository = null;
        long time = 0;
        var files = new List<PackageFile>();
        foreach (string raw in (text ?? "").Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.Length == 0 || line[0] == '#') continue;
            var part = line.Split(' ', 5);
            if (part.Length == 2 && part[0] == "tag" && tag == null && Options.UpdateCheck.IsClientReleaseTag(part[1])) tag = part[1];
            else if (part.Length == 2 && part[0] == "repository" && repository == null && Options.UpdateCheck.IsValidRepoSlug(part[1])) repository = part[1];
            else if (part.Length == 2 && part[0] == "time" && time == 0 && long.TryParse(part[1], NumberStyles.None, CultureInfo.InvariantCulture, out long t) && t > 0) time = t;
            else if (part.Length == 5 && part[0] == "file" && IsSha256(part[1]) && part[3] is "x" or "-"
                && long.TryParse(part[2], NumberStyles.None, CultureInfo.InvariantCulture, out long size) && size <= MostBytes && PackageNames.Problem(part[4]) == null)
                files.Add(new(part[4], size, part[1], part[3] == "x"));
            else return null;
        }
        if (tag == null || files.Count is 0 or > MostFiles) return null;
        var list = new PackageList { Tag = tag, Repository = repository, Time = time };
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in files)
        {
            if (f.Path.Equals(FileName, StringComparison.OrdinalIgnoreCase) || !list.byName.TryAdd(f.Path, f)) return null;
            for (int i = f.Path.LastIndexOf('/'); i > 0; i = f.Path.LastIndexOf('/', i - 1)) folders.Add(f.Path[..i]);
            if ((list.Bytes += f.Size) > MostBytes) return null;
        }
        return folders.Any(list.byName.ContainsKey) ? null : list;      // one name cannot be a file and a folder
    }

    public static bool IsSha256(string s) => s is { Length: 64 } && s.All(char.IsAsciiHexDigitLower);

    /// <summary>The SHA-256 of a file as it lies on the disk.</summary>
    public static string Sum(string path, CancellationToken stop = default)
    {
        using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1 << 20);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[1 << 20];
        for (int n; (n = f.Read(buffer)) > 0;)
        {
            stop.ThrowIfCancellationRequested();
            sha.AppendData(buffer, 0, n);
        }
        return Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
    }

    /// <summary>Whether the file of the list lies in <paramref name="folder"/> as the list says.</summary>
    public static bool Holds(string folder, PackageFile file, CancellationToken stop = default)
    {
        var at = new FileInfo(PackageNames.In(folder, file.Path));
        return at.Exists && at.LinkTarget == null && at.Length == file.Size && Sum(at.FullName, stop) == file.Sha256;
    }
}

/// <summary>
/// The names a package may bring. An archive's names are a stranger's text until they passed here: only plain names below the package's
/// folder, by the strictest rules of the systems we run on, and never one of the folders that are the player's.
/// </summary>
public static class PackageNames
{
    const int MostLength = 200, MostParts = 10;
    /// <summary>Folders of the game folder that are never a package's: the client's data, the denoiser the player built, and the update's own.</summary>
    static readonly string[] Players = ["Data", "denoiser", UpdatePlace.Folder];
    static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$", "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>What is wrong with a path of a package ("a/b.dll"), null when it may be used.</summary>
    public static string Problem(string path)
    {
        if (string.IsNullOrEmpty(path) || path.Length > MostLength) return "length";
        var parts = path.Split('/');
        if (parts.Length > MostParts) return "depth";
        foreach (string p in parts)
        {
            if (p.Length == 0) return "absolute or empty name";
            if (p[^1] is '.' or ' ' || p[0] == ' ') return "dots or blanks at the end";     // "." and ".." too
            foreach (char c in p)
                if (c is < ' ' or > '~' || "<>:\"|?*\\~".Contains(c)) return "letter";       // a drive, a stream, a backslash, Windows' short names
            if (Reserved.Contains(p.Split('.')[0].TrimEnd(' '))) return "device name";
        }
        return Players.Contains(parts[0], StringComparer.OrdinalIgnoreCase) ? "a folder of the player's" : null;
    }

    /// <summary>The path in a folder. Throws for a name that did not pass <see cref="Problem"/>.</summary>
    public static string In(string folder, string path)
    {
        if (path != PackageList.FileName && Problem(path) is { } wrong) throw new InvalidDataException("name in a package: " + wrong);
        return Path.Combine(folder, path.Replace('/', Path.DirectorySeparatorChar));
    }
}
