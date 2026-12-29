namespace Ms2.Formats.Update;

/// <summary>The arguments a client gives the one it starts in its place for an update.</summary>
public static class UpdateArguments
{
    /// <summary>What is used once, or is nobody else's to read: a login's ticket or password, and the word of a start for a server.</summary>
    static readonly string[] Once = ["ticket", "server-start", "password", "passwd", "pass", "pw", "token"];

    static bool IsOnce(string a) => a.StartsWith('-') && a.TrimStart('-').Split('=')[0] is var key && Once.Contains(key, StringComparer.OrdinalIgnoreCase);

    /// <summary>The arguments of this client (without the program) but for those; one that stands without "=" takes its value with it.</summary>
    public static List<string> Kept(IReadOnlyList<string> own)
    {
        var kept = new List<string>();
        for (int i = 0; i < own.Count; i++)
        {
            if (!IsOnce(own[i])) kept.Add(own[i]);
            else if (!own[i].Contains('=') && i + 1 < own.Count && !own[i + 1].StartsWith("--", StringComparison.Ordinal)) i++;
        }
        return kept;
    }

    /// <summary>Whether a start holds something of the kind, so that another client could not do the same.</summary>
    public static bool HasOnce(IEnumerable<string> own) => own.Any(IsOnce);
}
