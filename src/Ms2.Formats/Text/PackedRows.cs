using System.Buffers;
using System.Globalization;
using System.Runtime.InteropServices;
using Ms2.Formats.Cache;
using Ms2.Formats.Pack;

namespace Ms2.Formats.Text;

/// <summary>
/// The rows of one table file by their "id" (or another number they have), for a table that stays for the session while few of its rows are asked for: the file's
/// text in packed blocks (<see cref="BlockBytes"/>) and where each row lies in it. A row is listed (<see cref="TableXml"/>) for the one who asks, some
/// microseconds; the lists of a whole file with its text took eight times what this holds. Any thread.
/// </summary>
public sealed class PackedRows
{
    readonly struct Place(int id, int start, int length)
    {
        public readonly int Id = id, Start = start, Length = length;
    }

    readonly BlockBytes text;
    readonly Place[] places = [];    // by id; rows of one id in the order they count
    // a file whose rows can not be cut out of its text (none of the client's): the listed file itself
    readonly Dictionary<int, List<TableXml.Node>> listed;

    /// <summary>A file the pack does not have, or one that can not be read.</summary>
    public static readonly PackedRows None = new();
    PackedRows() { }
    PackedRows(BlockBytes text, List<Place> order, bool last) => (this.text, places) = (text, Sorted(order, last));

    /// <summary>
    /// The rows of a file of the packs, taken from it one by one: the file is never in memory as a whole, neither its text nor its list.
    /// Throws what <see cref="TableXml.Read(PackSet, string, string)"/> throws.
    /// </summary>
    /// <param name="element">the name of its rows</param>
    /// <param name="last">of two rows with one id the last counts, not the first</param>
    /// <param name="key">the attribute that is a row's id</param>
    public static PackedRows Read(PackSet packs, string archive, string entry, string element, bool last = false, string key = "id")
    {
        using (var rows = TableXml.Rows(packs, archive, entry))
        using (var text = new BlockBytes.Writer())
        {
            var order = new List<Place>();
            while (rows.Next())
            {
                if (!rows.Row.Is(element) || !Id(rows.Row, key, out int id)) continue;
                order.Add(new Place(id, text.Length, rows.Length));
                text.Write(rows.Text);
            }
            if (!rows.NotPlain) return new(text.ToBlocks(), order, last);
        }
        return new(TableXml.Read(packs, archive, entry), element, last, key);
    }

    static bool Id(TableXml.Node row, string key, out int id) => int.TryParse(row[key], NumberStyles.Integer, CultureInfo.InvariantCulture, out id);

    static Place[] Sorted(List<Place> order, bool last)
    {
        order.Sort(last ? static (a, b) => (a.Id, b.Start).CompareTo((b.Id, a.Start)) : static (a, b) => (a.Id, a.Start).CompareTo((b.Id, b.Start)));
        return order.ToArray();
    }

    /// <param name="file">the listed file, which this takes over</param>
    /// <param name="element">the name of its rows</param>
    /// <param name="last">of two rows with one id the last counts, not the first</param>
    /// <param name="key">the attribute that is a row's id</param>
    public PackedRows(TableXml file, string element, bool last = false, string key = "id")
    {
        var order = new List<Place>();
        bool cut = true;
        foreach (var e in file.Root.Elements(element))
        {
            if (!Id(e, key, out int id)) continue;
            var (start, length) = file.PlaceOf(e);
            if (length == 0) { cut = false; break; }
            order.Add(new Place(id, start, length));
        }
        if (!cut)
        {
            listed = new();
            foreach (var e in file.Root.Elements(element))
                if (Id(e, key, out int id))
                {
                    if (!listed.TryGetValue(id, out var same)) listed[id] = same = new();
                    same.Insert(last ? 0 : same.Count, e);
                }
            file.Keep();
            return;
        }
        places = Sorted(order, last);
        text = file.PackText();
        file.Dispose();
    }

    /// <summary>The ids of the rows (in their order, for a file cut into its rows).</summary>
    public IEnumerable<int> Ids => listed != null ? listed.Keys : places.Select(p => p.Id).Distinct();

    // the first place of the id, or where it would stand
    int First(int id)
    {
        int lo = 0, hi = places.Length;
        while (lo < hi)
        {
            int mid = (lo + hi) >> 1;
            if (places[mid].Id < id) lo = mid + 1; else hi = mid;
        }
        return lo;
    }

    public bool Has(int id) => listed?.ContainsKey(id) ?? (First(id) is var i && i < places.Length && places[i].Id == id);

    /// <summary>The row, listed for this caller, who may keep it; default without one.</summary>
    public TableXml.Node Get(int id)
    {
        if (listed != null) return listed.TryGetValue(id, out var same) ? same[0] : default;
        int i = First(id);
        return i < places.Length && places[i].Id == id ? Open(places[i]).Keep().Root : default;
    }

    /// <summary>The first thing <paramref name="make"/> gives for a row of the id, in the order they count; null without one. The node is
    /// good for the call only.</summary>
    public T Read<T>(int id, Func<TableXml.Node, T> make) where T : class
    {
        if (listed != null)
        {
            if (listed.TryGetValue(id, out var same))
                foreach (var node in same) if (make(node) is { } made) return made;
            return null;
        }
        for (int i = First(id); i < places.Length && places[i].Id == id; i++)
        {
            using var file = Open(places[i]);
            if (make(file.Root) is { } made) return made;
        }
        return null;
    }

    TableXml Open(Place place)
    {
        var bytes = ArrayPool<byte>.Shared.Rent(place.Length);
        text.Read(place.Start, bytes.AsSpan(0, place.Length));
        return TableXml.ReadPooled(bytes, place.Length);
    }
}
