using System.Text;

namespace Ms2.Formats.Cache;

/// <summary>
/// The records of a table by their id, packed: a field asks for a few of them, and all of them open are megabytes in small objects. A
/// record that is asked for is opened, some microseconds, and is the same object for as long as somebody holds it; the last ones stay
/// open, so what is asked for again and again is opened once. Nobody may change one. Any thread.
/// </summary>
public sealed class PackedRecords<T> where T : class
{
    readonly int[] ids;         // in order
    readonly int[] starts;      // ids.Length + 1 places in the bytes
    readonly BlockBytes bytes;
    readonly Func<BinaryReader, int, T> read;
    readonly Dictionary<int, WeakReference<T>> open = new();    // by place; locked
    readonly (int At, T Record)[] recent;
    int next;

    /// <param name="all">The records, no id twice.</param>
    /// <param name="read">Reads what <paramref name="write"/> wrote, given the id.</param>
    /// <param name="recent">How many of the last ones stay open.</param>
    public PackedRecords(IEnumerable<(int Id, T Record)> all, Action<BinaryWriter, T> write, Func<BinaryReader, int, T> read, int recent = 64)
    {
        this.read = read;
        this.recent = new (int, T)[recent];
        var records = all.OrderBy(r => r.Id).ToArray();
        ids = Array.ConvertAll(records, r => r.Id);
        starts = new int[records.Length + 1];
        using var to = new MemoryStream();
        using (var w = new BinaryWriter(to, Encoding.UTF8, true))
            for (int i = 0; i < records.Length; i++)
            {
                write(w, records[i].Record);
                starts[i + 1] = (int)to.Position;
            }
        bytes = BlockBytes.Of(to.GetBuffer().AsSpan(0, (int)to.Length));
    }

    public int Count => ids.Length;
    public IReadOnlyList<int> Ids => ids;
    /// <summary>The place of an id among the <see cref="Ids"/>, negative without one.</summary>
    public int IndexOf(int id) => Array.BinarySearch(ids, id);
    /// <summary>The bytes held for the records, and those of the records (tests).</summary>
    internal (long Held, long Whole) Size => (bytes.Held, bytes.Length);

    /// <summary>The record of an id, null without one.</summary>
    public T Get(int id)
    {
        int i = IndexOf(id);
        if (i < 0) return null;
        lock (open)
        {
            foreach (var (at, there) in recent) if (at == i && there != null) return there;
            var record = Opened(i);
            recent[next] = (i, record);
            next = (next + 1) % recent.Length;
            return record;
        }
    }

    /// <summary>Every one, opened as it is reached and not kept.</summary>
    public IEnumerable<T> All()
    {
        for (int i = 0; i < ids.Length; i++)
        {
            T record;
            lock (open) record = Opened(i);
            yield return record;
        }
    }

    // under the lock
    T Opened(int i)
    {
        if (open.TryGetValue(i, out var there) && there.TryGetTarget(out var record)) return record;
        var part = new byte[starts[i + 1] - starts[i]];
        bytes.Read(starts[i], part);
        using var r = new BinaryReader(new MemoryStream(part), Encoding.UTF8);
        record = read(r, ids[i]);
        if (there != null) there.SetTarget(record); else open[i] = new(record);
        return record;
    }
}

/// <summary>What the forms of <see cref="PackedRecords{T}"/> are written with.</summary>
public static class RecordForm
{
    /// <summary>A text or null.</summary>
    public static void Text(this BinaryWriter w, string s) { w.Write(s != null); if (s != null) w.Write(s); }
    public static string Text(this BinaryReader r) => r.ReadBoolean() ? r.ReadString() : null;

    public static void Numbers(this BinaryWriter w, int[] a) { w.Write7BitEncodedInt(a.Length); foreach (int v in a) w.Write7BitEncodedInt(v); }
    public static int[] Numbers(this BinaryReader r)
    {
        int n = r.Read7BitEncodedInt();
        if (n == 0) return [];
        var a = new int[n];
        for (int i = 0; i < n; i++) a[i] = r.Read7BitEncodedInt();
        return a;
    }
}
