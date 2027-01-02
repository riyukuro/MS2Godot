using System.Text.Json.Nodes;
using Ms2.Net.Packets;
using Ms2.Ui.ServerWindows;

namespace Ms2.Ui.ServerBlocks;

/// <summary>A place a server can fill: a spot in a window of the game, or the HUD.</summary>
/// <param name="Parts">The parts it takes, by name; null takes every part the client has.</param>
/// <param name="Hands">What it hands over with a press, by name: nothing else the game offers leaves the client.</param>
public sealed record ServerBlockPlace(string Name, byte Version, IReadOnlySet<string> Parts, IReadOnlyList<string> Hands)
{
    public bool IsHud => Name == ServerBlockTable.Hud;
}

/// <summary>A word the client knows. <c>ForMap</c>: it ends with the map.</summary>
public sealed record ServerBlockWord(string Name, byte Version, bool ForMap, Func<JsonNode, object> Read);

/// <summary>
/// Everything a server can name in the extension ServerBlocks, each with its version (docs/server-blocks.md). What is not in here does
/// not exist for a server: the hello says exactly this, and a body that names anything else is refused. A part, place or word is added
/// by one line at <see cref="Client"/>; the exchange does not change for it. The meaning of a version never changes: another meaning is
/// another version, or for a sign or a word another name.
/// </summary>
public sealed class ServerBlockTable
{
    /// <summary>What this client knows.</summary>
    public static readonly ServerBlockTable Client = new();

    public const string Hud = "hud";
    const string MarkSpot = "mark.";

    internal delegate ServerPart PartReader(WindowReader.Reading reading, JsonObject part);

    readonly Dictionary<(string, byte), PartReader> parts = [];
    readonly Dictionary<(string, byte), ServerBlockPlace> places = [];
    readonly Dictionary<string, ServerBlockWord> words = [];
    readonly HashSet<string> spots = [], signs = [];
    readonly List<ServerBlockName> names = [];

    /// <summary>What the hello says, in the order of the groups.</summary>
    public IReadOnlyList<ServerBlockName> Names => names;

    internal ServerBlockTable Part(string name, byte version, PartReader read)
    {
        Add(ServerBlockGroup.Part, name, version);
        parts.Add((name, version), read);
        return this;
    }

    internal ServerBlockTable Place(string name, byte version = 1, IEnumerable<string> takes = null, params string[] hands)
    {
        if (name.StartsWith(MarkSpot, StringComparison.Ordinal)) throw new ArgumentException("a spot of a mark", nameof(name));
        Add(ServerBlockGroup.Place, name, version);
        places.Add((name, version), new(name, version, takes?.ToHashSet(), hands));
        return this;
    }

    /// <summary>A spot marks can be shown at: "world" is named "mark.world".</summary>
    internal ServerBlockTable Spot(string name)
    {
        Add(ServerBlockGroup.Place, MarkSpot + name, 1);
        spots.Add(name);
        return this;
    }

    internal ServerBlockTable Sign(string name)
    {
        Add(ServerBlockGroup.Sign, name, 1);
        signs.Add(name);
        return this;
    }

    /// <summary>A message with a word does not say its version, so the client knows each word in one.</summary>
    internal ServerBlockTable Word(string name, byte version, bool forMap, Func<JsonNode, object> read)
    {
        words.Add(name, new(name, version, forMap, read));
        Add(ServerBlockGroup.Word, name, version);
        return this;
    }

    void Add(ServerBlockGroup group, string name, byte version)
    {
        if (!ServerBlockMessage.IsName(name) || version == 0) throw new ArgumentException($"'{name}' is no name", nameof(name));
        int at = names.FindLastIndex(n => n.Group <= group) + 1;
        names.Insert(at, new(group, name, version));
    }

    internal PartReader PartOf(string name, byte version) => parts.TryGetValue((name, version), out var read) ? read : null;
    public ServerBlockWord WordOf(string name) => words.GetValueOrDefault(name);
    public bool HasSpot(string name) => spots.Contains(name);
    public bool HasSign(string name) => signs.Contains(name);

    /// <summary>The place a body names in "where": "hud", "place:salon.dyes", or "place:salon.dyes/2" for its second version.</summary>
    public ServerBlockPlace PlaceOf(string where)
    {
        const string place = "place:";
        if (where == Hud) return places.GetValueOrDefault((Hud, (byte) 1));
        if (where == null || !where.StartsWith(place, StringComparison.Ordinal)) return null;
        string name = where[place.Length..];
        byte version = 1;
        int slash = name.IndexOf('/');
        if (slash >= 0)
        {
            if (!byte.TryParse(name.AsSpan(slash + 1), System.Globalization.NumberStyles.None, null, out version)) return null;
            name = name[..slash];
        }
        return name == Hud ? null : places.GetValueOrDefault((name, version));
    }
}
