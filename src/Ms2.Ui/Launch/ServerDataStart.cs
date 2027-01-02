using Ms2.Formats.Pack;

namespace Ms2.Ui.Launch;

/// <summary>
/// A start with a server's data pack (docs/server-data.md): the one kept of the server the run goes to, or one from a folder of this
/// computer. The folder is a setting of the command line, for who makes a pack. It is in no menu.
/// </summary>
public static class ServerDataStart
{
    /// <summary>The argument with the built pack's folder.</summary>
    public const string Argument = "--server-data=";

    /// <summary>The argument that has the panels and words of that pack count at a server that does not offer it (docs/server-blocks.md).</summary>
    public const string BlocksAnywhereArgument = "--server-blocks-anywhere";

    /// <summary>An author tries the blocks of the pack laid by hand; for a pack from a server there is no such switch.</summary>
    public static bool BlocksAnywhere(IReadOnlyList<string> args) => FolderOf(args) != null && args.Contains(BlocksAnywhereArgument, StringComparer.Ordinal);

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
    public static string Lay(string folder, string dataDir, Action<string> log, Func<string> nifXml = null) => Lay(() => ServerPack.Open(folder, log, nifXml), dataDir, log);

    static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(50);
    const int Waits = 40;

    /// <summary>The same with a pack of the store, which was checked when it was loaded. <paramref name="held"/> keeps its files from being
    /// cleaned away for as long as the run reads them; null when the pack is not laid.</summary>
    public static string LayKept(ServerPackStore store, string hash, string dataDir, Action<string> log, Func<string> nifXml, out IDisposable held)
    {
        held = null;
        if (!ServerPackStore.IsHash(hash)) return "no hash";
        try
        {
            for (int i = 0; (held = store.Use()) == null; i++)
            {
                if (i == Waits) return "another client is at the store";      // it cleans, which is a moment
                Thread.Sleep(Pause);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return WordOf(e); }
        string wrong = Lay(() => store.Open(hash, log, nifXml), dataDir, log, true);
        if (wrong == null) return null;
        held.Dispose();
        held = null;
        return wrong;
    }

    /// <summary>For the log of a player: no file of the server's pack and no folder.</summary>
    static string WordOf(Exception e) => e is ServerPackException p ? p.Newer ? "it is for a later client" : "it is not whole or breaks a rule" : e.GetType().Name;

    static string Lay(Func<ServerPack> open, string dataDir, Action<string> log, bool kept = false)
    {
        if (string.IsNullOrEmpty(dataDir)) return "there are no game files yet";
        try
        {
            var pack = open();
            using (var plain = new PackSet(dataDir))
                if (pack.Fits(plain) is { } wrong) return wrong;
            PackSet.Lay(pack, dataDir);
            log?.Invoke(kept ? $"{pack.Name}, {pack.Hash[..8]}" : $"{pack.Name}, revision {pack.Revision}, {pack.Files.Count} files");
            return null;
        }
        catch (Exception e) when (e is ServerPackException or IOException or UnauthorizedAccessException or InvalidOperationException) { return kept ? WordOf(e) : e.Message; }
    }
}
