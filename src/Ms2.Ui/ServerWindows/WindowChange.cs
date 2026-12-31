using System.Text.Json.Nodes;

namespace Ms2.Ui.ServerWindows;

/// <summary>Makes a change of the server in the tree of a window (docs/server-windows.md, "The exchange"). It throws when the change
/// names something that is not there; the tree is of no use then.</summary>
static class WindowChange
{
    /// <summary>Stands before the id of a number or choice whose value the server set.</summary>
    public const char ValueMark = '=';

    /// <param name="came">Takes the address of every part and row whose countdown starts anew, and the marked id of every value set.</param>
    public static void Make(JsonObject window, JsonObject change, List<string> came)
    {
        foreach (var node in Each(change, "remove"))
        {
            string address = WindowReader.String(node) ?? throw WindowReader.Bad("a change that removes no address");
            var (holder, at) = Find(window, address);
            string gone = WindowReader.String(holder[at]!["id"]);
            holder.RemoveAt(at);
            if (ReferenceEquals(holder, window["tabs"]) && WindowReader.String(window["tab"]) == gone) window.Remove("tab");
        }
        foreach (var node in Each(change, "set"))
        {
            var set = node as JsonObject ?? throw WindowReader.Bad("a change that sets nothing");
            string address = WindowReader.String(set["id"]) ?? throw WindowReader.Bad("a change that sets no address");
            Set(window, address, set, came);
        }
        foreach (var node in Each(change, "add"))
        {
            var add = node as JsonObject ?? throw WindowReader.Bad("a change that adds nothing");
            string to = WindowReader.String(add["to"]) ?? throw WindowReader.Bad("a change that adds to no address");
            var (holder, at) = to.Contains('/') ? throw WindowReader.Bad("a row added to a row") : Find(window, to);
            var rows = holder[at]!["rows"] as JsonArray ?? throw WindowReader.Bad("a row added to a part without rows");
            var row = add["row"] as JsonObject ?? throw WindowReader.Bad("a change that adds no row");
            int place = rows.Count;
            if (add["at"] is { } given && !(given is JsonValue v && v.TryGetValue(out place) && place >= 0 && place <= rows.Count))
                throw WindowReader.Bad("a row added at a place that is not there");
            add.Remove("row");
            rows.Insert(place, row);
            came.Add(to + "/" + WindowReader.IdOf(row));
        }
    }

    static void Set(JsonObject window, string address, JsonObject set, List<string> came)
    {
        JsonObject target;
        string only = null;
        if (address == WindowDescription.WindowName) (target, only) = (window, "title");
        else if (address == WindowDescription.FootName) (target, only) = (window, "buttons");
        else
        {
            var (holder, at) = Find(window, address);
            target = holder[at]!.AsObject();
            if (ReferenceEquals(holder, window["tabs"])) only = "title";
            else if (set.ContainsKey("part")) throw WindowReader.Bad("a change of a part's kind");
        }
        foreach (var (name, value) in set.ToArray())
        {
            if (name == "id" || only != null && name != only) continue;
            set.Remove(name);       // a node has one parent
            string field = address == WindowDescription.FootName ? WindowDescription.FootName : name;
            if (value == null) target.Remove(field);
            else target[field] = value;
            if (only != null) continue;
            if (name is "seconds" or "rows") came.Add(address);
            else if (name == "value") came.Add(ValueMark + address);
        }
    }

    /// <summary>The list an address stands in and its place there: a tab, a part of the window or of a tab, or a row of one.</summary>
    static (JsonArray Holder, int At) Find(JsonObject window, string address)
    {
        int slash = address.IndexOf('/');
        string id = slash < 0 ? address : address[..slash];
        var found = In(window["tabs"], id) ?? In(window["parts"], id);
        if (found == null && window["tabs"] is JsonArray tabs)
            foreach (var tab in tabs)
                if ((found = In(tab!["parts"], id)) != null) break;
        if (found is not { } part) throw WindowReader.Bad("a change of something that is not there");
        return slash < 0 ? part
            : In(part.Holder[part.At]!["rows"], address[(slash + 1)..]) ?? throw WindowReader.Bad("a change of a row that is not there");
    }

    static (JsonArray Holder, int At)? In(JsonNode list, string id)
    {
        if (list is not JsonArray array) return null;
        for (int i = 0; i < array.Count; i++)
            if (array[i] is JsonObject o && WindowReader.String(o["id"]) == id) return (array, i);
        return null;
    }

    static IEnumerable<JsonNode> Each(JsonObject change, string field) =>
        change[field] is not { } node ? [] : (node as JsonArray ?? throw WindowReader.Bad($"a change whose {field} is no list")).ToArray();

    /// <summary>The bytes of the tree as this client would write it: an unescaped letter may count more than the server's.</summary>
    public static int Size(JsonObject tree) => System.Text.Encoding.UTF8.GetByteCount(tree.ToJsonString(Plain));

    static readonly System.Text.Json.JsonSerializerOptions Plain = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
}
