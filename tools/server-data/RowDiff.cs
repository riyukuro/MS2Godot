using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Xml;
using Ms2.Formats.Pack;

namespace ServerData;

/// <summary>
/// The row changes that make one version of a table from another. A row is named by the attributes that tell it from its neighbours in the
/// first version, its number among them where none do. A row that moved is taken out and added again.
/// </summary>
sealed class RowDiff
{
    /// <summary>One element of a table. Comments are left out, and blanks between elements: no reader of the game's tables sees them.</summary>
    internal sealed class Node
    {
        public string Element;
        public (string Name, string Value)[] Values;
        public readonly List<Node> Children = [];
        /// <summary>The text directly in it, with <see cref="Child"/> where a child stands; a part between two of them is empty when it is blank, and so is the whole.</summary>
        public string Text = "";
        /// <summary>Equal for equal rows, whatever the order of their attributes.</summary>
        public ulong Hash;

        public string this[string name] { get { foreach (var v in Values) if (v.Name == name) return v.Value; return null; } }
    }

    const char Child = '\u0001';        // never in an XML text
    const int MaxDepth = 256;

    /// <summary>Changes that only make sense together, as fields of the row file.</summary>
    sealed record Group(string Row, params Change[] Of);

    sealed record Change(string What, string Text)
    {
        public List<(string Name, string Value)> To;
        public string[] Key;
        public string In, Before;
    }

    readonly string table;
    readonly List<Group> groups = [];
    readonly List<string> lost = [];

    /// <summary>The changes, each the text of one object of a row file.</summary>
    public readonly List<string> Changes = [];
    /// <summary>What the changes do not carry, a line for each.</summary>
    public IReadOnlyList<string> Lost => lost;

    RowDiff(string table) => this.table = table;

    public static RowDiff Of(string table, byte[] before, byte[] after)
    {
        var d = new RowDiff(table);
        if (!RowTable.Readable(before, out var fault)) { d.lost.Add("the game's table can not be changed by rows: " + fault); return d; }
        Node a, b;
        try { a = Load(before); }
        catch (Exception e) when (e is XmlException or DecoderFallbackException) { d.lost.Add("the game's table is no whole XML file: " + e.Message); return d; }
        try { b = Load(after); }
        catch (Exception e) when (e is XmlException or DecoderFallbackException) { d.lost.Add("the changed table is no whole XML file: " + e.Message); return d; }
        if (a.Element != b.Element) { d.lost.Add($"its outermost element is {b.Element}, not {a.Element}"); return d; }
        if (a.Hash == b.Hash) return d;
        if (!SameValues(a, b)) d.lost.Add("the attributes of its outermost element");
        if (a.Text != b.Text && (a.Text.Replace(Child.ToString(), "") != b.Text.Replace(Child.ToString(), ""))) d.lost.Add("the text of its outermost element");
        d.Rows(a, b, null, 1);
        d.Prove(before, b);
        return d;
    }

    // ------------------------------------------------------------------ reading

    internal static Node Load(byte[] table)
    {
        using var x = ServerPackRules.Reader(table);
        var open = new Stack<(Node Node, StringBuilder Text)>();
        Node root = null;
        while (x.Read())
            switch (x.NodeType)
            {
                case XmlNodeType.Element:
                    if (open.Count == MaxDepth) throw new XmlException($"more than {MaxDepth} elements in each other");
                    var n = new Node { Element = x.Name };
                    bool empty = x.IsEmptyElement;
                    n.Values = new (string, string)[x.AttributeCount];
                    for (int i = 0; x.MoveToNextAttribute(); i++) n.Values[i] = (x.Name, x.Value);
                    if (open.TryPeek(out var parent)) { parent.Node.Children.Add(n); parent.Text.Append(Child); }
                    else root = n;
                    if (empty) Seal(n, ""); else open.Push((n, new()));
                    break;
                case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace when open.Count > 0:
                    open.Peek().Text.Append(x.Value);
                    break;
                case XmlNodeType.EndElement:
                    var (done, text) = open.Pop();
                    Seal(done, text.ToString());
                    break;
            }
        return root;
    }

    static void Seal(Node n, string text)
    {
        if (!Blank(text.Replace(Child.ToString(), ""))) n.Text = string.Join(Child, text.Split(Child).Select(part => Blank(part) ? "" : part));
        ulong values = 0;
        foreach (var (name, value) in n.Values) values += Mix(Of(name), Of(value));         // a sum: their order says nothing
        ulong h = Mix(Mix(Of(n.Element), values), Of(n.Text));
        foreach (var c in n.Children) h = Mix(h, c.Hash);
        n.Hash = h;
        static bool Blank(string s) => s.All(XmlConvert.IsWhitespaceChar);
        static ulong Of(string s) { ulong h = 14695981039346656037; foreach (char c in s) h = (h ^ c) * 1099511628211; return h; }
        static ulong Mix(ulong a, ulong b) { ulong h = (a ^ (b + 0x9e3779b97f4a7c15 + (a << 6) + (a >> 2))) * 0xff51afd7ed558ccd; return h ^ (h >> 33); }
    }

