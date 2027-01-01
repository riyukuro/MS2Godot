using System.Text;
using System.Text.Json;
using System.Xml;

namespace Ms2.Formats.Pack;

/// <summary>
/// One change of a server data pack to one of the game's tables (docs/server-data.md, "Row changes"): it sets attributes of rows, adds a
/// row or takes rows out. <see cref="RowTable"/> applies them.
/// </summary>
public sealed class RowChange
{
    public enum Change { Set, Add, Remove }

    /// <summary>Its place among the changes of the pack.</summary>
    public int Order { get; private set; }
    /// <summary>The entry of the Xml archive, with one <c>*</c> at most for a folder.</summary>
    public string File { get; private set; }
    public Change What { get; private set; }
    /// <summary>The changed rows' path, or the text of the added row.</summary>
    public string Text => path ?? Encoding.UTF8.GetString(Row);
    string path;
    /// <summary>The change is for every row its path fits.</summary>
    public bool All { get; private set; }

    internal RowPath Path, In, Before, After;
    /// <summary>What <see cref="Change.Set"/> writes: the attribute's name and its value as it stands between the quotes, null to take it away.</summary>
    internal (byte[] Name, byte[] Value)[] To;
    /// <summary>The added row, and the step that names a row of the game it takes the place of (null: it never does).</summary>
    internal byte[] Row;
    internal RowPath.Step Same;

    internal int Star => File.IndexOf('*');

    public override string ToString() => $"{File}: {What.ToString().ToLowerInvariant()} {(Text.Length > 200 ? Text[..200] + "..." : Text)}";

    /// <summary>One copy of each short text of a row file: a pack repeats the same few names in every one of its changes.</summary>
    internal sealed class Words
    {
        readonly HashSet<string> texts = new(StringComparer.Ordinal);
        readonly Dictionary<string, byte[]> names = new(StringComparer.Ordinal);

        public string One(string text)
        {
            if (text == null || text.Length > ServerPackRules.MaxPath) return text;
            if (texts.TryGetValue(text, out var one)) return one;
            texts.Add(text);
            return text;
        }

        /// <summary>The bytes of an attribute's name; no one writes to them.</summary>
        public byte[] Name(string name) => names.TryGetValue(name, out var bytes) ? bytes : names[name] = Encoding.UTF8.GetBytes(name);
    }

