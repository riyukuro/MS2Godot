using System.Buffers.Binary;
using Ms2.Formats.Cache;

namespace Ms2.Ui.Items;

/// <summary>
/// The rows of one itemdata/&lt;nnn&gt;.xml (CItemDataTable::LoadItemDataFile, itemdatatable.cpp:743-765) as the install cache
/// keeps them: an id index and each row's own snapshot, so a lookup reads the one row it asks for and never the file's other
/// rows. Built from the parse (<see cref="Write"/>), the rows read back are the parse's rows field for field (the cache
/// check, <see cref="Diff"/>). A row is read on its first lookup and that object is answered from then on.
/// </summary>
sealed class ItemDataFile
{
    // body: count, then count (id, end offset) pairs in id order, then the rows' snapshot bytes one after the other
    readonly byte[] body;
    readonly int[] ids, ends;
    readonly int start;
    readonly ItemData[] read;
    // a parsed file holds its rows already (no cache store, or the file was built in this session)
    readonly Dictionary<int, ItemData> rows;

    public ItemDataFile(Dictionary<int, ItemData> rows) => this.rows = rows;

    ItemDataFile(byte[] body)
    {
        this.body = body;
        int n = BinaryPrimitives.ReadInt32LittleEndian(body);
        if (n < 0 || 4 + 8L * n > body.Length) throw new InvalidDataException("itemdata cache: bad row count");
        ids = new int[n];
        ends = new int[n];
        for (int i = 0, o = 4; i < n; i++, o += 8)
        {
            ids[i] = BinaryPrimitives.ReadInt32LittleEndian(body.AsSpan(o));
            ends[i] = BinaryPrimitives.ReadInt32LittleEndian(body.AsSpan(o + 4));
            if (i > 0 && (ids[i] <= ids[i - 1] || ends[i] < ends[i - 1])) throw new InvalidDataException("itemdata cache: bad index");
        }
        start = 4 + 8 * n;
        if (n > 0 && start + ends[n - 1] != body.Length) throw new InvalidDataException("itemdata cache: bad length");
        read = new ItemData[n];
    }

    public int Count => rows?.Count ?? ids.Length;

    /// <summary>The row of <paramref name="id"/>, null when the file has none.</summary>
    public ItemData Get(int id)
    {
        if (rows != null) return rows.TryGetValue(id, out var d) ? d : null;
        int i = Array.BinarySearch(ids, id);
        if (i < 0) return null;
        if (Volatile.Read(ref read[i]) is { } kept) return kept;
        int from = i == 0 ? 0 : ends[i - 1];
        var row = Snapshot.Read<ItemData>(body.AsMemory(start + from, ends[i] - from));
        // two threads reading the row at once keep the first copy (as the parse's files dictionary does)
        return Interlocked.CompareExchange(ref read[i], row, null) ?? row;
    }

    /// <summary>Every row, in id order.</summary>
    public IEnumerable<ItemData> All()
    {
        if (rows != null) { foreach (var id in rows.Keys.Order()) yield return rows[id]; yield break; }
        foreach (var id in ids) yield return Get(id);
    }

    public static byte[] Write(ItemDataFile f)
    {
        var order = f.All().ToList();
        var parts = order.Select(Snapshot.Write).ToList();
        int head = 4 + 8 * parts.Count;
        var body = new byte[head + parts.Sum(p => p.Length)];
        BinaryPrimitives.WriteInt32LittleEndian(body, parts.Count);
        int end = 0;
        for (int i = 0; i < parts.Count; i++)
        {
            parts[i].CopyTo(body, head + end);
            end += parts[i].Length;
            BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(4 + 8 * i), order[i].Id);
            BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(8 + 8 * i), end);
        }
        return body;
    }

    public static ItemDataFile Read(byte[] body) => new(body);

    /// <summary>The first difference of two files' rows (the ids, then each row's fields), or null.</summary>
    public static string Diff(ItemDataFile a, ItemDataFile b)
    {
        var ra = a.All().ToList();
        var rb = b.All().ToList();
        if (ra.Count != rb.Count) return $"rows {ra.Count} != {rb.Count}";
        for (int i = 0; i < ra.Count; i++)
            if (Snapshot.Diff(ra[i], rb[i]) is { } d) return $"item {ra[i].Id}: {d}";
        return null;
    }
}
