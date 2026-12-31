using System.Collections;
using System.Runtime.CompilerServices;

namespace Ms2.Quest;

/// <summary>
/// The rows of a table's entry: read once, never changed. One array and no list object around it, and none at all for an entry without
/// rows, which most entries of a big table are: a list per entry costs 32 bytes before it holds anything. It stands in the library that
/// uses it: one of plain values from another library is in no built file and is compiled in the running game.
/// </summary>
[CollectionBuilder(typeof(FixedRows), nameof(FixedRows.Of))]
public readonly struct FixedRows<T> : IReadOnlyList<T>
{
    readonly T[] rows;      // null for none

    public FixedRows(T[] rows) => this.rows = rows is { Length: > 0 } ? rows : null;

    public int Count => rows?.Length ?? 0;
    public T this[int i] => Span[i];
    public ReadOnlySpan<T> Span => rows;

    public Enumerator GetEnumerator() => new(rows);
    IEnumerator<T> IEnumerable<T>.GetEnumerator() => ((IEnumerable<T>)(rows ?? [])).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => (rows ?? []).GetEnumerator();

    public static implicit operator FixedRows<T>(T[] rows) => new(rows);

    public struct Enumerator
    {
        readonly T[] rows;
        int at;

        internal Enumerator(T[] rows)
        {
            this.rows = rows ?? [];
            at = -1;
        }

        public readonly T Current => rows[at];
        public bool MoveNext() => ++at < rows.Length;
    }
}

public static class FixedRows
{
    public static FixedRows<T> Of<T>(ReadOnlySpan<T> rows) => new(rows.ToArray());

    /// <summary>The rows a reader collected, null for none.</summary>
    public static FixedRows<T> Fixed<T>(this List<T> rows) => new(rows?.ToArray());
}
