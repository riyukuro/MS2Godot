using System;
using System.Globalization;

namespace Ms2.Ui;

/// <summary>
/// When a field load ends with the blocking collection that compacts the heap (UiCode.CompactUnderCover): it stops the game for a
/// third of a second behind the loading screen, and gives back the garbage of the load and the gaps of the play before it. So it
/// is run when there is something to give back that the background collection of the other loads leaves, not at every map
/// change. No work of the client's: its heap is not collected.
/// </summary>
public static class LoadMemory
{
    /// <summary>The memory at a load's end, in bytes; 0 for what the system does not say.</summary>
    /// <param name="Heap">The managed heap: what it holds, live or not, or has committed, whichever is more.</param>
    /// <param name="Resident">The process's memory in RAM.</param>
    /// <param name="Physical">The machine's RAM.</param>
    /// <param name="Available">What of it programs could still take (<see cref="FreeRam"/>).</param>
    /// <param name="Mobile">A phone or a tablet: the system ends a game that takes too much.</param>
    public readonly record struct State(long Heap, long Resident, long Physical, long Available, bool Mobile);

    const long MB = 1L << 20;

    /// <summary>
    /// The RAM programs could still take. Godot's OS.GetMemoryInfo does not say it under "available": on Windows that is the
    /// commit limit (all RAM and the page file, taken or not), on Linux and Android the unused RAM plus the swap, without the file cache
    /// the system gives up at once. So it is "free" on Windows (its available physical memory) and on a Mac, and MemAvailable of
    /// /proc/meminfo on Linux and Android.
    /// </summary>
    /// <param name="free">OS.GetMemoryInfo's "free".</param>
    /// <param name="memInfo">The text of /proc/meminfo, null on a system without one.</param>
    /// <returns>Bytes; 0 when it is not known.</returns>
    public static long FreeRam(long free, string? memInfo)
    {
        if (memInfo == null) return Math.Max(0, free);
        const string key = "MemAvailable:";
        foreach (var line in memInfo.AsSpan().EnumerateLines())
        {
            if (!line.StartsWith(key, StringComparison.Ordinal)) continue;
            var value = line[key.Length..].Trim();
            int end = value.IndexOf(' ');
            return long.TryParse(end < 0 ? value : value[..end], NumberStyles.None, CultureInfo.InvariantCulture, out long kb) ? kb << 10 : 0;
        }
        return 0;
    }

    /// <summary>A phone sold with 8 GB says a little less: up to it, every load collects.</summary>
    const long SmallMobile = 8L << 30;

    /// <summary>The bytes the heap may grow: a sixteenth of the free memory, 256 to 512 MB (a load leaves 100 to 150 MB of garbage).</summary>
    public static long Room(in State now) => now.Available <= 0 ? 256 * MB : Math.Clamp(now.Available / 16, 256 * MB, 512 * MB);

    /// <summary>Little RAM is left: less than an eighth of it, or than 2 GB on a machine with more than 16.</summary>
    public static bool Short(in State now) => now.Available > 0 && now.Physical > 0 && now.Available < Math.Min(now.Physical / 8, 2048 * MB);

    /// <summary>
    /// Whether this load collects. <paramref name="least"/>: the least memory a collection has left (<see cref="Least"/>), null
    /// before the first one, which always runs (the start-up's garbage). The whole process may grow by twice the heap's room: a texture or a mesh
    /// that a dead object still holds goes with that object, and does not show in the heap.
    /// </summary>
    public static bool Collects(in State now, in State? least)
    {
        if (least is not { } from) return true;
        if (Short(now) || now.Mobile && now.Physical <= SmallMobile) return true;
        long room = Room(now);
        return now.Heap - from.Heap >= room || now.Resident - from.Resident >= 2 * room;
    }

    /// <summary>What the next loads are compared with after a collection that left <paramref name="after"/>. Not simply that: a
    /// collection leaves what waits for its finalizer (150 MB after a dozen loads), and the level would go up with it each time.</summary>
    public static State Least(in State after, in State? before) =>
        before is { } b ? after with { Heap = Math.Min(after.Heap, b.Heap), Resident = Math.Min(after.Resident, b.Resident) } : after;
}
