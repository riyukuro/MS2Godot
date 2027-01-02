using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Ms2.Ui.ServerWindows;

/// <summary>
/// Reads what a server sends into a <see cref="WindowDescription"/> (docs/server-windows.md). It is strict: a field the page names must
/// be what the page says, or the whole body does not read; a field it does not name is skipped. Whatever the bytes are, the only thing
/// it throws is <see cref="InvalidDataException"/>.
/// </summary>
public static class WindowReader
{
    static readonly JsonDocumentOptions Strict = new() { MaxDepth = WindowLimits.Depth };

    /// <summary>The JSON tree of a body: one object, every name in an object once.</summary>
    public static JsonObject Tree(byte[] json) => Node(json) as JsonObject ?? throw Bad("a body that is not an object");

    /// <summary>The same for a body that can also be a list; null for the JSON null.</summary>
    internal static JsonNode Node(byte[] json) => Guarded(() =>
    {
        if (json == null) throw Bad("a body that does not unpack");
        var tree = JsonNode.Parse(json, null, Strict);
        Walk(tree);
        return tree;
    });

    public static WindowDescription Window(JsonObject tree) => Window(tree, false);
    /// <param name="own">The client made it itself: a choice may have more options then, and stand beside another (docs/live-rates.md). A server's
    /// window has neither.</param>
    internal static WindowDescription Window(JsonObject tree, bool own) => Guarded(() => new Reading(own).Window(tree));

    /// <summary>The body of an offer: what the game menu shows.</summary>
    public static IReadOnlyList<(string Id, ServerText Title)> Offer(byte[] json)
    {
        var tree = Tree(json);
        return Guarded(() =>
        {
            var entries = new List<(string, ServerText)>();
            var seen = new HashSet<string>();
            foreach (var e in Objects(tree, "entries", WindowLimits.MenuEntries, needed: true))
                entries.Add((Fresh(IdOf(e), seen), Seen(e, "title", WindowLimits.ShortText)));
            return entries;
        });
    }

    /// <summary>The line of an answer, or null.</summary>
    public static ServerText Answer(byte[] json)
    {
        var tree = Tree(json);
        return Guarded(() => Text(tree, "text", WindowLimits.LongText));
    }

