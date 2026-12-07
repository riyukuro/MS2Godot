namespace Ms2.Ui;

/// <summary>
/// A cache of at most <see cref="Capacity"/> entries: the one used longest ago goes when a new one comes in. For the
/// downloaded pictures' textures (one per distinct picture seen, otherwise kept for the whole run). An entry dropped
/// here is only no longer held by the cache: a view that still shows it keeps its own reference. A value the cache lets
/// go (pushed out, replaced by another value or removed) is handed to the evict callback, which drops the cache's own
/// handle on it (a texture's managed wrapper is disposed; the engine texture lives on while a view uses it).
/// </summary>
public sealed class LruCache<TKey, TValue> where TKey : notnull
{
    readonly Dictionary<TKey, LinkedListNode<(TKey Key, TValue Value)>> map;
    readonly LinkedList<(TKey Key, TValue Value)> order = new();

    readonly Action<TValue> onEvict;

    public LruCache(int capacity, IEqualityComparer<TKey> comparer = null, Action<TValue> onEvict = null)
    {
        if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
        Capacity = capacity;
        map = new Dictionary<TKey, LinkedListNode<(TKey, TValue)>>(comparer);
        this.onEvict = onEvict;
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
        if (map.TryGetValue(key, out var node))
        {
            var old = node.Value.Value;
            order.Remove(node);
            node.Value = (key, value);
            order.AddFirst(node);
            if (!EqualityComparer<TValue>.Default.Equals(old, value)) onEvict?.Invoke(old);
            return;
        }
        map[key] = order.AddFirst((key, value));
        if (map.Count > Capacity)
        {
            var last = order.Last!;
            order.RemoveLast();
            map.Remove(last.Value.Key);
            onEvict?.Invoke(last.Value.Value);
        }
    }

    public bool Remove(TKey key)
    {
        if (!map.Remove(key, out var node)) return false;
        order.Remove(node);
        onEvict?.Invoke(node.Value.Value);
        return true;
    }

    /// <summary>Evicts every entry, invoking the evict callback on each value.</summary>
    public void Clear()
    {
        if (onEvict != null)
            for (var n = order.First; n != null; n = n.Next)
                onEvict(n.Value.Value);
        order.Clear();
        map.Clear();
    }
}
