namespace Ms2.Ui;

/// <summary>
/// A cache of at most <see cref="Capacity"/> entries: the one used longest ago goes when a new one comes in. For the
/// downloaded pictures' textures (one per distinct picture seen, otherwise kept for the whole run). An entry dropped
/// here is only no longer held by the cache: a view that still shows it keeps its own reference.
/// </summary>
public sealed class LruCache<TKey, TValue> where TKey : notnull
{
    readonly Dictionary<TKey, LinkedListNode<(TKey Key, TValue Value)>> map;
    readonly LinkedList<(TKey Key, TValue Value)> order = new();

    public LruCache(int capacity, IEqualityComparer<TKey> comparer = null)
    {
        if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
        Capacity = capacity;
        map = new Dictionary<TKey, LinkedListNode<(TKey, TValue)>>(comparer);
    }

    public int Capacity { get; }
    public int Count => map.Count;

    public bool TryGetValue(TKey key, out TValue value)
    {
        if (!map.TryGetValue(key, out var node)) { value = default; return false; }
        order.Remove(node);
        order.AddFirst(node);
        value = node.Value.Value;
        return true;
    }

    public void Set(TKey key, TValue value)
    {
        if (map.TryGetValue(key, out var node)) { order.Remove(node); node.Value = (key, value); order.AddFirst(node); return; }
        map[key] = order.AddFirst((key, value));
        if (map.Count > Capacity)
        {
            var last = order.Last!;
            order.RemoveLast();
            map.Remove(last.Value.Key);
        }
    }

    public bool Remove(TKey key)
    {
        if (!map.Remove(key, out var node)) return false;
        order.Remove(node);
        return true;
    }
}
