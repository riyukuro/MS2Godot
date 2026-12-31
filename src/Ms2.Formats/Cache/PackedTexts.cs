using System.Runtime.InteropServices;
using System.Text;

namespace Ms2.Formats.Cache;

/// <summary>
/// The texts of a table by their number, for a table of thousands of names of which a session asks for some dozens: the numbers in order,
/// where each text starts, and the texts one behind the other in UTF-8, equal ones once. A text is made for the one who asks, well under a
/// microsecond; a string and a dictionary entry per row took four times what this holds. Long texts that repeat each other (a skill's
/// levels) can lie in packed blocks besides, a few microseconds an ask. Never changed, any thread.
/// </summary>
public sealed class PackedTexts<K> where K : unmanaged, IComparable<K>
{
    readonly K[] ids;
    readonly int[] at;          // where the text of each id starts: its length in bytes (7 bits a byte), then the bytes
    readonly byte[] texts;      // null when in blocks
    readonly BlockBytes blocks;

    /// <param name="rows">The texts, none of them null and no number twice.</param>
    /// <param name="inBlocks">Whether the texts are packed in blocks (<see cref="BlockBytes"/>).</param>
    public PackedTexts(IReadOnlyCollection<KeyValuePair<K, string>> rows, bool inBlocks = false)
    {
        ids = new K[rows.Count];
        var words = new string[rows.Count];
        int n = 0;
        foreach (var (id, text) in rows) { ids[n] = id; words[n++] = text; }
        Array.Sort(ids, words);
        at = new int[n];
        var known = new Dictionary<string, int>(StringComparer.Ordinal);
        var to = new List<byte>();
        for (int i = 0; i < n; i++)
        {
            ref int place = ref CollectionsMarshal.GetValueRefOrAddDefault(known, words[i], out bool there);
            if (!there)
            {
                place = to.Count;
                int length = Encoding.UTF8.GetByteCount(words[i]), start;
                for (int left = length; ; left >>= 7)
                {
                    to.Add((byte)(left < 0x80 ? left : left & 0x7f | 0x80));
                    if (left < 0x80) break;
                }
                start = to.Count;
                CollectionsMarshal.SetCount(to, start + length);
                Encoding.UTF8.GetBytes(words[i], CollectionsMarshal.AsSpan(to)[start..]);
            }
            at[i] = place;
        }
        if (inBlocks) blocks = BlockBytes.Of(CollectionsMarshal.AsSpan(to));
        else texts = to.ToArray();
    }

    public int Count => ids.Length;

    /// <summary>The numbers of the rows, in order.</summary>
    public ReadOnlySpan<K> Ids => ids;

    /// <summary>The text of a number, null without one. A string of its own for each caller.</summary>
    public string Get(K id) => Array.BinarySearch(ids, id) is >= 0 and var i ? Text(i) : null;

    /// <summary>The highest number that is not above <paramref name="id"/>, null when all are.</summary>
    public K? Floor(K id)
    {
        int i = Array.BinarySearch(ids, id);
        if (i < 0) i = ~i - 1;
        return i < 0 ? null : ids[i];
    }

    /// <summary>The bytes held for the numbers and the texts (tests).</summary>
    internal long Held => ids.Length * (System.Runtime.CompilerServices.Unsafe.SizeOf<K>() + 4L) + (texts?.Length ?? blocks.Held);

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
