using System.Buffers;
using System.Text;

namespace Ms2.Formats.Pack;

/// <summary>What became of a <see cref="RowChange"/> that did not do, or not only do, what it says.</summary>
public enum RowNote
{
    /// <summary>The table has no row of that name.</summary>
    NoRow,
    /// <summary>The table has no such parent for the added row.</summary>
    NoParent,
    /// <summary>The row to stand before or after is not there: the added row is the last of its parent.</summary>
    AtTheEnd,
    /// <summary>The name fits several rows, and the change does not say "all".</summary>
    Several,
    /// <summary>The row holds a web address, which a pack can not change.</summary>
    Address,
    /// <summary>Another change took the row out or put another in its place, or a later one adds the same row.</summary>
    Overruled,
}

/// <summary>
/// Applies a pack's row changes to one table of the game (docs/server-data.md, "Row changes"). The table is walked once as bytes and the
/// changed rows are cut into it: what no change names stays byte for byte. All the paths are laid together in one tree, so a table with
/// many rows and many changes costs the sum of the two and not the product; what a pack makes dearer than that runs into <see cref="Budget"/>.
/// </summary>
static class RowTable
{
    /// <summary>Compares a table may take: about a second of them. 60,000 changes of 60,000 rows need less than a fifth.</summary>
    internal const long Budget = 20_000_000;
    /// <summary>What the changes can put into one table, however large it is and they are.</summary>
    internal const long MaxGrowth = 64 << 20;

    /// <summary>What <paramref name="changes"/> can put into <paramref name="table"/>: their own texts, each with its blanks, and for those that
    /// change many rows twice the table's size. So a small pack can not make every table of the game a large one.</summary>
    static long Growth(byte[] table, IReadOnlyList<RowChange> changes)
    {
        long own = 0;
        foreach (var c in changes)
        {
            own += 256 + (c.Row?.Length ?? 0);
            if (c.To != null) foreach (var (name, value) in c.To) own += name.Length + (value?.Length ?? 0) + 4;
        }
        return Math.Min(MaxGrowth, own + Math.Max(2L * table.Length, 256 << 10));
    }

    /// <summary>The table with <paramref name="changes"/> (in the order in which they count) applied, or the array itself when nothing of
    /// it changes. <paramref name="fault"/>: why the whole table stays as it is, else null.</summary>
    public static byte[] Apply(byte[] table, IReadOnlyList<RowChange> changes, Action<RowChange, RowNote> note, out string fault, long budget = Budget)
    {
        note ??= (_, _) => { };
        var walk = new Walk(table, changes, budget);
        if (!walk.Run()) { fault = walk.Fault; return table; }
        return walk.Cut(note, out fault);
    }

    /// <summary>Whether the table can be changed: well-formed XML in UTF-8, without a document type.</summary>
    internal static bool Readable(byte[] table, out string fault)
    {
        var walk = new Walk(table, [], Budget);
        bool good = walk.Run();
        fault = walk.Fault;
        return good;
    }

    enum Role { Row, Parent, Beside }

    /// <summary>A place in the tree of all paths: what is asked of an element that got here, and the steps that go on from it.</summary>
    sealed class Node
    {
        public readonly List<(int Change, Role Role)> Asked = [];
        public readonly List<Shape> Shapes = [];
        public Dictionary<int, Node> Numbered;              // the n-th of those that got here within one parent
    }

    /// <summary>Steps with the same element name and conditions on the same attributes: they differ in the values only, so one look-up finds
    /// the one that fits.</summary>
    sealed class Shape(string signature, byte[] element, (byte[] Name, RowPath.Test Test)[] conditions)
    {
        public readonly string Signature = signature;
        public readonly byte[] Element = element;
        public readonly (byte[] Name, RowPath.Test Test)[] Conditions = conditions;
        public readonly Dictionary<string, Node> ByValue = [];      // strings: their hash is seeded for each run
    }

    /// <summary>An element that a change asked for.</summary>
    sealed class Hit
    {
        public int Blank, Start, NameEnd, TagEnd, End;              // the white space before it, its '<', the end of its name, of its start tag, of it
        public int Slash = -1;                                      // of an element without an end tag
        public Attribute[] Attributes;
        public Hit Parent;
        public int LastBlank = -1, LastStart, LastEnd;              // its last child
        public List<int> Sets;
        public int Taken = -1;                                      // the added row that takes its place
        public bool Removed;
    }

    readonly record struct Attribute(int Name, int NameEnd, int Value, int ValueEnd);

