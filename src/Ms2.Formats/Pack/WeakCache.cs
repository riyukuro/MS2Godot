using System.Collections.Concurrent;

namespace Ms2.Formats.Pack;

/// <summary>
/// Things that are dear to make and kept only while something still holds them, and for <paramref name="linger"/> after the last ask for
/// any of them: what is needed several times one after the other is made once, however soon a collection comes. One key is made by one
/// thread at a time: another that asks for it meanwhile waits and gets the same.
/// </summary>
public sealed class WeakCache<T>(TimeSpan linger) where T : class
{
    sealed class Slot { public readonly WeakReference<T> Held = new(null); }

    readonly ConcurrentDictionary<string, Slot> slots = new();
    readonly HashSet<T> recent = new(ReferenceEqualityComparer.Instance);
    Timer end;

    /// <summary>What is held under <paramref name="key"/>, else what <paramref name="make"/> gives; a null is not kept.</summary>
    public T Get(string key, Func<string, T> make)
    {
        var slot = slots.GetOrAdd(key, static _ => new Slot());
        lock (slot)
        {
            if (!slot.Held.TryGetTarget(out var held))
            {
                if ((held = make(key)) == null) return null;
                slot.Held.SetTarget(held);
            }
            Keep(held);
            return held;
        }
    }

    void Keep(T held)
    {
        lock (recent)
        {
            recent.Add(held);
            end ??= new Timer(static c => ((WeakCache<T>)c).LetGo(), this, Timeout.Infinite, Timeout.Infinite);
            end.Change(linger, Timeout.InfiniteTimeSpan);
        }
    }

    void LetGo() { lock (recent) recent.Clear(); }
}
