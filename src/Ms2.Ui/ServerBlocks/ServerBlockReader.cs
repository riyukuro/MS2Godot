using System.Text.Json.Nodes;
using Ms2.Net.Packets;
using Ms2.Ui.ServerWindows;

namespace Ms2.Ui.ServerBlocks;

/// <summary>A panel as a server describes it, checked: every part is one this client draws, at a place that takes it.</summary>
/// <param name="Entries">Its numbers and choices: what a press hands over beside what the place does.</param>
/// <param name="Values">The declared values: the number of the first one of each, and how many there are.</param>
/// <param name="Count">All declared values together.</param>
/// <param name="Body">The tree it was read from, for what is placed by it (corner, width).</param>
public sealed record ServerBlockPanel(string Id, ServerBlockPlace Place, ServerText Title, IReadOnlyList<ServerPart> Parts, IReadOnlyList<ServerButton> Foot,
    IReadOnlyList<ServerPart> Entries, IReadOnlyDictionary<string, (int First, int Count)> Values, int Count, JsonObject Body)
{
    /// <summary>The button of a press, or null: <paramref name="row"/> is empty outside a list.</summary>
    public ServerButton Button(string part, string row, string button)
    {
        foreach (var (p, r, b) in Buttons)
            if (b.Id == button && r == row && p == part) return b;
        return null;
    }

    public IEnumerable<(string Part, string Row, ServerButton Button)> Buttons
    {
        get
        {
            foreach (var b in Foot) yield return (WindowDescription.FootName, "", b);
            foreach (var p in Parts)
                foreach (var (row, b) in p.Pressable) yield return (p.Id, row, b);
        }
    }
}

/// <summary>A mark: at a point of the map, or at an object.</summary>
/// <param name="Object">The object it is at, or 0.</param>
/// <param name="Spots">Where it is shown: "world", "map", "edge", "tag".</param>
/// <param name="Near">It goes when the player is this close; 0 never.</param>
public sealed record ServerBlockMarkBody(int Object, int X, int Y, int Z, IReadOnlyList<string> Spots, ServerPicture Picture, string Sign, ServerText Text,
    int Near, int Radius, int Seconds, bool Through)
{
    public bool OnTag => Spots.Contains("tag");
}

/// <summary>
/// Reads the bodies of the extension ServerBlocks (docs/server-blocks.md). Like <see cref="WindowReader"/>, whose parts a panel can have,
/// it is strict and throws nothing but <see cref="InvalidDataException"/>; stricter than that, a panel with a part this client does not
/// know is refused whole, and every text must show as it is.
/// </summary>
public static class ServerBlockReader
{
    public static ServerBlockPanel Panel(ServerBlockTable table, byte[] json)
    {
        var tree = (JsonObject) Tree(json, lines: true, needsObject: true);
        return WindowReader.Guarded(() =>
        {
            var place = table.PlaceOf(WindowReader.String(tree["where"])) ?? throw WindowReader.Bad("a place this client does not have");
            if (json.Length > (place.IsHud ? ServerBlockLimits.HudBody : ServerBlockLimits.PlaceBody)) throw WindowReader.Bad($"{json.Length} bytes");
            var reading = new WindowReader.Reading();
            var parts = new List<ServerPart>();
            foreach (var p in WindowReader.Objects(tree, "parts", WindowLimits.PartsEach)) parts.Add(Part(table, place, reading, p));
            var foot = reading.Buttons(tree, WindowDescription.FootName, WindowLimits.Foot);
            reading.Check();
            var values = new Dictionary<string, (int, int)>();
            int count = 0;
            foreach (var v in WindowReader.Objects(tree, "values", ServerBlockLimits.ValueNumbers))
            {
                int several = v["count"] is null ? 1 : WindowReader.Int(v, "count", 1, ServerBlockLimits.ValueNumbers - count);
                if (count + several > ServerBlockLimits.ValueNumbers) throw WindowReader.Bad("too many values");
                if (!values.TryAdd(WindowReader.IdOf(v), (count, several))) throw WindowReader.Bad("a value twice");
                count += several;
            }
            var panel = new ServerBlockPanel(WindowReader.IdOf(tree), place, WindowReader.Text(tree, "title", WindowLimits.ShortText), parts, foot, reading.Entries, values, count, tree);
            foreach (var (_, _, b) in panel.Buttons)
                if (b.Asks) throw WindowReader.Bad("a button with a price or a question, which only a window can have");
            foreach (var entry in reading.Entries)
                if (place.Hands.Contains(entry.Id)) throw WindowReader.Bad($"the id '{entry.Id}', which the place hands over itself");
            return panel;
        });
    }