    struct Frame
    {
        public int Name, NameEnd, LastBlank, LastStart, LastEnd;
        public List<Node> Active;
        public Dictionary<Node, int> Counts;
        public Hit Hit;
    }

    readonly record struct Edit(int At, int End, int Phase, int Order, byte[] Text, int Change);

    sealed class Walk
    {
        readonly byte[] b;
        readonly IReadOnlyList<RowChange> changes;
        readonly Node root = new();
        readonly List<Hit>[] rows, parents, besides;                // each change's hits
        long left;
        public string Fault { get; private set; }

        public Walk(byte[] table, IReadOnlyList<RowChange> changes, long budget)
        {
            (b, this.changes, left, most) = (table, changes, budget, Growth(table, changes));
            (rows, parents, besides) = (new List<Hit>[changes.Count], new List<Hit>[changes.Count], new List<Hit>[changes.Count]);
            var shapes = new Dictionary<(Node, string), Shape>();
            for (int i = 0; i < changes.Count; i++)
            {
                var c = changes[i];
                if (c.What != RowChange.Change.Add) { Way(shapes, root, c.Path.Steps).Asked.Add((i, Role.Row)); continue; }
                var parent = c.In == null ? root : Way(shapes, root, c.In.Steps);
                parent.Asked.Add((i, Role.Parent));
                if (c.Same != null) Way(shapes, parent, c.Same).Asked.Add((i, Role.Row));
                if ((c.Before ?? c.After) is { } beside) Way(shapes, root, beside.Steps).Asked.Add((i, Role.Beside));
            }
        }

        static Node Way(Dictionary<(Node, string), Shape> shapes, Node at, params RowPath.Step[] steps)
        {
            foreach (var s in steps)
            {
                string signature = s.Element + string.Concat(s.Conditions.Select(c => c.Test switch { RowPath.Test.Equal => " =", RowPath.Test.Has => " +", _ => " -" } + c.Name));
                if (!shapes.TryGetValue((at, signature), out var shape))
                {
                    shapes[(at, signature)] = shape = new Shape(signature, Encoding.UTF8.GetBytes(s.Element), s.Conditions.Select(c => (Encoding.UTF8.GetBytes(c.Name), c.Test)).ToArray());
                    at.Shapes.Add(shape);
                }
                // no text of XML holds a zero
                string values = string.Join('\0', s.Conditions.Where(c => c.Test == RowPath.Test.Equal).Select(c => c.Value));
                if (!shape.ByValue.TryGetValue(values, out var node)) shape.ByValue[values] = node = new Node();
                if (s.Nth > 0)
                {
                    node.Numbered ??= [];
                    if (!node.Numbered.TryGetValue(s.Nth, out var nth)) node.Numbered[s.Nth] = nth = new Node();
                    node = nth;
                }
                at = node;
            }
            return at;
        }

        bool Bad(string why, int at) { Fault = $"{why} (byte {at})"; return false; }

        static readonly SearchValues<byte> never = SearchValues.Create([0, 1, 2, 3, 4, 5, 6, 7, 8, 11, 12, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31]);

        static bool Blank(byte c) => c is 0x20 or 0x0a or 0x0d or 0x09;
        int PastBlank(int at) { while (at < b.Length && Blank(b[at])) at++; return at; }

        int NameEnd(int at)
        {
            if (at >= b.Length || !(char.IsAsciiLetter((char)b[at]) || b[at] is (byte)'_' or >= 0x80)) return at;
            while (at < b.Length && (char.IsAsciiLetterOrDigit((char)b[at]) || b[at] is (byte)'_' or (byte)'-' or (byte)'.' or >= 0x80)) at++;
            return at;
        }

        ReadOnlySpan<byte> Part(int from, int to) => b.AsSpan(from, to - from);
        ReadOnlySpan<byte> From(int at) => b.AsSpan(at);

        /// <summary>Whether every <c>&amp;</c> in the part begins one of XML's own entities.</summary>
        bool Entities(int from, int to)
        {
            while (true)
            {
                int amp = Part(from, to).IndexOf((byte)'&');
                if (amp < 0) return true;
                from += amp + 1;
                int end = Part(from, to).IndexOf((byte)';');
                if (end < 0 || end > 12 || Entity(Part(from, from + end)) < 0) return false;
                from += end + 1;
            }
        }

