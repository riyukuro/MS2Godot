using Ms2.Formats.Pack;

namespace Ms2.Ui.Launch;

/// <summary>
/// A start with a server's data pack from a folder of this computer (docs/server-data.md): a setting of the command line, for who
/// makes a pack. It is in no menu.
/// </summary>
public static class ServerDataStart
{
    /// <summary>The argument with the built pack's folder.</summary>
    public const string Argument = "--server-data=";

    /// <summary>The folder these arguments name; null without one.</summary>
    public static string FolderOf(IReadOnlyList<string> args)
    {
        for (int i = args.Count - 1; i >= 0; i--)
            if (args[i].StartsWith(Argument, StringComparison.Ordinal)) return args[i].Length > Argument.Length ? args[i][Argument.Length..] : null;
        return null;
    }

    /// <summary>Lays the pack over the game files in <paramref name="dataDir"/> for this run; it comes before anything reads them. Null
    /// when it is done, else why not: the run is then with the files alone.</summary>
    /// <param name="log">gets one line for each thing of the pack that does not fit the files, on any thread</param>
    /// <param name="nifXml">gives the path of nif.xml, asked for a pack with models only</param>
    public static string Lay(string folder, string dataDir, Action<string> log, Func<string> nifXml = null)
    {
        if (string.IsNullOrEmpty(dataDir)) return "there are no game files yet";
        try
        {
            var pack = ServerPack.Open(folder, log, nifXml);
            using (var plain = new PackSet(dataDir))
                if (pack.Fits(plain) is { } wrong) return wrong;
            PackSet.Lay(pack, dataDir);
            log?.Invoke($"{pack.Name}, revision {pack.Revision}, {pack.Files.Count} files");
            return null;
        }
        catch (Exception e) when (e is ServerPackException or IOException or UnauthorizedAccessException or InvalidOperationException) { return e.Message; }
    }
}
