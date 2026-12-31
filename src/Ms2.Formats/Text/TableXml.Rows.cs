using System.Buffers;
using Ms2.Formats.Pack;

namespace Ms2.Formats.Text;

public sealed partial class TableXml
{
    /// <summary>
    /// The children of the file's root one by one, for a table that keeps little of a large file: neither the file's text nor its
    /// list is held, only a window with the row at hand. The rows are those of <see cref="Read(PackSet, string, string)"/>, as long
    /// as the file is plain (<see cref="RowReader.NotPlain"/>).
    /// </summary>
    public static RowReader Rows(PackSet packs, string archive, string entry) => new(packs.OpenRead(archive, entry));

    /// <summary>The same of any file; the stream is closed with the reader.</summary>
    public static RowReader Rows(Stream file) => new(file);

    /// <summary>
    /// The rows at these places of a file (<see cref="RowReader.Start"/> and <see cref="RowReader.Length"/>, in ascending order), as the
    /// children of a root of their own. The stream is read up to the last of them, and closed.
    /// </summary>
    public static TableXml Parts(Stream file, IReadOnlyList<(int Start, int Length)> places)
    {
        using (file)
        {
            int size = 7, at = 3, gone = 0;
            foreach (var (_, length) in places) size += length;
            var data = ArrayPool<byte>.Shared.Rent(Math.Max(size + 4096, Window));
            try
            {
                foreach (var (start, length) in places)
                {
                    if (file.CanSeek) file.Position = start;
                    else
                        for (; gone < start;)      // over what lies before it, into the room its own text takes next and what is free after
                        {
                            int n = file.Read(data, at, Math.Min(start - gone, data.Length - at));
                            if (n == 0) throw new EndOfStreamException("the file ends before the row");
                            gone += n;
                        }
                    file.ReadExactly(data, at, length);
                    at += length;
                    gone = start + length;
                }
                "<r>"u8.CopyTo(data);
                "</r>"u8.CopyTo(data.AsSpan(at));
                var x = Read(data, size, false);
                if (x.Plain) x.rented = true;      // Dispose gives it back
                else ArrayPool<byte>.Shared.Return(data);
                return x;
            }
            catch { ArrayPool<byte>.Shared.Return(data); throw; }
        }
    }

    const int Window = 1 << 16;

    /// <summary>
    /// Reads a file's rows in one pass (<see cref="Rows(PackSet, string, string)"/>). A row and its nodes are good until the next one
    /// is asked for.
    /// </summary>
    public sealed class RowReader : IDisposable
    {
        readonly TableXml x;
        readonly int[] open = new int[Deepest], last = new int[Deepest];
        readonly Stream file;
        int head;                   // the text up to the end of the root's start tag stays at the window's start; 0: not read yet
        int rootAttrs;
        int at, filled, good;       // in the window: where the next row is looked for, the text's end, the end of what is checked
        int moved;                  // what a place in the window is short of its place in the file
        int depth;
        bool ended, all;

        // a small window is a test's: it puts a window's end inside everything a row has
        internal RowReader(Stream file, int window = Window)
        {
            this.file = file;
            x = new() { text = ArrayPool<byte>.Shared.Rent(window), rented = true, watch = Cache.LoadTrace.In("table") };
        }

        /// <summary>The row at hand.</summary>
        public Node Row { get; private set; }
        /// <summary>Where the row's text lies in the file (<see cref="Parts"/>).</summary>
        public int Start { get; private set; }
        public int Length { get; private set; }
        /// <summary>The row's text, good as long as the row.</summary>
        internal ReadOnlySpan<byte> Text => x.text.AsSpan(Start - moved, Length);

        /// <summary>
        /// The rows ended because the file is not plain here. What <see cref="Read(PackSet, string, string)"/> makes of it then counts for
        /// the whole file, the rows already given too: a reader that takes a broken file may read those differently.
        /// </summary>
        public bool NotPlain { get; private set; }

        /// <summary>The next row; false at the end of the file or where it is not plain.</summary>
        public bool Next()
        {
            Row = default;
            while (!NotPlain)
            {
                x.itemCount = head == 0 ? 0 : 1;
                x.attrCount = rootAttrs;
                if (head != 0) { x.items[0].Child = 0; last[0] = 0; }
                int p = at, level = depth;
                bool closed = ended;
                var got = x.Pass(x.text.AsSpan(0, good), ref p, open, last, ref level, ref closed, rows: true);
                if (got == Got.Row)
                {
                    (at, depth, ended) = (p, level, closed);
                    if (head == 0) { head = p; rootAttrs = x.attrCount; continue; }
                    int start = x.items[last[0]].Name - 1;
                    (Row, Start, Length) = (new Node(x, last[0]), start + moved, p - start);
                    return true;
                }
                if (all && got == Got.End) return false;
                if (all || !Fill()) NotPlain = true;
            }
            return false;
        }

        // more of the file into the window; false: it is not plain
        bool Fill()
        {
            if (head > 0 && at > head)
            {
                x.text.AsSpan(at, filled - at).CopyTo(x.text.AsSpan(head));
                int by = at - head;
                at -= by; filled -= by; good -= by; moved += by;
            }
            if (filled == x.text.Length) Grow(ref x.text, filled);
            try
            {
                while (filled < x.text.Length && !all)
                {
                    int n = file.Read(x.text, filled, x.text.Length - filled);
                    if (n == 0) all = true;
                    filled += n;
                }
            }
            catch (Exception e) when (e is InvalidDataException or EndOfStreamException) { return false; }    // PackSet.Read has the last word
            // checked up to the end of a tag: no character lies across it
            var more = x.text.AsSpan(good, filled - good);
            if (!all) more = more[..(more.LastIndexOf((byte)'>') + 1)];
            if (!Checked(more)) return false;
            bool first = good == 0;
            good += more.Length;
            if (!first || good == 0) return true;
            while (x.text.AsSpan(at, good - at).StartsWith("\uFEFF"u8)) at += 3;
            return SkipDeclaration(x.text.AsSpan(0, good), ref at);
        }

        public void Dispose()
        {
            file.Dispose();
            x.Dispose();
        }
    }
}
