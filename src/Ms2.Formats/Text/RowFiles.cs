using System.Buffers;
using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Ms2.Formats.Pack;

namespace Ms2.Formats.Text;

/// <summary>
/// The rows of a table that is spread over several files, each &lt;ms2&gt; with its rows under it, by number. The files are read side
/// by side once, which finds where each row stands; a row's element is made from its part of its file when it is asked for. The bytes
/// of a file are used while the collector leaves them. After that a row is inflated from the pack up to its own end through a small
/// buffer, and nothing but its own text is made: the files are up to 3 MB each, and one row of them in play cost an array of all of it.
/// Rows that are asked for together are read in one pass (<see cref="Ahead"/>), and a sweep over the rows reads the files whole (<see cref="Sweep"/>).
/// Files that are opened for certain rows are not held at all: their rows are found through a window that moves over the file, and the
/// texts of those rows are kept from it.
/// </summary>
public sealed class RowFiles
{
    readonly Dictionary<uint, Row> rows = new();

    // a row's text in its file; the listed row itself from a file whose text can not be cut (none in the client's data);
    // Before: the row of the same number that this one follows
    // Text: what Ahead has read, for the next reader of the row
    sealed record Row(OneFile File, int Start, int Length, TableXml.Node Listed) { public Row Before; public byte[] Text; }

    sealed class OneFile(RowFiles owner, PackSet packs, string entry)
    {
        readonly WeakReference<byte[]> held = new(null);

        public Stream Open() => packs.OpenRead("Xml", entry);

        /// <summary>The whole file, for the pass that finds its rows.</summary>
        public byte[] Whole()
        {
            var bytes = packs.Read("Xml", entry);
            held.SetTarget(bytes);
            return bytes;
        }

        /// <summary>The texts of <paramref name="rows"/>, which stand in the file's order, in one pass that ends with the last of them.</summary>
        public void Read(ReadOnlySpan<Row> rows, Span<byte[]> texts)
        {
            if (!held.TryGetTarget(out var bytes) && Volatile.Read(ref owner.sweeps) > 0) bytes = Whole();
            if (bytes != null)
            {
                for (int i = 0; i < rows.Length; i++) texts[i] = bytes.AsSpan(rows[i].Start, rows[i].Length).ToArray();
                return;
            }
            Interlocked.Increment(ref passes);
            var skipped = ArrayPool<byte>.Shared.Rent(SkipBytes);
            try
            {
                using var file = packs.OpenRead("Xml", entry);
                int at = 0;
                for (int i = 0; i < rows.Length; i++)
                {
                    while (at < rows[i].Start)
                    {
                        int n = Math.Min(skipped.Length, rows[i].Start - at);
                        file.ReadExactly(skipped, 0, n);
                        at += n;
                    }
                    var text = new byte[rows[i].Length];
                    file.ReadExactly(text);
                    texts[i] = text;                           // whole, or not at all
                    at += rows[i].Length;
                }
            }
            finally { ArrayPool<byte>.Shared.Return(skipped); }
        }
    }

    const int SkipBytes = 32 << 10;

    /// <summary>How many passes over a file's packed bytes the rows took (the tests).</summary>
    internal static int Passes => Volatile.Read(ref passes);
    static int passes;

    /// <param name="files">The Xml archive's entries, in the order the client takes them: a later row of a number replaces an earlier one.
    /// A file that does not parse is passed over.</param>
    /// <param name="want">The rows the files are opened for, one in a frame of play: no array of a whole file is made, and the texts of
    /// these rows are there without another pass (<see cref="Ahead"/>). Null for a reader that goes on to many rows, which the files' bytes
    /// serve.</param>
    public RowFiles(PackSet packs, IReadOnlyList<string> files, string element, string id = "id", IReadOnlySet<uint> want = null)
    {
        var tables = new List<(uint Id, Row Row)>[files.Count];
        Parallel.For(0, tables.Length, i =>
        {
            try { tables[i] = Rows(new OneFile(this, packs, files[i]), element, id, want); }
            catch (Exception bad) when (TableXml.Unreadable(bad)) { }
        });
        rows.EnsureCapacity(tables.Sum(t => t?.Count ?? 0));
        foreach (var table in tables)
            if (table != null)
                foreach (var (n, row) in table)
                {
                    row.Before = rows.GetValueOrDefault(n);
                    if (row.Before != null) row.Before.Text = null;     // the last row of a number is read first, and most often alone
                    rows[n] = row;
                }
    }

    /// <summary>How many files had to be listed to find their rows (none of the client's data).</summary>
    internal int Listed => listedFiles;
    int listedFiles;

    List<(uint Id, Row Row)> Rows(OneFile file, string element, string id, IReadOnlySet<uint> want)
    {
        var list = new List<(uint, Row)>();
        if (want != null)
        {
            using var part = new Window(file.Open());
            if (Cut(part, element, id, list, file, want)) return list;
            list.Clear();                                      // listed from the whole file, as any other
        }
        var bytes = file.Whole();
        if (want == null && Cut(new Window(bytes), element, id, list, file, null)) return list;
        list.Clear();
        Interlocked.Increment(ref listedFiles);
        var table = TableXml.Read(bytes);
        bool listed = false;
        if (table.Root.Is("ms2"))
            foreach (var e in table.Root.Elements(element))
            {
                var (start, length) = table.RowText(e);
                listed |= length == 0;
                list.Add((Number(e[id]), length == 0 ? new Row(null, 0, 0, e) : new Row(file, start, length, default)));
            }
        if (listed) table.Keep(); else table.Dispose();
        return list;
    }