        static int Entity(ReadOnlySpan<byte> name)
        {
            if (name.SequenceEqual("amp"u8)) return '&';
            if (name.SequenceEqual("lt"u8)) return '<';
            if (name.SequenceEqual("gt"u8)) return '>';
            if (name.SequenceEqual("quot"u8)) return '"';
            if (name.SequenceEqual("apos"u8)) return '\'';
            if (name.Length < 2 || name[0] != '#') return -1;
            bool hex = name[1] == 'x';
            long code = 0;
            var digits = name[(hex ? 2 : 1)..];
            if (digits.Length == 0) return -1;
            foreach (byte d in digits)
            {
                int v = char.IsAsciiDigit((char)d) ? d - '0' : hex && char.IsAsciiHexDigit((char)d) ? (d | 0x20) - 'a' + 10 : -1;
                if (v < 0 || (code = code * (hex ? 16 : 10) + v) > 0x10ffff) return -1;
            }
            return code is 9 or 10 or 13 or (>= 0x20 and < 0xd800) or (>= 0xe000 and < 0xfffe) or >= 0x10000 ? (int)code : -1;
        }

        /// <summary>An attribute's value as a reader gives it.</summary>
        string Value(in Attribute a)
        {
            var raw = Part(a.Value, a.ValueEnd);
            string text = Encoding.UTF8.GetString(raw);
            if (raw.IndexOfAny("&\t\r\n"u8) < 0) return text;
            text = text.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ');
            if (!text.Contains('&')) return text;
            var plain = new StringBuilder();
            for (int at = 0; ;)
            {
                int amp = text.IndexOf('&', at);
                if (amp < 0) return plain.Append(text, at, text.Length - at).ToString();
                plain.Append(text, at, amp - at);
                int end = text.IndexOf(';', amp);
                plain.Append(char.ConvertFromUtf32(Entity(Encoding.UTF8.GetBytes(text[(amp + 1)..end]))));
                at = end + 1;
            }
        }

        readonly List<Attribute> attributes = [];

