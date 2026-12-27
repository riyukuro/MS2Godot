using Ms2.Formats.Pack;

namespace Ms2.Ui.Launch;

/// <summary>Where <see cref="DataFolderLookup.Resolve"/> found the client's Data folder.</summary>
public enum DataFolderSource
{
    None,
    /// <summary>MS2_DATA, for one run.</summary>
    Environment,
    /// <summary>res://local.cfg [paths] data.</summary>
    LocalCfg,
    /// <summary>The folder the player chose, in user://settings.cfg.</summary>
    Saved,
    /// <summary>The Data folder beside the game's executable. It is never written down, so a game that is moved with it finds it again.</summary>
    Beside,
}

/// <summary>
/// The order in which the common game files are looked for (a server's own folder comes before all of it):
/// 1. MS2_DATA, 2. res://local.cfg (both taken as they are), 3. the saved folder when it can be used, 4. a Data folder beside the
/// executable when it can be used, 5. the saved folder all the same, so the start page says what is wrong with it.
/// </summary>
public static class DataFolderLookup
{
    /// <summary>The name of the client's folder; its case does not matter, on Linux either.</summary>
    public const string Name = "Data";

    /// <summary>The game files of a run: the own folder of the server it was started for, else the common one.</summary>
    public static string ForRun(string serverFolder, Func<string> common) => serverFolder ?? common();

    public static (string Path, DataFolderSource Source) Resolve(string environment, string localCfg, string saved, string executableDir)
    {
        if (!string.IsNullOrEmpty(environment)) return (environment, DataFolderSource.Environment);
        if (!string.IsNullOrEmpty(localCfg)) return (localCfg, DataFolderSource.LocalCfg);
        if (Usable(saved)) return (saved, DataFolderSource.Saved);
        if (Beside(executableDir) is { } found) return (found, DataFolderSource.Beside);
        return string.IsNullOrEmpty(saved) ? (null, DataFolderSource.None) : (saved, DataFolderSource.Saved);
    }

    /// <summary>The usable Data folder in <paramref name="executableDir"/>, or null.</summary>
    public static string Beside(string executableDir)
    {
        if (!Path.IsPathRooted(executableDir)) return null;
        return PackSet.ResolveDirectory(executableDir, Name) is { } dir && Usable(dir) ? dir : null;
    }

    /// <summary>A folder that cannot be read counts as one that is not there.</summary>
    static bool Usable(string dir)
    {
        try { return GameFolder.Problem(dir) == null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>What the start page writes into the settings for a chosen folder: nothing for the one found beside the game.</summary>
    public static string ToSave(string chosen, string found, DataFolderSource source) =>
        source == DataFolderSource.Beside && GameFolder.Same(chosen, found) ? null : chosen;

    /// <summary>What the settings keep once the player has started with the folder beside the game (<see cref="Ask"/>): the saved folder
    /// it stood in for, or this word when there was none.</summary>
    public static string Accepted(string saved) => string.IsNullOrEmpty(saved) ? "beside" : saved;

    /// <summary>Whether the start page shows although there are game files: the folder beside the game is used and the player has not
    /// agreed to it yet, at the first start or in place of a chosen folder that cannot be used now (a drive that is not plugged in),
    /// whose files can be another game version's. Once for each such folder; the chosen one stays saved and is used when it is back.</summary>
    public static bool Ask(DataFolderSource source, string saved, string accepted) => source == DataFolderSource.Beside && accepted != Accepted(saved);
}
