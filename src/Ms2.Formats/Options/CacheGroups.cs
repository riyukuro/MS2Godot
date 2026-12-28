using System.Globalization;

namespace Ms2.Formats.Options;

/// <summary>
/// Which of a processor's cache groups the two busiest threads (the main and the render thread) are best kept on. On a
/// processor whose cores share more than one last-level cache the system moves a thread between the groups dozens of times a
/// second, and what one of the two wrote for the other then lies in the wrong cache. Nothing here is for a processor with one
/// group, as most have. Pure: the caller reads the system's files and sets the threads.
/// </summary>
public static class CacheGroups
{
    /// <summary>A group: its logical processors and the size of the cache they share, in KB.</summary>
    public sealed record Group(int[] Cpus, int CacheKb);

    /// <summary>A group is taken while at least this share of it is free of other work, and left under <see cref="LeaveFree"/>.</summary>
    public const double TakeFree = 0.6, LeaveFree = 0.35;

    /// <summary>The processors of a list as the system writes it ("0-7,16-23"); empty for one that does not read.</summary>
    public static int[] Cpus(string? list)
    {
        var all = new SortedSet<int>();
        foreach (var part in (list ?? "").Trim().Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var ends = part.Split('-');
            if (!int.TryParse(ends[0], NumberStyles.None, CultureInfo.InvariantCulture, out int a)
                || !int.TryParse(ends[^1], NumberStyles.None, CultureInfo.InvariantCulture, out int b) || ends.Length > 2 || b < a || b >= 1024) return [];
            for (int c = a; c <= b; c++) all.Add(c);
        }
        return [.. all];
    }

    /// <summary>The groups worth choosing between: none with fewer than two, or when one of them has under eight logical
    /// processors: two busy threads need room beside the system's own work.</summary>
    public static IReadOnlyList<Group> Usable(IEnumerable<(string Cpus, string Size)> caches)
    {
        var groups = new List<Group>();
        foreach (var (list, size) in caches)
        {
            var cpus = Cpus(list);
            if (cpus.Length == 0 || groups.Exists(g => g.Cpus[0] == cpus[0])) continue;
            int.TryParse(size.Trim().TrimEnd('K'), NumberStyles.None, CultureInfo.InvariantCulture, out int kb);
            groups.Add(new Group(cpus, kb));
        }
        return groups.Count < 2 || groups.Exists(g => g.Cpus.Length < 8) ? [] : groups;
    }

    /// <summary>
    /// The group to keep the two threads on now, or -1 for none (the system places them freely). <paramref name="busy"/> is the
    /// share of the last seconds each group's processors worked, <paramref name="own"/> what of it was the two threads' own, in
    /// processors. The group they are on stays while it has room; else the one with the largest cache among those with room, the
    /// freer one of two equal ones.
    /// </summary>
    public static int Choose(IReadOnlyList<Group> groups, IReadOnlyList<double> busy, int current, double own)
    {
        double Free(int i) => 1 - Math.Max(0, busy[i] - (i == current ? own / groups[i].Cpus.Length : 0));
        if (current >= 0 && Free(current) >= LeaveFree) return current;
        int best = -1;
        for (int i = 0; i < groups.Count; i++)
        {
            if (i == current || Free(i) < TakeFree) continue;
            if (best < 0 || groups[i].CacheKb > groups[best].CacheKb || groups[i].CacheKb == groups[best].CacheKb && Free(i) > Free(best)) best = i;
        }
        return best;
    }

    /// <summary>Each group's share of work between two readings of the system's per-processor counters (/proc/stat), and the
    /// processors it lists; <paramref name="last"/> takes the new counters. False without a reading before.</summary>
    public static bool Busy(string stat, IReadOnlyList<Group> groups, Dictionary<int, (long Work, long All)> last, double[] busy)
    {
        var now = new Dictionary<int, (long Work, long All)>();
        foreach (var line in stat.Split('\n'))
        {
            if (!line.StartsWith("cpu", StringComparison.Ordinal) || line.Length < 5 || !char.IsAsciiDigit(line[3])) continue;
            var f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (f.Length < 8 || !int.TryParse(f[0].AsSpan(3), out int cpu)) continue;
            long all = 0, idle = 0;
            for (int i = 1; i <= Math.Min(8, f.Length - 1); i++)
            {
                if (!long.TryParse(f[i], out long v)) return false;
                all += v;
                if (i is 4 or 5) idle += v;   // idle and waiting for a disk
            }
            now[cpu] = (all - idle, all);
        }
        bool ready = last.Count > 0;
        for (int g = 0; g < groups.Count; g++)
        {
            long work = 0, all = 0;
            foreach (int c in groups[g].Cpus)
            {
                if (!now.TryGetValue(c, out var n) || !last.TryGetValue(c, out var l)) continue;
                work += n.Work - l.Work; all += n.All - l.All;
            }
            busy[g] = all > 0 ? (double)work / all : 0;
        }
        last.Clear();
        foreach (var (c, v) in now) last[c] = v;
        return ready;
    }
}