    /// <summary>The changes of one row file, put behind <paramref name="all"/>. <paramref name="odd"/> is told of fields it does not know.</summary>
    /// <exception cref="ServerPackException">The file breaks a rule.</exception>
    public static void Parse(string name, ReadOnlyMemory<byte> json, List<RowChange> all, Action<string> odd = null)
    {
        int at = -1;
        var words = new Words();
        json = json[ServerPackRules.Mark(json.Span)..];
        try
        {
            // one change after the other: a document of the whole file takes many times the file's size
            var r = new Utf8JsonReader(json.Span, new JsonReaderOptions { MaxDepth = 8 });
            bool found = false;
            if (r.Read() && r.TokenType == JsonTokenType.StartObject)
                while (r.Read() && r.TokenType == JsonTokenType.PropertyName)
                {
                    bool changes = r.ValueTextEquals("changes"u8);
                    r.Read();
                    if (!changes) { r.Skip(); continue; }
                    if (found) throw new FormatException("\"changes\" comes twice");
                    if (r.TokenType != JsonTokenType.StartArray) break;
                    found = true;
                    while (r.Read() && r.TokenType != JsonTokenType.EndArray)
                    {
                        at++;
                        if (all.Count >= ServerPackRules.MaxChanges) throw new ServerPackException($"more than {ServerPackRules.MaxChanges} row changes");
                        int from = (int)r.TokenStartIndex;
                        r.Skip();
                        int length = (int)r.BytesConsumed - from;
                        if (length > ServerPackRules.MaxRowChange) throw new FormatException($"a change of {length} bytes; at most {ServerPackRules.MaxRowChange}");
                        using var row = JsonDocument.Parse(json.Slice(from, length), new JsonDocumentOptions { MaxDepth = 8 });
                        all.Add(Read(row.RootElement, all.Count, words, odd == null ? null : field => odd($"{name}: change {at + 1}: \"{field}\" is not known")));
                    }
                    at = -1;
                }
            if (!found) throw new FormatException("\"changes\" is missing or of another kind");
            r.Read();       // something behind the end
        }
        // a lone half of a surrogate pair is an InvalidOperationException
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or XmlException or ServerPackException)
        {
            throw new ServerPackException(at < 0 ? $"{name}: {e.Message}" : $"{name}: change {at + 1}: {e.Message}", e);
        }
    }

    static JsonElement Member(JsonElement of, string name, JsonValueKind kind) =>
        of.ValueKind == JsonValueKind.Object && of.TryGetProperty(name, out var v) && v.ValueKind == kind ? v : throw new FormatException($"\"{name}\" is missing or of another kind");

    static string Word(JsonElement of, string name) => !of.TryGetProperty(name, out var v) ? null
        : v.ValueKind == JsonValueKind.String ? v.GetString() : throw new FormatException($"\"{name}\" is not a text");

    static RowChange Read(JsonElement row, int order, Words words, Action<string> odd)
    {
        var c = new RowChange { Order = order, File = words.One(Member(row, "file", JsonValueKind.String).GetString()) };
        if (FileFault(c.File) is { } fault) throw new FormatException($"\"{c.File}\" is no table: {fault}");
        string set = Word(row, "set"), add = Word(row, "add"), remove = Word(row, "remove");
        if ((set != null ? 1 : 0) + (add != null ? 1 : 0) + (remove != null ? 1 : 0) != 1) throw new FormatException("it needs one of \"set\", \"add\" and \"remove\"");
        c.path = set ?? remove;
        c.What = set != null ? Change.Set : add != null ? Change.Add : Change.Remove;
        if (add == null) c.Path = RowPath.Parse(c.path, words);
        if (row.TryGetProperty("all", out var every)) c.All = every.ValueKind is JsonValueKind.True or JsonValueKind.False ? every.GetBoolean() : throw new FormatException("\"all\" is not true or false");
        if (set != null) c.To = Values(Member(row, "to", JsonValueKind.Object), words);
        if (add != null) c.ReadAdded(row, add, words);
        if (odd != null)
            foreach (var field in row.EnumerateObject())
                if (!(field.Name is "file" or "set" or "add" or "remove" || field.Name == "all" && add == null || field.Name == "to" && set != null
                    || field.Name is "key" or "in" or "before" or "after" && add != null)) odd(field.Name);
        return c;
    }

    /// <summary>What is wrong with the name of a table, or null.</summary>
    static string FileFault(string file)
    {
        int star = file.IndexOf('*');
        if (star >= 0)
        {
            if (file.IndexOf('*', star + 1) >= 0) return "it has more than one *";
            if (star > 0 && file[star - 1] != '/' || star + 1 >= file.Length || file[star + 1] != '/') return "the * stands for a whole folder";
            file = file.Replace('*', 'x');
        }
        return ServerPackRules.PathFault(file) ?? (file.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ? null : "it does not end in .xml");
    }

    static (byte[], byte[])[] Values(JsonElement to, Words words)
    {
        var values = new Dictionary<string, byte[]>();
        foreach (var v in to.EnumerateObject())
        {
            if (v.Name.Length == 0) throw new FormatException("an attribute has no name");
            XmlConvert.VerifyNCName(v.Name);
            if (v.Name == "xmlns") throw new FormatException("xmlns can not be changed");
            if (ServerPackRules.NamesAddress(v.Name)) throw new FormatException($"{v.Name} is for a web address, which a pack can not change");
            if (v.Value.ValueKind == JsonValueKind.Null) { values[v.Name] = null; continue; }
            if (v.Value.ValueKind != JsonValueKind.String) throw new FormatException($"the value of {v.Name} is not a text or null");
            string text = XmlConvert.VerifyXmlChars(v.Value.GetString());
            if (ServerPackRules.HasAddress(text)) throw new FormatException($"the value of {v.Name} has a web address in it");
            values[v.Name] = Encoding.UTF8.GetBytes(Quoted(text));
        }
        if (values.Count == 0) throw new FormatException("\"to\" is empty");
        return values.Select(v => (words.Name(v.Key), v.Value)).ToArray();
    }

    /// <summary>A text as it stands between the quotes of an attribute.</summary>
    internal static string Quoted(string text) => text.AsSpan().IndexOfAny("&<>\"'\t\r\n") < 0 ? text
        : new StringBuilder(text).Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("'", "&apos;")
            .Replace("\t", "&#9;").Replace("\r", "&#13;").Replace("\n", "&#10;").ToString();

    void ReadAdded(JsonElement row, string text, Words words)
    {
        if (All) throw new FormatException("\"all\" is for \"set\" and \"remove\"");
        Row = Encoding.UTF8.GetBytes(XmlConvert.VerifyXmlChars(text));
        if (text.Length < 4 || text[0] != '<' || text[^1] != '>' || text[1] is '?' or '!') throw new FormatException("an added row is one element and nothing around it");
        string element = null;
        var texts = new StringBuilder();
        var values = new Dictionary<string, string>();
        using (var x = ServerPackRules.Reader(Row))
            while (x.Read())
            {
                if (x.NodeType is not (XmlNodeType.Element or XmlNodeType.EndElement) && (x.Depth == 0 || x.NodeType is not (XmlNodeType.Text or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace)))
                    throw new FormatException("an added row is one element and nothing around it");
                if (x.Depth > ServerPackRules.MaxXmlDepth) throw new FormatException("an added row is too deep");
                texts.Append(x.Value);
                bool top = x.NodeType == XmlNodeType.Element && x.Depth == 0;
                if (top) element = XmlConvert.VerifyNCName(x.Name);
                while (x.MoveToNextAttribute())
                {
                    if (ServerPackRules.HasAddress(x.Value) || ServerPackRules.NamesAddress(x.Name) && x.Value.Length > 0) throw new FormatException($"the added row has a web address in it ({x.Name})");
                    if (top) values[x.Name] = x.Value;
                }
            }
        if (ServerPackRules.HasAddress(texts.ToString())) throw new FormatException("the added row has a web address in it");
        var key = Member(row, "key", JsonValueKind.Array).EnumerateArray().Select(k => k.ValueKind == JsonValueKind.String ? k.GetString() : throw new FormatException("\"key\" is a list of names")).ToList();
        if (key.Count > 0)
        {
            foreach (string always in (string[])["feature", "locale"]) if (!key.Contains(always)) key.Add(always);
            if (key.Count > RowPath.MaxConditions) throw new FormatException("\"key\" has too many names");
            Same = new RowPath.Step(words.One(element), key.Distinct().Select(k => values.TryGetValue(k, out var v) ? new RowPath.Condition(words.One(k), RowPath.Test.Equal, words.One(v))
                : k is "feature" or "locale" ? new RowPath.Condition(words.One(k), RowPath.Test.HasNot, null) : throw new FormatException($"the added row has no {k}")), 0);
        }
        if (Word(row, "in") is { } parent) In = RowPath.Parse(parent, words);
        if (Word(row, "before") is { } before) Before = RowPath.Parse(before, words);
        if (Word(row, "after") is { } after) After = RowPath.Parse(after, words);
        if (Before != null && After != null) throw new FormatException("\"before\" and \"after\" can not both be there");
        if ((Before ?? After) is { } beside && beside.Steps.Length != (In?.Steps.Length ?? 0) + 1) throw new FormatException("the row to stand before or after is not in the same parent");
    }
}