        public bool Run()
        {
            int at = b.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xef, 0xbb, 0xbf]) ? 3 : 0, begin = at;
            if (!System.Text.Unicode.Utf8.IsValid(b)) { Fault = "it is not UTF-8"; return false; }
            if (b.AsSpan().IndexOfAny(never) is >= 0 and var odd) return Bad("a character that XML does not allow", odd);
            var frames = new Frame[16];
            int depth = 0;
            bool rooted = false;
            while (true)
            {
                int open = From(at).IndexOf((byte)'<'), text = at;
                at = open < 0 ? b.Length : at + open;
                int blank = at;
                while (blank > text && Blank(b[blank - 1])) blank--;
                if (depth == 0 ? blank != text : !Entities(text, at) || Part(text, at).IndexOf("]]>"u8) >= 0) return Bad("a text that can not stand there", text);
                if (open < 0) break;
                byte next = at + 1 < b.Length ? b[at + 1] : (byte)0;
                if (next == '!')
                {
                    bool data = From(at).StartsWith("<![CDATA["u8);
                    if (data ? depth == 0 : !From(at).StartsWith("<!--"u8)) return Bad("a document type or something unknown", at);
                    int end = data ? From(at).IndexOf("]]>"u8) : From(at + 4).IndexOf("--"u8) + 4;
                    if (end < (data ? 0 : 4) || at + end + 2 >= b.Length || b[at + end + 2] != '>') return Bad("a comment or a text without its end", at);
                    at += end + 3;
                }
                else if (next == '?')
                {
                    int end = From(at).IndexOf("?>"u8);
                    if (end < 0) return Bad("an instruction without its end", at);
                    if (From(at).StartsWith("<?xml "u8) && (at != begin || !OwnCoding(Part(at, at + end)))) return Bad("a declaration of another coding, or not at the beginning", at);
                    at += end + 2;
                }
                else if (next == '/')
                {
                    int from = at + 2, to = NameEnd(from), end = PastBlank(to);
                    if (depth == 0 || end >= b.Length || b[end] != '>' || !Part(from, to).SequenceEqual(Part(frames[depth - 1].Name, frames[depth - 1].NameEnd))) return Bad("an end tag of another element", at);
                    at = end + 1;
                    Close(ref frames[--depth], at);
                }
                else
                {
                    if (depth == 0 && rooted) return Bad("a second root element", at);
                    rooted = true;
                    int start = at, name = at + 1, nameEnd = NameEnd(name), slash = -1;
                    if (nameEnd == name) return Bad("a tag without a name", at);
                    attributes.Clear();
                    for (at = nameEnd; ;)
                    {
                        int gap = at;
                        at = PastBlank(at);
                        if (at >= b.Length) return Bad("a tag without its end", start);
                        if (b[at] == '>') { at++; break; }
                        if (b[at] == '/')
                        {
                            if (at + 1 >= b.Length || b[at + 1] != '>') return Bad("a tag without its end", start);
                            slash = at;
                            at += 2;
                            break;
                        }
                        int from = at, to = NameEnd(at), equal = PastBlank(to), quote = equal < b.Length ? PastBlank(equal + 1) : equal;
                        if (gap == at || to == from || quote >= b.Length || b[equal] != '=' || b[quote] is not ((byte)'"' or (byte)'\'')) return Bad("an attribute that is none", from);
                        int length = From(quote + 1).IndexOf(b[quote]);
                        if (length < 0) return Bad("an attribute without its end", from);
                        var a = new Attribute(from, to, quote + 1, quote + 1 + length);
                        if (Part(a.Value, a.ValueEnd).IndexOf((byte)'<') >= 0 || !Entities(a.Value, a.ValueEnd)) return Bad("an attribute with something that can not stand there", from);
                        foreach (var other in attributes) if (Part(other.Name, other.NameEnd).SequenceEqual(Part(from, to))) return Bad("an attribute twice", from);
                        attributes.Add(a);
                        at = a.ValueEnd + 1;
                    }
                    if (depth == frames.Length) Array.Resize(ref frames, depth * 2);
                    frames[depth] = new Frame { Name = name, NameEnd = nameEnd, LastBlank = -1 };
                    if (depth > 0)
                    {
                        ref var over = ref frames[depth - 1];
                        (over.LastBlank, over.LastStart) = (blank, start);
                        if (over.Active != null && !Match(ref over, ref frames[depth])) return false;
                    }
                    else frames[0].Active = [root];
                    ref var frame = ref frames[depth];
                    if (frame.Active != null)
                    {
                        Hit hit = null;
                        foreach (var node in frame.Active)
                            foreach (var (change, role) in node.Asked)
                            {
                                if (--left < 0) return Dear();
                                hit ??= new Hit { Blank = blank, Start = start, NameEnd = nameEnd, TagEnd = at, Slash = slash };
                                if (role == Role.Row && changes[change].What != RowChange.Change.Remove && hit.Attributes == null)
                                {
                                    if ((left -= attributes.Count) < 0) return Dear();
                                    hit.Attributes = attributes.ToArray();
                                }
                                ref var list = ref (role == Role.Row ? rows : role == Role.Parent ? parents : besides)[change];
                                // two tell that there are several
                                if (list == null || list.Count < 2 || changes[change].All) (list ??= []).Add(hit);
                            }
                        frame.Hit = hit;
                        if (hit != null && depth > 0) hit.Parent = frames[depth - 1].Hit;
                    }
                    if (slash >= 0) Close(ref frame, at);
                    else depth++;
                    if (slash >= 0 && depth > 0) frames[depth - 1].LastEnd = at;
                    continue;
                }
                if (next == '/' && depth > 0) frames[depth - 1].LastEnd = at;
            }
            return depth > 0 || !rooted ? Bad(rooted ? "an element without its end" : "no element", b.Length) : true;
        }

        bool Dear() { Fault = "the changes to it take too long"; return false; }

        /// <summary>An xml declaration without a coding or with UTF-8.</summary>
        static bool OwnCoding(ReadOnlySpan<byte> declaration)
        {
            string s = Encoding.UTF8.GetString(declaration);
            int at = s.IndexOf("encoding", StringComparison.Ordinal);
            if (at < 0) return true;
            string value = s[(at + 8)..].TrimStart().TrimStart('=').TrimStart();
            return value.Length > 6 && value.AsSpan(1).StartsWith("utf-8", StringComparison.OrdinalIgnoreCase);
        }

        static void Close(ref Frame f, int end)
        {
            if (f.Hit is not { } hit) return;
            hit.End = end;
            (hit.LastBlank, hit.LastStart, hit.LastEnd) = (f.LastBlank, f.LastStart, f.LastEnd);
        }

        /// <summary>The steps that the element whose tag was just read takes from its parent's places. False: out of compares.</summary>
        bool Match(ref Frame over, ref Frame frame)
        {
            var name = Part(frame.Name, frame.NameEnd);
            foreach (var node in over.Active)
                foreach (var shape in node.Shapes)
                {
                    if (--left < 0) return Dear();
                    if (!name.SequenceEqual(shape.Element)) continue;
                    if ((left -= (long)shape.Conditions.Length * attributes.Count) < 0) return Dear();
                    string values = "";
                    bool fits = true, first = true;
                    foreach (var (attribute, test) in shape.Conditions)
                    {
                        int i = attributes.Count - 1;
                        while (i >= 0 && !Part(attributes[i].Name, attributes[i].NameEnd).SequenceEqual(attribute)) i--;
                        if (!(fits = i >= 0 == (test != RowPath.Test.HasNot))) break;
                        if (test != RowPath.Test.Equal) continue;
                        values = first ? Value(attributes[i]) : values + '\0' + Value(attributes[i]);
                        first = false;
                    }
                    if (!fits || !shape.ByValue.TryGetValue(values, out var to)) continue;
                    (frame.Active ??= []).Add(to);
                    if (to.Numbered == null) continue;
                    int nth = (over.Counts ??= []).GetValueOrDefault(to) + 1;
                    over.Counts[to] = nth;
                    if (to.Numbered.TryGetValue(nth, out var numbered)) frame.Active.Add(numbered);
                }
            return true;
        }

        readonly List<Edit> edits = [];
        readonly long most;
        long put;

        /// <summary>One attribute set in every row of a large table shares its text, so the texts' sizes are counted before any is copied.</summary>
        void Put(int at, int end, int phase, byte[] text, int change)
        {
            if ((put += text.Length) > most) Fault ??= "the changes make it too large";
            if (Fault == null) edits.Add(new Edit(at, end, phase, edits.Count, text, change));
        }

        // what stands at one place, in this order: attributes and rows after another one, rows at the end of the parent, rows before
        // another one, and what takes the place of something
        const int Behind = 0, Last = 1, Ahead = 2, Instead = 3;

        /// <summary>The table with the hits' changes cut in.</summary>
        public byte[] Cut(Action<RowChange, RowNote> note, out string fault)
        {
            var set = new List<Hit>();
            var added = new Dictionary<(Hit Parent, string Row), int>();
            var opened = new Dictionary<Hit, List<int>>();              // parents without an end tag, and the rows they get
            for (int i = 0; i < changes.Count; i++)
            {
                var c = changes[i];
                var hits = rows[i];
                if (c.What == RowChange.Change.Add)
                {
                    if (parents[i] == null) { note(c, RowNote.NoParent); continue; }
                    if (parents[i].Count > 1 || hits?.Count > 1) { note(c, RowNote.Several); continue; }
                    if (c.Same == null) continue;
                    if (hits != null && Array.Exists(hits[0].Attributes, HoldsAddress)) { note(c, RowNote.Address); parents[i] = null; continue; }
                    // the same row a second time: the later one counts
                    if (hits == null ? added.TryGetValue((parents[i][0], Identity(c.Same)), out int earlier) : (earlier = hits[0].Taken) >= 0)
                    {
                        note(changes[earlier], RowNote.Overruled);
                        parents[earlier] = null;
                    }
                    if (hits == null) added[(parents[i][0], Identity(c.Same))] = i;
                    else hits[0].Taken = i;
                    continue;
                }
                if (hits == null) { note(c, RowNote.NoRow); continue; }
                if (hits.Count > 1 && !c.All) { note(c, RowNote.Several); continue; }
                foreach (var hit in hits)
                {
                    if (c.What == RowChange.Change.Remove) { hit.Removed = true; continue; }
                    if (Array.Exists(hit.Attributes, HoldsAddress)) { note(c, RowNote.Address); continue; }
                    if (hit.Sets == null) { hit.Sets = []; set.Add(hit); }
                    hit.Sets.Add(i);
                }
            }

            foreach (var hit in set) if (!PutSets(hit)) { fault = Fault; return b; }
            for (int i = 0; i < changes.Count; i++)
            {
                var c = changes[i];
                if (c.What == RowChange.Change.Remove && rows[i] is { } gone && (gone.Count == 1 || c.All))
                {
                    foreach (var hit in gone)
                    {
                        if (hit.Taken >= 0) { note(c, RowNote.Overruled); continue; }
                        if (hit.Removed) Put(hit.Blank, hit.End, Instead, [], i);
                        hit.Removed = false;                            // once
                    }
                }
                if (c.What != RowChange.Change.Add || parents[i] is not { Count: 1 } || rows[i]?.Count > 1) continue;
                if (rows[i] is { } same) { Put(same[0].Start, same[0].End, Instead, c.Row, i); continue; }
                var parent = parents[i][0];
                if (c.Before != null || c.After != null)
                {
                    var beside = besides[i];
                    if (beside?.Count > 1) { note(c, RowNote.Several); continue; }
                    if (beside != null && beside[0].Parent == parent)
                    {
                        var x = beside[0];
                        Put(c.Before != null ? x.Blank : x.End, -1, c.Before != null ? Ahead : Behind, [.. Part(x.Blank, x.Start), .. c.Row], i);
                        continue;
                    }
                    note(c, RowNote.AtTheEnd);
                }
                if (parent.Slash >= 0)
                {
                    if (!opened.TryGetValue(parent, out var children)) opened[parent] = children = [];
                    children.Add(i);
                }
                else if (parent.LastBlank < 0) Put(parent.TagEnd, -1, Last, c.Row, i);
                else Put(parent.LastEnd, -1, Last, [.. Part(parent.LastBlank, parent.LastStart), .. c.Row], i);
            }
            foreach (var (parent, children) in opened)
            {
                using var text = new MemoryStream();
                text.WriteByte((byte)'>');
                foreach (int i in children) text.Write(changes[i].Row);
                text.Write("</"u8);
                text.Write(Part(parent.Start + 1, parent.NameEnd));
                text.WriteByte((byte)'>');
                Put(parent.Slash, parent.End, Instead, text.ToArray(), children[0]);
            }
            fault = Fault;
            if (fault != null) return b;

            edits.Sort((x, y) => x.At != y.At ? x.At.CompareTo(y.At) : x.Phase != y.Phase ? x.Phase.CompareTo(y.Phase) : x.Order.CompareTo(y.Order));
            long size = b.Length;
            int covered = 0;
            var kept = new List<Edit>(edits.Count);
            foreach (var e in edits)
            {
                // inside a row that goes or is replaced
                if (e.At < covered) { note(changes[e.Change], RowNote.Overruled); continue; }
                kept.Add(e);
                size += e.Text.Length;
                if (e.End < 0) continue;
                size -= e.End - e.At;
                covered = e.End;
            }
            if (size > Array.MaxLength) fault = "the changes make it too large";
            if (fault != null || kept.Count == 0) return b;
            var all = new byte[size];
            int from = 0, to = 0;
            foreach (var e in kept)
            {
                Part(from, e.At).CopyTo(all.AsSpan(to));
                to += e.At - from;
                e.Text.CopyTo(all, to);
                to += e.Text.Length;
                from = e.End < 0 ? e.At : e.End;
            }
            From(from).CopyTo(all.AsSpan(to));
            return all;
        }

        bool HoldsAddress(Attribute a)
        {
            if (a.Value == a.ValueEnd) return false;
            return ServerPackRules.NamesAddress(Encoding.UTF8.GetString(Part(a.Name, a.NameEnd))) || ServerPackRules.HasAddress(Value(a));
        }

        static string Identity(RowPath.Step s) => s.Element + string.Concat(s.Conditions.Select(c => "\0" + c.Name + (c.Value == null ? "" : "\0=" + c.Value)));

        /// <summary>The attributes that the changes of one row set, the last of each name. False: too much.</summary>
        bool PutSets(Hit hit)
        {
            foreach (int i in hit.Sets) left -= (long)changes[i].To.Length * (hit.Attributes.Length + 32);
            if (left < 0) return Dear();
            var last = new Dictionary<string, (byte[] Name, byte[] Value, int Change)>();
            foreach (int i in hit.Sets) foreach (var (name, value) in changes[i].To) last[Encoding.UTF8.GetString(name)] = (name, value, i);
            int end = hit.Attributes.Length == 0 ? hit.NameEnd : hit.Attributes[^1].ValueEnd + 1;
            foreach (var (name, value, change) in last.Values)
            {
                int i = Array.FindIndex(hit.Attributes, a => Part(a.Name, a.NameEnd).SequenceEqual(name));
                if (i < 0) { if (value != null) Put(end, -1, Behind, [(byte)' ', .. name, .. "=\""u8, .. value, (byte)'"'], change); }
                else if (value != null) Put(hit.Attributes[i].Value, hit.Attributes[i].ValueEnd, Instead, value, change);
                else Put(i == 0 ? hit.NameEnd : hit.Attributes[i - 1].ValueEnd + 1, hit.Attributes[i].ValueEnd + 1, Instead, [], change);
            }
            return Fault == null;
        }
    }
}