    static ServerPart Part(ServerBlockTable table, ServerBlockPlace place, WindowReader.Reading reading, JsonObject o)
    {
        string name = WindowReader.String(o["part"]);
        if (!ServerBlockMessage.IsName(name)) throw WindowReader.Bad("a part without a kind");
        byte version = Version(o);
        if (table.PartOf(name, version) is not { } read) throw WindowReader.Bad($"the part {name}/{version}, which this client does not have");
        if (place.Parts?.Contains(name) == false) throw WindowReader.Bad($"the part {name}, which {place.Name} does not take");
        return read(reading, o) ?? throw WindowReader.Bad($"the part {name}/{version}, which does not read");
    }

    /// <summary>The version a body says with "v"; 1 when it says none.</summary>
    static byte Version(JsonObject o) => o["v"] is null ? (byte) 1 : (byte) WindowReader.Int(o, "v", 1, byte.MaxValue);

    public static ServerBlockMarkBody Mark(ServerBlockTable table, uint id, byte[] json, int map)
    {
        var tree = (JsonObject) Tree(json, lines: false, needsObject: true);
        return WindowReader.Guarded(() =>
        {
            if (tree["id"] is not null && WindowReader.Long(tree, "id", 1, uint.MaxValue) != id) throw WindowReader.Bad("the id of another mark");
            var at = tree["at"] as JsonObject ?? throw WindowReader.Bad("no place");
            int on = 0, x = 0, y = 0, z = 0;
            if (at["object"] is not null)
            {
                on = WindowReader.Int(at, "object", int.MinValue, int.MaxValue);
                if (on == 0 || at["map"] is not null) throw WindowReader.Bad("no place");
            }
            else
            {
                if (WindowReader.Int(at, "map", 1, int.MaxValue) != map) throw WindowReader.Bad("a place on another map");
                const int far = ServerBlockLimits.Coordinate;
                (x, y, z) = (WindowReader.Int(at, "x", -far, far), WindowReader.Int(at, "y", -far, far), WindowReader.Int(at, "z", -far, far));
            }
            var spots = new List<string>();
            foreach (var spot in WindowReader.Array(tree, "show", 4, needed: true))
                if (WindowReader.String(spot) is { } name && table.HasSpot(name) && !spots.Contains(name)) spots.Add(name);
                else throw WindowReader.Bad("a spot this client does not have");
            if (spots.Count == 0) throw WindowReader.Bad("no spot");
            if (spots.Contains("tag") && on == 0) throw WindowReader.Bad("a tag at no object");
            string sign = null;
            ServerPicture picture = null;
            if (tree["picture"] is { } p)
            {
                var o = p as JsonObject ?? throw WindowReader.Bad("a picture that is no object");
                if (o["sign"] is { } s) sign = WindowReader.String(s) is { } name && table.HasSign(name) ? name : throw WindowReader.Bad("a sign this client does not have");
                else picture = new(Pack: WindowReader.PackPath(WindowReader.String(o["pack"])));
            }
            var text = WindowReader.Text(tree, "text", ServerBlockLimits.MarkText);
            if (text is not (null or ServerText.Plain or ServerText.Pack)) throw WindowReader.Bad("a text that is neither plain nor of the pack");
            int radius = tree["radius"] is null ? 0 : WindowReader.Int(tree, "radius", 0, ServerBlockLimits.Radius);
            if (picture == null && sign == null && text == null && radius == 0) throw WindowReader.Bad("nothing to show");
            return new ServerBlockMarkBody(on, x, y, z, spots, picture, sign, text,
                tree["near"] is null ? 0 : WindowReader.Int(tree, "near", 0, ServerBlockLimits.Near), radius,
                tree["seconds"] is null ? 0 : WindowReader.Int(tree, "seconds", 1, ServerBlockLimits.MarkSeconds), WindowReader.Bool(tree, "through", false));
        });
    }

    /// <summary>The value of a word as its reader in the table makes it.</summary>
    public static object Word(ServerBlockWord word, byte[] json)
    {
        var tree = Tree(json, lines: false, needsObject: false);
        return WindowReader.Guarded(() => word.Read(tree)) ?? throw WindowReader.Bad("values that do not read");
    }

    static JsonNode Tree(byte[] json, bool lines, bool needsObject)
    {
        var tree = WindowReader.Node(json);
        if (needsObject && tree is not JsonObject) throw WindowReader.Bad("a body that is not an object");
        Check(tree, lines);
        return tree;
    }

    // every text of the body, wherever it stands: a later reader cannot forget one
    static void Check(JsonNode node, bool lines)
    {
        if (node is JsonObject o) foreach (var (_, child) in o) Check(child, lines);
        else if (node is JsonArray a) foreach (var child in a) Check(child, lines);
        else if (WindowReader.String(node) is { Length: > 0 } text && !Shows(text, lines)) throw WindowReader.Bad("a text with a character that does not show");
    }

    static bool Shows(string text, bool lines) => ServerBlockMessage.IsLine(lines ? text.Replace('\n', ' ') : text);
}
