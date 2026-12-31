using System.Text;

namespace Ms2.Formats.Cache;

/// <summary>
/// The texts of a table by their number, for a table of thousands of names of which a session asks for some dozens: the numbers in order,
/// where each text starts, and the texts one behind the other in UTF-8, equal ones once. A text is made for the one who asks, well under a
/// microsecond; a string and a dictionary entry per row took four times what this holds. Long texts that repeat each other (a skill's
/// levels) can lie in packed blocks besides, a few microseconds an ask. Never changed, any thread.
/// </summary>
public sealed class PackedTexts
{
    readonly uint[] ids;        // the numbers, or
    readonly long[] wide;       // these when one of them does not fit
    readonly int[] at;          // where the text of each id starts: its length in bytes (7 bits a byte), then the bytes
    readonly byte[] texts;      // null when in blocks
    readonly BlockBytes blocks;

    /// <param name="numbers">The numbers, in any order and none twice.</param>
    /// <param name="words">The text of each number, none of them null.</param>
    /// <param name="inBlocks">Whether the texts are packed in blocks (<see cref="BlockBytes"/>).</param>
    public PackedTexts(ReadOnlySpan<long> numbers, ReadOnlySpan<string> words, bool inBlocks = false)
    {
        int n = numbers.Length;
        if (words.Length != n) throw new ArgumentException("a text for each number", nameof(words));
        var order = IdSort.Order(numbers);
        bool narrow = true;
        foreach (long id in numbers) narrow &= id == (uint)id;
        if (narrow) ids = new uint[n]; else wide = new long[n];
        at = new int[n];
        var known = new Dictionary<string, int>(StringComparer.Ordinal);
        byte[] to = new byte[256];
        int used = 0;
        for (int i = 0; i < n; i++)
        {
            int row = order?[i] ?? i;
            if (narrow) ids[i] = (uint)numbers[row]; else wide[i] = numbers[row];
            string text = words[row];
            if (!known.TryGetValue(text, out int place))
            {
                known.Add(text, place = used);
                int length = Encoding.UTF8.GetByteCount(text);
                if (to.Length - used < length + 5) Array.Resize(ref to, Math.Max(to.Length * 2, used + length + 5));
                for (int left = length; ; left >>= 7)
                {
                    to[used++] = (byte)(left < 0x80 ? left : left & 0x7f | 0x80);
                    if (left < 0x80) break;
                }
                used += Encoding.UTF8.GetBytes(text, to.AsSpan(used));
            }
            at[i] = place;
        }
        if (inBlocks) blocks = BlockBytes.Of(to.AsSpan(0, used));
        else texts = to.AsSpan(0, used).ToArray();
    }

    public int Count => at.Length;

    /// <summary>The number of a row, the rows being in the order of their numbers.</summary>
    public long Id(int row) => ids != null ? ids[row] : wide[row];

    /// <summary>The text of a number, null without one. A string of its own for each caller.</summary>
    public string Get(long id) => First(id) is var i && i < at.Length && Id(i) == id ? Text(i) : null;

    /// <summary>The highest number that is not above <paramref name="id"/>; false when all are.</summary>
    public bool Floor(long id, out long found)
    {
        int i = First(id);
        if (i == at.Length || Id(i) != id) i--;
        found = i < 0 ? 0 : Id(i);
        return i >= 0;
    }

    // the first row whose number is not below this one
    int First(long id)
    {
        if (ids == null) return IdSort.First(wide, id);
        int lo = 0, hi = ids.Length;
        while (lo < hi)
        {
            int mid = (int)((uint)(lo + hi) >> 1);
            if (ids[mid] < id) lo = mid + 1; else hi = mid;
        }
        return lo;
    }

    /// <summary>The bytes held for the numbers and the texts (tests).</summary>
    internal long Held => at.Length * (ids != null ? 8L : 12L) + (texts?.Length ?? blocks.Held);

    string Text(int i)
    {
        if (blocks != null) return BlockText(at[i]);
        int p = at[i], length = 0;
        for (int shift = 0; ; shift += 7)
        {
            byte b = texts[p++];
            length |= (b & 0x7f) << shift;
            if (b < 0x80) return Encoding.UTF8.GetString(texts, p, length);
        }
    }

    string BlockText(int p)
    {
        Span<byte> head = stackalloc byte[5];
        blocks.Read(p, head = head[..Math.Min(5, blocks.Length - p)]);
        int length = 0, n = 0;
        for (int shift = 0; ; shift += 7)
        {
            byte b = head[n++];
            length |= (b & 0x7f) << shift;
            if (b < 0x80) break;
        }
        var row = System.Buffers.ArrayPool<byte>.Shared.Rent(length);
        try
        {
            blocks.Read(p + n, row.AsSpan(0, length));
            return Encoding.UTF8.GetString(row, 0, length);
        }
        finally { System.Buffers.ArrayPool<byte>.Shared.Return(row); }
    }
}
