using System.Collections.Concurrent;

namespace Ms2.Formats.Pack;

/// <summary>
/// One value per pack set, held by the pack set itself: the value lives as long as its pack set, as with a ConditionalWeakTable keyed
/// on it, but through a strong reference. Each ConditionalWeakTable entry is a dependent handle, and a background GC marks what only
/// such a handle holds inside its final, non-concurrent pause; the session's pack set lives for the whole run, so every pack-keyed
/// cache (parsed tables, documents, atlases, layouts) was marked again inside each of those pauses. Held strongly, it is marked
/// concurrently. The calls are the ConditionalWeakTable ones the callers use, with the same first-one-wins rule for racing creates.
/// </summary>
public sealed class PackCache<T> where T : class
{
    public T GetValue(PackSet pack, Func<PackSet, T> create)
    {
        var owned = pack.Owned;
        if (owned.TryGetValue(this, out var v)) return (T)v;
        return (T)owned.GetOrAdd(this, create(pack));
    }

    /// <summary>The value, made by T's parameterless constructor when missing (ConditionalWeakTable.GetOrCreateValue).</summary>
    public T GetOrCreateValue(PackSet pack) => GetValue(pack, static _ => Activator.CreateInstance<T>());

    public bool TryGetValue(PackSet pack, out T value)
    {
        if (pack.Owned.TryGetValue(this, out var v)) { value = (T)v; return true; }
        value = null;
        return false;
    }

    public bool TryAdd(PackSet pack, T value) => pack.Owned.TryAdd(this, value);

    public void Add(PackSet pack, T value)
    {
        if (!TryAdd(pack, value)) throw new ArgumentException("the pack set already has a value in this cache", nameof(pack));
    }

    public void AddOrUpdate(PackSet pack, T value) => pack.Owned[this] = value;
}