    static bool SameValues(Node a, Node b) => a.Values.Length == b.Values.Length && a.Values.All(v => b[v.Name] == v.Value);

    // ------------------------------------------------------------------ names of rows

    static readonly string[] Identity = ["id", "code", "key", "index"], Next = ["level", "grade", "rank", "feature", "locale"];
    const int LongestName = 100, MostNames = 8;

    /// <summary>The rows of one element name in one parent, told apart by their attributes one after the other until each stands alone.</summary>
    sealed class Family
    {
        public readonly List<string> Names = [];
        readonly List<Dictionary<(int, string), int>> levels = [];
        readonly List<int> count = [0];         // rows of the first version in each group
        readonly int least;                     // an attribute that is the row's id always counts

        public Family(List<Node> before)
        {
            var at = new int[before.Count];
            count[0] = before.Count;
            string id = Array.Find(Identity, name => before.Exists(r => r[name] != null));
            var names = Identity.Concat(Next).Concat(before.SelectMany(r => r.Values).Select(v => v.Name)).Distinct().ToList();
            foreach (string name in names)
            {
                if (Names.Count == MostNames) break;
                bool first = name == id;
                if (!first && !count.Exists(c => c > 1)) { if (id == null || least > 0 || names.IndexOf(name) > names.IndexOf(id)) break; continue; }
                if (before.Exists(r => r[name] is { } v && v.Length > LongestName)) continue;
                var level = new Dictionary<(int, string), int>();
                var to = new int[before.Count];
                var counts = new List<int>(count);
                for (int i = 0; i < before.Count; i++)
                {
                    if (!first && count[at[i]] < 2) { to[i] = at[i]; continue; }
                    var key = (at[i], before[i][name] ?? None);
                    if (!level.TryGetValue(key, out int g)) { level[key] = g = counts.Count; counts.Add(0); }
                    counts[g]++;
                    to[i] = g;
                }
                if (!first && level.Count == level.Keys.Select(k => k.Item1).Distinct().Count()) continue;      // it tells no two rows apart
                Names.Add(name);
                levels.Add(level);
                count.Clear(); count.AddRange(counts);
                at = to;
                if (first) least = Names.Count;
            }
        }

        const string None = "\0";

        /// <summary>The group of a row and how many of <see cref="Names"/> it took to get there; -1 when the first version has no such row.</summary>
        public int Find(Node row, out int names)
        {
            int g = 0;
            for (names = 0; names < levels.Count; names++)
            {
                if (names >= least && count[g] == 1) return g;
                if (!levels[names].TryGetValue((g, row[Names[names]] ?? None), out g)) { names++; return -1; }
            }
            return g;
        }

        public int Count(int group) => count[group];
    }

    static string Step(Node row, Family f, int names, int nth) => row.Element
        + string.Concat(f.Names.Take(names).Select(n => row[n] is { } v ? $"[@{n}={RowPath.Quote(v)}]" : $"[not(@{n})]")) + (nth > 0 ? $"[{nth}]" : "");

    /// <summary>The step of each row in one parent's name for it, and the rows that share a group.</summary>
    static (Dictionary<string, Family> Families, string[] Steps, Dictionary<(string, int), List<int>> Members) Steps(Node parent)
    {
        var families = new Dictionary<string, Family>();
        foreach (var g in parent.Children.GroupBy(r => r.Element)) families[g.Key] = new Family(g.ToList());
        var steps = new string[parent.Children.Count];
        var members = new Dictionary<(string, int), List<int>>();
        for (int i = 0; i < steps.Length; i++)
        {
            var row = parent.Children[i];
            var f = families[row.Element];
            int g = f.Find(row, out int names);
            if (!members.TryGetValue((row.Element, g), out var same)) members[(row.Element, g)] = same = [];
            same.Add(i);
            steps[i] = Step(row, f, names, f.Count(g) > 1 ? same.Count : 0);
        }
        return (families, steps, members);
    }

    /// <summary>The outermost rows that <paramref name="fits"/>, each with its name for a row change and its own text.</summary>
    internal static IEnumerable<(string Name, Node Row)> Named(Node parent, Predicate<Node> fits, string at = null, int depth = 1)
    {
        if (depth > RowPath.MaxSteps || !Holds(parent, fits)) yield break;
        var steps = Steps(parent).Steps;
        for (int i = 0; i < steps.Length; i++)
        {
            string name = at == null ? steps[i] : at + "/" + steps[i];
            if (fits(parent.Children[i])) yield return (name, parent.Children[i]);
            else foreach (var inner in Named(parent.Children[i], fits, name, depth + 1)) yield return inner;
        }
    }