/// <summary>The name of rows in a table: elements from the root's children down with their conditions, a small part of XPath.</summary>
sealed class RowPath
{
    internal const int MaxLength = 4096, MaxSteps = 16, MaxConditions = 16;

    internal enum Test { Equal, Has, HasNot }

    internal readonly record struct Condition(string Name, Test Test, string Value);

    /// <summary>One element with its conditions, by name so that two spellings of one step are one; <paramref name="Nth"/> 0: any.</summary>
    internal sealed class Step(string element, IEnumerable<Condition> conditions, int nth)
    {
        public readonly string Element = element;
        public readonly Condition[] Conditions = conditions.OrderBy(c => c.Name, StringComparer.Ordinal).ToArray();
        public readonly int Nth = nth;
    }

    public readonly Step[] Steps;

    RowPath(Step[] steps) => Steps = steps;

    /// <exception cref="FormatException"/>
    public static RowPath Parse(string s, RowChange.Words words)
    {
        if (s.Length is 0 or > MaxLength) throw new FormatException("a row's name is empty or too long");
        var steps = new List<Step>();
        int at = 0;
        FormatException Bad(string why) => new($"{why} at {at + 1} of \"{(s.Length > 200 ? s[..200] + "..." : s)}\"");
        string Name()
        {
            int from = at;
            while (at < s.Length && !(s[at] is '/' or '[' or ']' or '=' or ')' or '(' or '\'' or '"' or '@' || char.IsWhiteSpace(s[at]))) at++;
            try { return XmlConvert.VerifyNCName(s[from..at]); }
            catch (Exception e) when (e is XmlException or ArgumentException) { at = from; throw Bad("a name is missing"); }
        }
        bool Take(string word)
        {
            if (string.CompareOrdinal(s, at, word, 0, word.Length) != 0) return false;
            at += word.Length;
            return true;
        }
        while (true)
        {
            if (steps.Count == MaxSteps) throw Bad("too many parts");
            string element = Name();
            var conditions = new List<Condition>();
            int nth = 0;
            while (Take("["))
            {
                if (at < s.Length && char.IsAsciiDigit(s[at]))
                {
                    if (nth != 0) throw Bad("a second number");
                    int from = at;
                    while (at < s.Length && char.IsAsciiDigit(s[at])) at++;
                    if (at - from > 7 || (nth = int.Parse(s.AsSpan(from, at - from))) == 0) throw Bad("a number out of range");
                }
                else
                {
                    if (conditions.Count == MaxConditions) throw Bad("too many conditions");
                    bool not = Take("not(");
                    if (!Take("@")) throw Bad("only [@name='value'], [@name], [not(@name)] and [number] are known; something else");
                    string name = words.One(Name());
                    if (conditions.Exists(c => c.Name == name)) throw Bad($"a second condition for {name}");
                    if (not) { if (!Take(")")) throw Bad("a ) is missing"); conditions.Add(new(name, Test.HasNot, null)); }
                    else if (Take("=")) conditions.Add(new(name, Test.Equal, words.One(Value())));
                    else conditions.Add(new(name, Test.Has, null));
                }
                if (!Take("]")) throw Bad("a ] is missing");
            }
            steps.Add(new Step(words.One(element), conditions, nth));
            if (at == s.Length) return new RowPath(steps.ToArray());
            if (!Take("/")) throw Bad("a / is missing");
        }

        // between ' or "; the same quote twice stands for one of it
        string Value()
        {
            if (at >= s.Length || s[at] is not ('\'' or '"')) throw Bad("a value in quotes is missing");
            char quote = s[at++];
            var text = new StringBuilder();
            while (true)
            {
                int end = s.IndexOf(quote, at);
                if (end < 0) throw Bad("a quote is missing");
                text.Append(s, at, end - at);
                at = end + 1;
                if (at >= s.Length || s[at] != quote) return text.ToString();
                text.Append(quote);
                at++;
            }
        }
    }

    /// <summary>The value between the quotes of a condition.</summary>
    internal static string Quote(string value) => value.Contains('\'') ? '"' + value.Replace("\"", "\"\"") + '"' : '\'' + value + '\'';
}
