namespace Ms2.Formats.Cache;

/// <summary>
/// Numbers put in order without the library's sort: that one is compiled anew, in the running game, for each pair of value types it is
/// asked for, some twenty methods a pair, while this one is in the built library like any other code.
/// </summary>
public static class IdSort
{
    /// <summary>The places of <paramref name="keys"/> in ascending order, equal ones as they stand; null when they already ascend.</summary>
    public static int[] Order(ReadOnlySpan<long> keys)
    {
        int n = keys.Length, i = 1;
        while (i < n && keys[i - 1] <= keys[i]) i++;
        if (i >= n) return null;
        int[] from = new int[n], to = new int[n];
        for (i = 0; i < n; i++) from[i] = i;
        for (long run = 1; run < n; run *= 2)
        {
            for (long start = 0; start < n; start += 2 * run)
            {
                int a = (int)start, middle = (int)Math.Min(start + run, n), b = middle, end = (int)Math.Min(start + 2 * run, n);
                for (int at = a; at < end; at++)
                    to[at] = b >= end || a < middle && keys[from[a]] <= keys[from[b]] ? from[a++] : from[b++];
            }
            (from, to) = (to, from);
        }
        return from;
    }

    /// <summary>The first place in ascending <paramref name="keys"/> that is not below <paramref name="key"/>; their count when all are.</summary>
    public static int First(ReadOnlySpan<long> keys, long key)
    {
        int lo = 0, hi = keys.Length;
        while (lo < hi)
        {
            int mid = (int)((uint)(lo + hi) >> 1);
            if (keys[mid] < key) lo = mid + 1; else hi = mid;
        }
        return lo;
    }
}