    /// <summary>
    /// The places of the rows without listing what is in them: the client's row files are &lt;ms2&gt; with nothing but
    /// &lt;element id="n" ...&gt; ... &lt;/element&gt; after each other, and no '&lt;' stands in an attribute or a text of XML, so a row
    /// ends at the first end tag of its name. A fifth of the time of the list for the largest npc file. False for a file of any
    /// other form (a comment, a row inside a row, one without an end tag, another element or a text between, another encoding),
    /// which is then listed. What is wrong inside a row is seen when it is read.
    /// </summary>
    static bool Cut(Window text, string element, string id, List<(uint, Row)> list, OneFile file, IReadOnlySet<uint> want)
    {
        if (text.Starts("\uFEFF"u8)) text.Take(3);
        if (text.Starts("<?xml "u8))
        {
            int end = text.Find("?>"u8, 0);
            if (end < 0) return false;
            string head = Encoding.Latin1.GetString(text.Rest[..end]);
            if (head.Contains("encoding", StringComparison.OrdinalIgnoreCase) && !head.Contains("\"utf-8\"", StringComparison.OrdinalIgnoreCase)) return false;
            text.Take(end + 2);
        }
        text.Skip();
        if (!text.Starts("<ms2>"u8)) return false;
        text.Take(5);
        text.Skip();
        byte[] open = Encoding.UTF8.GetBytes($"<{element} {id}=\""), again = Encoding.UTF8.GetBytes("<" + element), close = Encoding.UTF8.GetBytes($"</{element}>");
        while (text.Starts(open))
        {
            int length = text.Find(close, open.Length) + close.Length;
            if (length < close.Length || text.Marked) return false;
            var row = text.Rest[..length];
            int value = row[open.Length..].IndexOf((byte)'"');
            if (value < 0) return false;
            var digits = row.Slice(open.Length, value);
            if (digits.Contains((byte)'&') || row[again.Length..].IndexOf(again) >= 0) return false;
            uint number = Number(digits);
            list.Add((number, new Row(file, text.Place, length, default) { Text = want?.Contains(number) == true ? row.ToArray() : null }));
            text.Take(length);
            text.Skip();
        }
        if (!text.Starts("</ms2>"u8)) return false;
        text.Take(6);
        text.Skip();
        return text.Rest.IsEmpty && !text.Marked;
    }

    /// <summary>The part of a file that <see cref="Cut"/> looks at: all of it, or as much of a stream as its longest row needs, in an array
    /// of the packs' buffers.</summary>
    sealed class Window : IDisposable
    {
        const int FirstBytes = 64 << 10;

        readonly Stream more;
        byte[] buffer;
        int at, end, gone;                                     // gone: the bytes of the file before the array's first
        bool ended;

        public Window(byte[] whole)
        {
            (buffer, end, ended) = (whole, whole.Length, true);
            Marked = whole.AsSpan().IndexOf("<!"u8) >= 0;
        }

        public Window(Stream file)
        {
            more = file;
            buffer = PackSet.Buffers.Rent(FirstBytes);
        }

        /// <summary>A comment, a CDATA section or a document type stands in what was read so far.</summary>
        public bool Marked { get; private set; }

        /// <summary>What is read and not taken yet; good until the next call that may read.</summary>
        public ReadOnlySpan<byte> Rest => buffer.AsSpan(at, end - at);

        /// <summary>Where <see cref="Rest"/> begins in the file.</summary>
        public int Place => gone + at;

        public void Take(int bytes) => at += bytes;

        /// <summary>Whether the rest begins with <paramref name="what"/>.</summary>
        public bool Starts(ReadOnlySpan<byte> what)
        {
            while (end - at < what.Length && More()) { }
            return Rest.StartsWith(what);
        }

        /// <summary>The first <paramref name="what"/> of the rest, from its byte <paramref name="from"/> on; -1 without one.</summary>
        public int Find(ReadOnlySpan<byte> what, int from)
        {
            for (;;)
            {
                int i = Rest[from..].IndexOf(what);
                if (i >= 0) return from + i;
                from = Math.Max(from, end - at - what.Length + 1);
                if (!More()) return -1;
            }
        }