    static bool Holds(Node parent, Predicate<Node> fits) => parent.Children.Exists(c => fits(c) || Holds(c, fits));

    // ------------------------------------------------------------------ comparing

    void Rows(Node before, Node after, string parent, int depth)
    {
        string At(string step) => parent == null ? step : parent + "/" + step;
        var (families, steps, members) = Steps(before);

        // which row of the first version each row of the second one is: equal ones first, the others of a group in their order
        var from = Enumerable.Repeat(-1, after.Children.Count).ToArray();
        var keys = new string[from.Length][];
        foreach (var group in after.Children.Select((row, i) => (row, i)).GroupBy(r =>
        {
            if (!families.TryGetValue(r.row.Element, out var f)) return (r.row.Element, -1);
            int g = f.Find(r.row, out int names);
            if (g < 0) keys[r.i] = f.Names.Take(names).ToArray();
            return (r.row.Element, g);
        }))
        {
            if (!members.TryGetValue(group.Key, out var same)) continue;
            var left = new LinkedList<int>(same);
            var equal = same.GroupBy(i => before.Children[i].Hash).ToDictionary(g => g.Key, g => new Queue<int>(g));
            var taken = new HashSet<int>();
            foreach (var (row, i) in group)
                if (equal.TryGetValue(row.Hash, out var q) && q.TryDequeue(out int b)) { from[i] = b; taken.Add(b); }
            var rest = new Queue<int>(left.Where(b => !taken.Contains(b)));
            foreach (var (_, i) in group) if (from[i] < 0 && rest.TryDequeue(out int b)) from[i] = b;
        }

        // the rows that stay where they are; of the others the first version's is taken out and the second one's added
        var stays = Longest(from);
        for (int i = 0; i < from.Length; i++)
            if (stays[i] && !Changeable(before.Children[from[i]], after.Children[i], depth)) stays[i] = false;
        var kept = new HashSet<int>();
        for (int i = 0; i < from.Length; i++) if (stays[i]) kept.Add(from[i]);

        var partner = new HashSet<int>(from);
        for (int b = 0; b < steps.Length; b++)
            if (!partner.Contains(b)) groups.Add(new(At(steps[b]), new Change("remove", At(steps[b]))));

        var once = after.Children.Select((row, i) => keys[i] == null ? null : KeyOf(row, keys[i])).Where(k => k != null).GroupBy(k => k).Where(g => g.Count() == 1).Select(g => g.Key).ToHashSet();
        var next = new string[from.Length];
        for (int i = from.Length - 1, n = -1; i >= 0; i--)
        {
            next[i] = n < 0 ? null : At(steps[from[n]]);
            if (stays[i]) n = i;
        }
        for (int i = 0; i < from.Length; i++)
        {
            var row = after.Children[i];
            if (stays[i]) { Kept(before.Children[from[i]], row, At(steps[from[i]]), depth); continue; }
            var key = keys[i] is { } names && KeyOf(row, names) is { } k && once.Contains(k) ? names.Where(n => row[n] != null).ToArray() : [];
            var add = new Change("add", Written(row)) { Key = key, In = parent, Before = next[i] };
            if (from[i] < 0) groups.Add(new(Tag(row), add));
            else groups.Add(new(At(steps[from[i]]), new Change("remove", At(steps[from[i]])), add));
        }
    }

    /// <summary>What an added row is known by, null when it lacks one of the attributes.</summary>
    static string KeyOf(Node row, string[] names)
    {
        if (names.Length == 0 || names.Any(n => row[n] == null && n is not ("feature" or "locale")) || !names.Any(n => row[n] != null)) return null;
        return row.Element + string.Concat(names.Append("feature").Append("locale").Distinct().Select(n => "\0" + n + "\0" + (row[n] ?? "\0")));
    }

    static bool Changeable(Node a, Node b, int depth)
    {
        if (a.Hash == b.Hash) return true;
        if (a.Text != b.Text) return false;
        return depth < RowPath.MaxSteps || a.Children.Count == b.Children.Count && a.Children.Zip(b.Children).All(c => c.First.Hash == c.Second.Hash);
    }

    void Kept(Node a, Node b, string path, int depth)
    {
        if (a.Hash == b.Hash) return;
        var to = b.Values.Where(v => a[v.Name] != v.Value).ToList();
        to.AddRange(a.Values.Where(v => b[v.Name] == null).Select(v => (v.Name, (string)null)));
        if (to.Count > 0) groups.Add(new(path, new Change("set", path) { To = to }));
        if (depth < RowPath.MaxSteps) Rows(a, b, path, depth + 1);
    }