    /// <summary>Runs a step over a tree; what System.Text.Json throws for a tree that is not as expected becomes the one exception.</summary>
    internal static T Guarded<T>(Func<T> step)
    {
        try { return step(); }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or OverflowException or ArgumentException)
        {
            throw Bad(Harmless(ex.Message));
        }
    }

    // the reader's message can quote what the server sent, and it goes to the log
    static string Harmless(string message) =>
        new string(message.Take(200).Select(c => c is >= ' ' and <= '~' ? c : '?').ToArray());

    internal static InvalidDataException Bad(string what) => new("a server window with " + what);

    // an object with a name twice, and a text that is no UTF-8, say so only when they are first looked into: here, not later in the
    // middle of a change
    static void Walk(JsonNode node)
    {
        if (node is JsonObject o) foreach (var (_, child) in o) Walk(child);
        else if (node is JsonArray a) foreach (var child in a) Walk(child);
        else String(node);
    }

    /// <summary>What one window, or one panel of a server, counts over all its parts.</summary>
    internal sealed class Reading(bool own = false)
    {
        readonly HashSet<string> ids = [WindowDescription.WindowName, WindowDescription.FootName];
        readonly List<ServerPart> entries = [];
        readonly List<string> times = [];
        int rows;
        bool unknown;

        public WindowDescription Window(JsonObject o)
        {
            var title = Seen(o, "title", WindowLimits.ShortText);
            string lacks = null;
            foreach (var need in Array(o, "needs", WindowLimits.PartsEach))
            {
                string name = String(need) ?? throw Bad("a need that is no name");
                if (!WindowDescription.Kinds.Contains(name)) lacks ??= name;
            }
            var parts = Parts(o);
            var tabs = new List<ServerTab>();
            foreach (var t in Objects(o, "tabs", WindowLimits.Tabs))
                tabs.Add(new(Fresh(IdOf(t), ids), Seen(t, "title", WindowLimits.ShortText), Parts(t)));
            int first = 0;
            if (o["tab"] is { } tab && (first = tabs.FindIndex(t => t.Id == String(tab))) < 0) throw Bad("a first tab that is not there");
            var foot = Buttons(o, WindowDescription.FootName, WindowLimits.Foot);
            Check();
            return new(title, parts, tabs, first, foot, entries, unknown, lacks);
        }

        /// <summary>The numbers and choices that were read so far.</summary>
        public IReadOnlyList<ServerPart> Entries => entries;

        /// <summary>What can only be checked when every part is read.</summary>
        public void Check()
        {
            foreach (string id in times)
                if (!entries.Any(e => e is ServerPart.Number && e.Id == id)) throw Bad($"a price times '{id}', which is no number of it");
            if (entries.Count > WindowLimits.NumbersAndChoices) throw Bad($"{entries.Count} numbers and choices");
        }

        List<ServerPart> Parts(JsonObject o)
        {
            var parts = new List<ServerPart>();
            foreach (var p in Objects(o, "parts", WindowLimits.PartsEach))
                if (Part(p) is { } part) parts.Add(part);
                else unknown = true;
            return parts;
        }

        /// <summary>A part of a window by its kind, or null for a kind this client does not draw.</summary>
        public ServerPart Part(JsonObject o)
        {
            string kind = String(o["part"]) ?? throw Bad("a part without a kind");
            string id = o["id"] is null ? null : Fresh(IdOf(o), ids);
            string Needed() => id ?? throw Bad($"a {kind} without an id");
            switch (kind)
            {
                case "text":
                    return new ServerPart.Words(id, Text(o, "text", WindowLimits.LongText, needed: true), o["style"] is { } style ? String(style) switch
                    {
                        null => throw Bad("a style that is no name"),
                        "heading" => ServerPart.TextStyle.Heading,
                        "small" => ServerPart.TextStyle.Small,
                        _ => ServerPart.TextStyle.Normal,       // a later server's: the text is what counts
                    } : ServerPart.TextStyle.Normal);
                case "picture":
                    return new ServerPart.Image(id, Picture(o, needed: true), Text(o, "text", WindowLimits.LongText));
                case "items":
                    return new ServerPart.Items(id, Items(o, needed: true));
                case "bar":
                    return new ServerPart.Bar(id, Text(o, "text", WindowLimits.LongText), Long(o, "value", 0), Long(o, "of", 1));
                case "countdown":
                    return new ServerPart.Countdown(id, Text(o, "text", WindowLimits.LongText), Text(o, "over", WindowLimits.LongText), Long(o, "seconds", 0));
                case "buttons":
                    return new ServerPart.Buttons(Needed(), Buttons(o, "buttons", WindowLimits.ButtonsEach));
                case "list":
                {
                    var list = new List<ServerRow>();
                    var seen = new HashSet<string>();
                    foreach (var r in Rows(o))
                    {
                        var row = Row(r, seen);
                        if (row.Button != null) Needed();
                        list.Add(row);
                    }
                    return new ServerPart.List(id, list, Text(o, "empty", WindowLimits.LongText));
                }
                case "table":
                {
                    var columns = new List<ServerColumn>();
                    foreach (var c in Objects(o, "columns", WindowLimits.Columns, needed: true))
                        columns.Add(new(Text(c, "title", WindowLimits.ShortText, needed: true), String(c["side"]) switch
                        {
                            null or "left" => false,
                            "right" => true,
                            _ => throw Bad("a column of another side"),
                        }, c["wide"] is null ? 1 : Int(c, "wide", 1, 4)));
                    if (columns.Count == 0) throw Bad("a table without columns");
                    var table = new List<ServerTableRow>();
                    var seen = new HashSet<string>();
                    foreach (var r in Rows(o))
                    {
                        var cells = new List<ServerText>();
                        foreach (var cell in Array(r, "cells", WindowLimits.Columns, needed: true)) cells.Add(Text(cell, WindowLimits.LongText));
                        if (cells.Count != columns.Count) throw Bad($"{cells.Count} cells under {columns.Count} columns");
                        table.Add(new(Fresh(IdOf(r), seen), cells, Bool(r, "mark", false)));
                    }
                    return new ServerPart.Table(id, columns, table, Text(o, "empty", WindowLimits.LongText));
                }
                case "choice":
                {
                    var options = new List<(string Id, ServerText Text)>();
                    var seen = new HashSet<string>();
                    foreach (var x in Objects(o, "options", own ? WindowLimits.OwnOptions : WindowLimits.Options, needed: true))
                        options.Add((Fresh(IdOf(x), seen), Seen(x, "text", WindowLimits.LongText)));
                    if (options.Count < 2) throw Bad("a choice of less than two");
                    int value = 0;
                    if (o["value"] is { } chosen && (value = options.FindIndex(x => x.Id == String(chosen))) < 0) throw Bad("a chosen option that is not there");
                    var choice = new ServerPart.Choice(Needed(), Text(o, "text", WindowLimits.LongText), options, value);
                    if (own && Bool(o, "beside", false) && entries.Count > 0 && entries[^1] is ServerPart.Choice before)
                        choice = choice with { Beside = true, RestsAt = before.Options.ToList().FindIndex(x => x.Id == String(o["rests_at"])), Rest = String(o["rest"]) ?? "" };
                    return Entry(choice);
                }
                case "number":
                {
                    int min = Int(o, "min", 0, int.MaxValue), max = Int(o, "max", min, int.MaxValue);
                    var number = new ServerPart.Number(Needed(), Text(o, "text", WindowLimits.LongText), min, max,
                        o["step"] is null ? 1 : Int(o, "step", 1, int.MaxValue), Int(o, "value", min, max));
                    return Entry(number.Near(number.Value) == number.Value ? number : throw Bad("a number between two steps"));
                }
                default: return null;
            }
        }

        ServerPart Entry(ServerPart part)
        {
            entries.Add(part);
            return part;
        }

        IEnumerable<JsonObject> Rows(JsonObject o)
        {
            foreach (var r in Objects(o, "rows", WindowLimits.Rows, needed: true))
            {
                if (++rows > WindowLimits.Rows) throw Bad($"more than {WindowLimits.Rows} rows");
                yield return r;
            }
        }

        ServerRow Row(JsonObject r, HashSet<string> seen)
        {
            long of = r["of"] is null ? 0 : Long(r, "of", 1);
            return new(Fresh(IdOf(r), seen), Picture(r), Text(r, "title", WindowLimits.LongText), Text(r, "text", WindowLimits.LongText), Items(r),
                of == 0 ? 0 : Long(r, "value", 0), of, r["seconds"] is null ? -1 : Long(r, "seconds", 0),
                r["button"] is null ? null : Button(r["button"] as JsonObject ?? throw Bad("a button that is no object")), Bool(r, "mark", false));
        }

        public List<ServerButton> Buttons(JsonObject o, string field, int most)
        {
            var buttons = new List<ServerButton>();
            var seen = new HashSet<string>();
            foreach (var b in Objects(o, field, most))
            {
                var button = Button(b);
                Fresh(button.Id, seen);
                buttons.Add(button);
            }
            return buttons;
        }

        ServerButton Button(JsonObject o)
        {
            ServerCost cost = null;
            if (o["cost"] is { } price)
            {
                var c = price as JsonObject ?? throw Bad("a cost that is no object");
                string by = String(c["times"]);
                if (c["times"] != null) times.Add(by != null && IsId(by) ? by : throw Bad("a price times something that is no name"));
                bool mesos = c["mesos"] != null, merets = c["merets"] != null, item = c["item"] != null;
                if ((mesos ? 1 : 0) + (merets ? 1 : 0) + (item ? 1 : 0) != 1) throw Bad("a cost that is not one of mesos, merets and an item");
                cost = mesos ? new(ServerCostKind.Mesos, 0, Long(c, "mesos", 1), by)
                    : merets ? new(ServerCostKind.Merets, 0, Long(c, "merets", 1), by)
                    : new(ServerCostKind.Item, Int(c, "item", 1, int.MaxValue), Long(c, "count", 1), by);
            }
            return new(IdOf(o), Seen(o, "text", WindowLimits.ShortText), Bool(o, "on", true), Text(o, "why", WindowLimits.LongText),
                Text(o, "ask", WindowLimits.LongText), cost);
        }
    }

    static List<ServerItem> Items(JsonObject o, bool needed = false)
    {
        var items = new List<ServerItem>();
        foreach (var i in Objects(o, "items", WindowLimits.ItemsEach, needed))
            items.Add(new(Int(i, "item", 1, int.MaxValue), i["rank"] is null ? 1 : Int(i, "rank", 1, 6), i["count"] is null ? 1 : Int(i, "count", 1, int.MaxValue)));
        return items;
    }

    static ServerPicture Picture(JsonObject o, bool needed = false)
    {
        if (o["picture"] is null) return needed ? throw Bad("a picture that names none") : null;
        var p = o["picture"] as JsonObject ?? throw Bad("a picture that is no object");
        if (p["item"] != null) return new(Item: Int(p, "item", 1, int.MaxValue));
        if (p["npc"] != null) return new(Npc: Int(p, "npc", 1, int.MaxValue));
        if (p["sign"] is { } sign)
            return new(Sign: String(sign) switch
            {
                "quest" => ServerSign.Quest,
                "done" => ServerSign.Done,
                "gift" => ServerSign.Gift,
                "mesos" => ServerSign.Mesos,
                "merets" => ServerSign.Merets,
                "star" => ServerSign.Star,
                "lock" => ServerSign.Lock,
                "clock" => ServerSign.Clock,
                null => throw Bad("a sign that is no name"),
                _ => ServerSign.None,
            });
        if (p["pack"] is { } pack) return new(Pack: PackPath(String(pack)));
        return new();
    }

    /// <summary>The path of a pack's picture: plain names with single slashes between them, so it cannot leave the pack's folder.</summary>
    internal static string PackPath(string path)
    {
        if (string.IsNullOrEmpty(path) || path.Length > WindowLimits.PackPath) throw Bad("a picture of a pack without a fitting name");
        foreach (string name in path.Split('/'))
            if (name.Length == 0 || name[0] == '.' || !name.All(IsNameLetter)) throw Bad("a picture of a pack without a fitting name");
        return path;
    }

    static bool IsNameLetter(char c) => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '-' or '.';

    internal static ServerText Text(JsonObject o, string field, int most, bool needed = false) =>
        o[field] is { } node ? Text(node, most) : needed ? throw Bad($"no {field} where one is needed") : null;

    // a text by which the player knows what a window, a tab, an option or a button is
    static ServerText Seen(JsonObject o, string field, int most) =>
        Text(o, field, most, needed: true) is var text && text is ServerText.Plain { Value: var plain } && Blank(plain) ? throw Bad($"a {field} with nothing to see") : text;

    /// <summary>Whether nothing of a text can be seen: spaces, characters without a width, and the letters that are drawn as nothing.</summary>
    static bool Blank(string text)
    {
        foreach (var rune in text.EnumerateRunes())
            if (!Rune.IsWhiteSpace(rune) && rune.Value is not (0x115F or 0x1160 or 0x2800 or 0x3164 or 0xFFA0)
                && Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.Format or UnicodeCategory.Control or UnicodeCategory.NonSpacingMark or UnicodeCategory.OtherNotAssigned)) return false;
        return true;
    }

    static ServerText Text(JsonNode node, int most)
    {
        if (node is JsonValue) return new ServerText.Plain(Plain(String(node) ?? throw Bad("a text that is none"), most));
        var o = node as JsonObject ?? throw Bad("a text that is none");
        if (o["key"] is { } key)
        {
            string name = Name(key);
            var args = new List<ServerText>();
            foreach (var arg in Array(o, "args", WindowLimits.Args)) args.Add(Text(arg, WindowLimits.LongText));
            return new ServerText.Key(name, args);
        }
        if (o["item"] != null) return new ServerText.Item(Int(o, "item", 1, int.MaxValue));
        if (o["npc"] != null) return new ServerText.Npc(Int(o, "npc", 1, int.MaxValue));
        if (o["map"] != null) return new ServerText.Map(Int(o, "map", 1, int.MaxValue));
        if (o["player"] is { } player)
            return String(player) is { } called && !Blank(called) && !called.Contains('\n') ? new ServerText.Player(Plain(called, Math.Min(most, WindowLimits.ShortText))) : throw Bad("a player without a name");
        if (o["number"] != null) return new ServerText.Number(Long(o, "number", 0));
        if (o["pack"] is { } pack)
            return new ServerText.Pack(Name(pack), Plain(String(o["plain"]) ?? throw Bad("a text of a pack without a plain one"), most));
        throw Bad("a text of a kind this client does not know");
    }

    // a key of the string tables or of a pack
    static string Name(JsonNode node)
    {
        string name = String(node);
        if (string.IsNullOrEmpty(name) || name.Length > WindowLimits.Key || !name.All(c => IsNameLetter(c) || c is >= 'A' and <= 'Z'))
            throw Bad("a key of a text that is none");
        return name;
    }

    static string Plain(string text, int most)
    {
        if (text.Length > most * 2 || WindowLimits.Length(text) > most) throw Bad($"a text over {most} characters");
        int marks = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            var kind = Rune.GetUnicodeCategory(rune);
            if (kind == UnicodeCategory.Control && rune.Value != '\n' || kind is UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator || Turns(rune.Value))
                throw Bad($"the character {rune.Value:X4} in a text");
            // a tower of marks draws over the lines above it, and so over what the client says there
            marks = kind is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark ? marks + 1 : 0;
            if (marks > WindowLimits.Marks) throw Bad("a tower of marks in a text");
        }
        return text;
    }

    /// <summary>Characters that turn the direction of writing.</summary>
    static bool Turns(int c) => c is 0x061C or 0x200E or 0x200F or >= 0x202A and <= 0x202E or >= 0x2066 and <= 0x2069;

    internal static string IdOf(JsonObject o) => String(o["id"]) is { } id && IsId(id) ? id : throw Bad("an id that is none");

    internal static bool IsId(string id) => id.Length is > 0 and <= WindowLimits.Id && id.All(IsNameLetter);

    static string Fresh(string id, HashSet<string> seen) => seen.Add(id) ? id : throw Bad($"the id '{id}' twice");

    internal static string String(JsonNode node) => node is JsonValue v && v.TryGetValue(out string s) ? s : null;

    internal static bool Bool(JsonObject o, string field, bool without) =>
        o[field] is not { } node ? without : node is JsonValue v && v.TryGetValue(out bool b) ? b : throw Bad($"a {field} that is neither true nor false");

    // a number made in memory (the client's own window) is taken only as the type it was made with, one that was read as any
    static bool Whole(JsonValue v, out long n)
    {
        if (v.TryGetValue(out n)) return true;
        bool whole = v.TryGetValue(out int i);
        n = i;
        return whole;
    }

    static long Long(JsonObject o, string field, long least) => Long(o, field, least, WindowLimits.Most);

    internal static int Int(JsonObject o, string field, int least, int most) => (int) Long(o, field, least, most);

    internal static long Long(JsonObject o, string field, long least, long most) =>
        o[field] is JsonValue v && Whole(v, out long n) && n >= least && n <= most ? n
            : throw Bad(string.Create(CultureInfo.InvariantCulture, $"a {field} that is no whole number from {least} to {most}"));

    internal static IEnumerable<JsonNode> Array(JsonObject o, string field, int most, bool needed = false)
    {
        if (o[field] is not { } node) return needed ? throw Bad($"no {field} where they are needed") : [];
        var array = node as JsonArray ?? throw Bad($"{field} that are no list");
        return array.Count <= most ? array : throw Bad($"{array.Count} {field}");
    }

    internal static IEnumerable<JsonObject> Objects(JsonObject o, string field, int most, bool needed = false)
    {
        foreach (var node in Array(o, field, most, needed)) yield return node as JsonObject ?? throw Bad($"{field} that are no objects");
    }
}
