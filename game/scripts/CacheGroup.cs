using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Ms2.Formats.Options;

namespace Ms2Godot;

/// <summary>
/// Linux, a processor with two or more cache groups (<see cref="CacheGroups"/>): keeps the main and the render thread on the
/// processors of one group, so what one writes for the other lies in the cache both share. Only those two; the workers, the
/// sound and the driver's threads stay where the system puts them. Every <see cref="EverySeconds"/> a worker looks whether other
/// programs filled that group, and then takes the other one or lets the two go. Does nothing on a processor with one group,
/// where the process is held to some processors already (the player's own taskset, a container), on Android, or with
/// <see cref="Settings.CacheGroupOn"/> off. Measured on a processor with two unequal groups: the worst 1 % of a fight's frames
/// took 0.3 ms less, the average and the median the same.
/// On Windows the same could be asked for with CPU sets (SetThreadSelectedCpuSets, a wish and not a hard limit; the groups are
/// LastLevelCacheIndex of GetSystemCpuSetInformation). Not done, since it was not measured there.
/// </summary>
internal static class CacheGroup
{
    const int EverySeconds = 5, Once = System.Threading.Timeout.Infinite;

    static readonly Dictionary<int, (long, long)> counters = new();
    static IReadOnlyList<CacheGroups.Group> groups;
    static HeldThreads held;
    static double[] busy;
    static int main, render, told = -1;
    static double ownBefore;
    static long ownAt;
    static bool started;
    static System.Threading.Timer timer;

    /// <summary>Main thread, at each field: starts it once.</summary>
    internal static void Start()
    {
        if (started) return;
        started = true;
        if (!OperatingSystem.IsLinux() || OperatingSystem.IsAndroid() || !Settings.CacheGroupOn) return;
        int[] all;
        try
        {
            groups = CacheGroups.Usable(Caches());
            if (groups.Count == 0) return;
            main = HeldThreads.Here;
            all = CacheGroups.Cpus(File.ReadAllText("/sys/devices/system/cpu/online"));
            if (HeldThreads.Of(main) is not { } mine || !mine.AsSpan().SequenceEqual(all)) return;   // held to some processors by the player or a container
            busy = new double[groups.Count];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or DllNotFoundException or EntryPointNotFoundException) { return; }
        RenderingServer.CallOnRenderThread(Callable.From(() =>
        {
            render = HeldThreads.Here;
            if (render == main) return;
            held = new HeldThreads([main, render], all, groups.Select(static g => g.Cpus));
            timer = new System.Threading.Timer(static _ => Look(), null, 1000, Once);
        }));
    }

    static IEnumerable<(string, string)> Caches()
    {
        foreach (int cpu in CacheGroups.Cpus(File.ReadAllText("/sys/devices/system/cpu/online")))
        {
            string cache = $"/sys/devices/system/cpu/cpu{cpu}/cache/index3/";
            if (File.Exists(cache + "shared_cpu_list")) yield return (File.ReadAllText(cache + "shared_cpu_list"), File.ReadAllText(cache + "size"));
        }
    }

    /// <summary>A worker, one at a time: the next look is set at the end of this one.</summary>
    static void Look()
    {
        try
        {
            bool ready = CacheGroups.Busy(File.ReadAllText("/proc/stat"), groups, counters, busy);
            double work = Worked(main) + Worked(render);
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            double own = ownAt == 0 ? 0 : (work - ownBefore) / System.Diagnostics.Stopwatch.GetElapsedTime(ownAt, now).TotalSeconds;
            ownBefore = work;
            ownAt = now;
            if (ready)
            {
                int next = CacheGroups.Choose(groups, busy, held.Group, own);
                bool may = next == held.Group || held.Take(next);
                int on = held.Group;   // free after a program was started since the last look, and while one is
                if (on != told) EngineCalls.Print(on < 0 ? "cache groups: the main and render thread go free" : $"cache groups: the main and render thread stay on group {on} of {groups.Count} ({groups[on].CacheKb / 1024} MB)");
                told = on;
                held.FreeOthers();
                if (!may) return;      // not allowed here: no more looks
            }
            timer.Change(ready ? EverySeconds * 1000 : 1000, Once);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or IndexOutOfRangeException) { LetGo(); }   // no more looks
    }

    static void LetGo()
    {
        held.Take(-1);
        if (told >= 0) EngineCalls.Print("cache groups: the main and render thread go free, the system's numbers do not read");
        told = -1;
        try { held.FreeOthers(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The seconds a thread worked so far.</summary>
    static double Worked(int thread) => long.Parse(File.ReadAllText($"/proc/self/task/{thread}/schedstat").Split(' ')[0]) / 1e9;
}
