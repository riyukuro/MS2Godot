using System.Runtime.InteropServices;

namespace Ms2.Formats.Cache;

/// <summary>
/// One array for all that hold the same values and only read them. The window pictures' tracks ask here: most children of a clip stand
/// still for all its frames, and one symbol is read for several windows. The arrays are held weakly, so a window that is
/// let go of takes its own with it.
/// </summary>
public sealed class SameArrays<T> where T : unmanaged
{
    readonly Dictionary<int, List<WeakReference<T[]>>> byHash = new();
    int count, sweepAt = 1024;

    /// <summary>An array of these values that must not be written to: one given before when it is still held, else a new one.</summary>
    public T[] Of(ReadOnlySpan<T> values)
    {
        if (values.IsEmpty) return [];
        var bytes = MemoryMarshal.AsBytes(values);
        var hash = new HashCode();
        hash.AddBytes(bytes);
        int key = hash.ToHashCode();
        lock (byHash)
        {
            if (!byHash.TryGetValue(key, out var held)) byHash[key] = held = new(1);
            foreach (var one in held)
                if (one.TryGetTarget(out var a) && a.Length == values.Length && MemoryMarshal.AsBytes<T>(a).SequenceEqual(bytes)) return a;
            var made = values.ToArray();
            held.Add(new(made));
            if (++count >= sweepAt) Sweep();
            return made;
        }
    }

    /// <summary>How many arrays it knows, those of which nobody holds one any more included until the next sweep.</summary>
    public int Count { get { lock (byHash) return count; } }

    void Sweep()
    {
        count = 0;
        foreach (var (key, held) in byHash)
        {
            held.RemoveAll(static one => !one.TryGetTarget(out _));
            if (held.Count == 0) byHash.Remove(key);        // removing while going through it is allowed
            count += held.Count;
        }
        sweepAt = Math.Max(1024, 2 * count);
    }
}