        /// <summary>Takes the white space the rest begins with.</summary>
        public void Skip()
        {
            do
                while (at < end && buffer[at] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n') at++;
            while (at == end && More());
        }

        // the next bytes of the file behind the rest, which moves to the array's start, or to a larger array when it fills this one
        bool More()
        {
            if (ended) return false;
            if (end == buffer.Length)
            {
                var to = at > 0 ? buffer : PackSet.Buffers.Rent(buffer.Length * 2);
                Rest.CopyTo(to);
                if (to != buffer) PackSet.Buffers.Return(buffer);
                (buffer, gone, end, at) = (to, gone + at, end - at, 0);
            }
            int n = more.Read(buffer, end, buffer.Length - end);
            if (n <= 0) { ended = true; return false; }
            int before = Math.Max(end - 1, 0);                 // a mark may begin with the last byte of the read before; a byte that was taken is no '<' alone
            Marked |= buffer.AsSpan(before, end + n - before).IndexOf("<!"u8) >= 0;
            end += n;
            return true;
        }

        public void Dispose()
        {
            if (more == null || buffer == null) return;
            more.Dispose();
            PackSet.Buffers.Return(buffer);
            buffer = null;
        }
    }

    // the plain digits of nearly every row without a string
    static uint Number(ReadOnlySpan<byte> digits)
    {
        if (digits.Length is < 1 or > 18) return Number(Encoding.UTF8.GetString(digits));
        long n = 0;
        foreach (byte d in digits)
        {
            if (d is < (byte)'0' or > (byte)'9') return Number(Encoding.UTF8.GetString(digits));
            n = n * 10 + (d - '0');
        }
        return (uint)n;
    }

    // atoi: leading spaces, a sign, the digits
    static uint Number(string s)
    {
        s = (s ?? "").TrimStart();
        int end = s.Length > 0 && s[0] is '-' or '+' ? 1 : 0;
        while (end < s.Length && s[end] is >= '0' and <= '9') end++;
        return long.TryParse(s.AsSpan(0, end), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long n) ? (uint)n : 0;
    }

    /// <summary>The rows' numbers, in no order.</summary>
    public IReadOnlyCollection<uint> Ids => rows.Keys;

    public bool Has(uint id) => rows.ContainsKey(id);

    /// <summary>
    /// Reads the texts of the last rows of <paramref name="ids"/> in one pass over each of their files; each is kept until the row is next
    /// read. For a reader that is about to make many rows, which would inflate the same file from its start for each. Ids without a
    /// row are passed over.
    /// </summary>
    public void Ahead(IEnumerable<uint> ids)
    {
        var wanted = new List<Row>();
        foreach (uint id in ids)
            if (rows.TryGetValue(id, out var row) && row.File != null && Volatile.Read(ref row.Text) == null) wanted.Add(row);
        foreach (var file in wanted.Distinct().GroupBy(r => r.File))
        {
            var list = file.OrderBy(r => r.Start).ToArray();
            var texts = new byte[list.Length][];
            try { file.Key.Read(list, texts); }
            catch (Exception bad) when (Unread(bad)) { }       // the rows that were not reached are read, or fail, on their own
            for (int i = 0; i < list.Length; i++) if (texts[i] != null) Volatile.Write(ref list[i].Text, texts[i]);
        }
    }

    int sweeps;

    /// <summary>Until it is disposed a file whose bytes were collected is read whole again at its next row: for a reader that goes through
    /// the rows of the files, not for one in a frame of play.</summary>
    public Sweeping Sweep()
    {
        Interlocked.Increment(ref sweeps);
        return new Sweeping(this);
    }

    public sealed class Sweeping : IDisposable
    {
        RowFiles rows;
        internal Sweeping(RowFiles rows) => this.rows = rows;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref rows, null) is { } r) Interlocked.Decrement(ref r.sweeps);
        }
    }

    static bool Unread(Exception bad) => TableXml.Unreadable(bad) || bad is ArgumentOutOfRangeException;

    /// <summary>The element of row <paramref name="id"/>, made anew; null without the row, or when it can not be read (the archive
    /// changed under the running game).</summary>
    public XElement Element(uint id) => rows.TryGetValue(id, out var row) ? Element(row) : null;

    /// <summary>Every row of the number, the last one first (a table that drops some rows takes the last one it keeps).</summary>
    public IEnumerable<XElement> Elements(uint id)
    {
        for (var row = rows.GetValueOrDefault(id); row != null; row = row.Before)
            if (Element(row) is { } e) yield return e;
    }

    /// <summary>The first thing <paramref name="make"/> gives for a row of the number, the last row first; null without one. The
    /// node is good for the call only.</summary>
    public T First<T>(uint id, Func<TableXml.Node, T> make) where T : class
    {
        for (var row = rows.GetValueOrDefault(id); row != null; row = row.Before)
        {
            using var x = Open(row, out var node);
            if (node.Exists && make(node) is { } made) return made;
        }
        return null;
    }

    static XElement Element(Row row)
    {
        using var x = Open(row, out var node);
        return node.ToXElement();
    }

    static TableXml Open(Row row, out TableXml.Node node)
    {
        node = row.Listed;
        if (row.File == null) return null;
        try
        {
            byte[] text = Interlocked.Exchange(ref row.Text, null);
            if (text == null) row.File.Read(new ReadOnlySpan<Row>(ref row), new Span<byte[]>(ref text));
            var x = TableXml.Read(text);
            node = x.Root;
            return x;
        }
        catch (Exception bad) when (Unread(bad)) { return null; }
    }
}
