using System.Collections.Concurrent;

namespace Ms2.Formats.Text;

/// <summary>
/// The rows of one table file (<see cref="PackedRows"/>), each made from its own element on its first lookup; that object is answered
/// from then on.
/// </summary>
public sealed class LazyRows<T> where T : class
{
    readonly PackedRows rows;
    readonly Func<TableXml.Node, TableXml.Node> pick;
    readonly Func<int, TableXml.Node, T> make;
    // null for a row that has no element to be made from
    readonly ConcurrentDictionary<int, T> made = new(1, 0);

    /// <summary>A file the pack does not have.</summary>
    public static readonly LazyRows<T> None = new(PackedRows.None, null, null);

    /// <param name="pick">the element a row is made from (its environment), default when it has none: no row</param>
    /// <param name="make">the row of an id and that element, called on any thread; the element is good for the call only</param>
    public LazyRows(PackedRows rows, Func<TableXml.Node, TableXml.Node> pick, Func<int, TableXml.Node, T> make)
    {
        this.rows = rows; this.pick = pick; this.make = make;
    }

    /// <summary>The ids that have a row. It reads every row: for the checks, not the game.</summary>
    public IEnumerable<int> Ids => rows.Ids.Where(id => rows.Read(id, e => pick(e).Exists ? this : null) != null);

    /// <summary>The row of <paramref name="id"/>, null when the file has none. Any thread; one object per id.</summary>
    public T Get(int id)
    {
        if (made.TryGetValue(id, out var kept)) return kept;
        return rows.Has(id) ? Make(id) : null;
    }

    // apart from Get: what the lambda holds is allocated where its method begins, and an answer that is there costs nothing
    T Make(int id) => made.GetOrAdd(id, rows.Read(id, e => pick(e) is { Exists: true } picked ? make(id, picked) : null));
}
