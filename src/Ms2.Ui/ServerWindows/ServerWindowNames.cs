using System.Globalization;
using Ms2.Quest;

namespace Ms2.Ui.ServerWindows;

/// <summary>The names of the player's own data for the texts of a described window. They are shown as plain letters: the markup of the
/// game's texts is taken out.</summary>
public sealed class ServerWindowNames(GameTables tables) : IServerWindowNames
{
    /// <summary>The text of the server's data pack by its key; null where the client has none.</summary>
    public Func<string, string> PackText = static _ => null;
    /// <summary>What is drawn for a player's name (<see cref="UiModel.ShownName"/>).</summary>
    public Func<string, string> ShownName = static name => name;

    public string Key(string key, IReadOnlyList<string> args) =>
        tables.Common(key) is { Length: > 0 } s ? Plain(args.Count == 0 ? s : ClientFormat.Format(s, args.ToArray<object>())) : null;
    public string Item(int id) => Had(tables.ItemNameInFiles(id));
    public string Npc(int id) => Had(tables.NpcName(id));
    public string Map(int id) => Had(tables.MapName(id));
    public string Player(string name) => ShownName(name);
    public string Number(long value) => value.ToString("N0", CultureInfo.InvariantCulture);
    public string Pack(string key) => Had(PackText(key));

    static string Had(string name) => string.IsNullOrEmpty(name) ? null : Plain(name);
    static string Plain(string s)
    {
        if (s.Contains('<')) s = Ms2.Formats.World.ReservedWords.StripTags(s.Replace("<br>", "\n", StringComparison.OrdinalIgnoreCase));
        return s.Contains('\\') ? s.Replace("\\n", "\n") : s;
    }
}