    /// <summary>Marks the longest run of rows whose partners rise.</summary>
    static bool[] Longest(int[] from)
    {
        var ends = new List<int>();             // for each length, the row that ends a run of it with the smallest partner
        var back = new int[from.Length];
        for (int i = 0; i < from.Length; i++)
        {
            if (from[i] < 0) continue;
            int lo = 0, hi = ends.Count;
            while (lo < hi) { int mid = (lo + hi) / 2; if (from[ends[mid]] < from[i]) lo = mid + 1; else hi = mid; }
            back[i] = lo > 0 ? ends[lo - 1] : -1;
            if (lo == ends.Count) ends.Add(i); else ends[lo] = i;
        }
        var stays = new bool[from.Length];
        for (int i = ends.Count > 0 ? ends[^1] : -1; i >= 0; i = back[i]) stays[i] = true;
        return stays;
    }

    static string Tag(Node row)
    {
        string tag = $"<{row.Element}{string.Concat(row.Values.Select(v => $" {v.Name}=\"{RowChange.Quoted(v.Value)}\""))}>";
        return tag.Length > 200 ? tag[..200] + "..." : tag;
    }

    internal static string Written(Node row)
    {
        var s = new StringBuilder();
        Write(row);
        return s.ToString();
        void Write(Node n)
        {
            s.Append('<').Append(n.Element);
            foreach (var (name, value) in n.Values) s.Append(' ').Append(name).Append("=\"").Append(RowChange.Quoted(value)).Append('"');
            if (n.Children.Count == 0 && n.Text.Length == 0) { s.Append(" />"); return; }
            s.Append('>');
            if (n.Text.Length == 0) foreach (var c in n.Children) Write(c);
            else
            {
                var parts = n.Text.Split(Child);
                for (int i = 0; i < parts.Length; i++)
                {
                    if (i > 0) Write(n.Children[i - 1]);
                    s.Append(RowChange.Quoted(parts[i]));
                }
            }
            s.Append("</").Append(n.Element).Append('>');
        }
    }

    // ------------------------------------------------------------------ the result

    static readonly JsonWriterOptions written = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    string Json(Change c)
    {
        var to = new MemoryStream();
        using (var w = new Utf8JsonWriter(to, written))
        {
            w.WriteStartObject();
            w.WriteString("file", table);
            w.WriteString(c.What, c.Text);
            if (c.To != null)
            {
                w.WriteStartObject("to");
                foreach (var (name, value) in c.To) w.WriteString(name, value);
                w.WriteEndObject();
            }
            if (c.Key != null)
            {
                w.WriteStartArray("key");
                foreach (string k in c.Key) w.WriteStringValue(k);
                w.WriteEndArray();
            }
            if (c.In != null) w.WriteString("in", c.In);
            if (c.Before != null) w.WriteString("before", c.Before);
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(to.ToArray());
    }

    static byte[] File(IEnumerable<string> changes) => Encoding.UTF8.GetBytes("{\"changes\":[" + string.Join(",\n", changes) + "]}");

    /// <summary>Keeps the changes that a pack may have, and puts them on the first version to see that the second one comes out.</summary>
    void Prove(byte[] before, Node after)
    {
        var texts = groups.Select(g => g.Of.Select(Json).ToArray()).ToList();
        int known = lost.Count;
        var all = new List<RowChange>();
        try { RowChange.Parse(table, File(texts.SelectMany(t => t)), all); }
        catch (ServerPackException)
        {
            all.Clear();
            for (int i = 0; i < texts.Count; i++)
                try { RowChange.Parse("", File(texts[i]), []); }
                catch (ServerPackException e)
                {
                    lost.Add($"{groups[i].Row}: {e.Message[(e.Message.IndexOf(": ", 2, StringComparison.Ordinal) + 2)..]}");
                    texts[i] = null;
                }
            texts.RemoveAll(t => t == null);
            try { RowChange.Parse(table, File(texts.SelectMany(t => t)), all); }
            catch (ServerPackException e) { lost.Add(e.Message); return; }
        }
        int refused = lost.Count - known;
        if (all.Count > 0)
        {
            var odd = new List<string>();
            byte[] made = RowTable.Apply(before, all, (c, note) => odd.Add($"{c}: {PackLayer.Words(note)}"), out var fault);
            if (fault != null) { lost.Add("the changes do not work: " + fault); return; }
            var result = Load(made);
            var again = new RowDiff(table);
            again.Rows(result, after, null, 1);
            // what a pack may not carry is still missing, and nothing else is
            if (odd.Count > 0 || again.groups.Count > refused) { lost.Add($"its {all.Count} changes do not give the changed table: {odd.Concat(again.groups.Select(g => g.Row)).First()}"); return; }
        }
        Changes.AddRange(texts.SelectMany(t => t));
    }
}
