using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Ui.Launch;

namespace Ms2Godot;

/// <summary>The loaded data packs of the player's servers, in the user folder (docs/server-data.md, "Checking" and "Removing").</summary>
public static class ServerDataFiles
{
    static readonly System.Lazy<ServerPackStore> store = new(() => new(ProjectSettings.GlobalizePath("user://server-data")));
    public static ServerPackStore Store => store.Value;

    internal static string ListPath => ProjectSettings.GlobalizePath("user://" + ServerList.DefaultFileName);

    /// <summary>What no server of the player's list names goes, beside the game. A run with a pack leaves that to the next one without.</summary>
    internal static void Clean()
    {
        string list = ListPath;
        var all = Store;
        Task.Run(() =>
        {
            try { all.Clean(() => ServerList.Load(list) is { Lost: false } read ? read.Packs() : null); }
            catch (System.Exception e) { EngineCalls.Warn("server data: not cleaned: " + e.GetType().Name); }
        });
    }
}
