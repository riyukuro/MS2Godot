using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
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
    const int EverySeconds = 5, Once = System.Threading.Timeout.Infinite, MaskBytes = 128;   // 1024 processors, the C library's cpu_set_t

    [DllImport("libc", EntryPoint = "sched_getaffinity")] static extern int GetAffinity(int thread, nint size, byte[] mask);
    [DllImport("libc", EntryPoint = "sched_setaffinity")] static extern int SetAffinity(int thread, nint size, byte[] mask);
    [DllImport("libc", EntryPoint = "gettid")] static extern int ThreadId();

    static readonly Dictionary<int, (long, long)> counters = new();
    static IReadOnlyList<CacheGroups.Group> groups;
    static byte[] all;
    static byte[][] masks;
    static double[] busy;
    static int main, render, current = -1;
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
        try
        {
            groups = CacheGroups.Usable(Caches());
            if (groups.Count == 0) return;
            all = new byte[MaskBytes];
            main = ThreadId();
            if (GetAffinity(main, MaskBytes, all) < 0) return;
            var online = Mask(CacheGroups.Cpus(File.ReadAllText("/sys/devices/system/cpu/online")));
            if (!online.AsSpan().SequenceEqual(all)) return;   // held to some processors by the player or a container
            masks = new byte[groups.Count][];
            for (int i = 0; i < masks.Length; i++) masks[i] = Mask(groups[i].Cpus);
            busy = new double[groups.Count];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or DllNotFoundException or EntryPointNotFoundException) { return; }
        RenderingServer.CallOnRenderThread(Callable.From(static () =>
        {
            render = ThreadId();
            if (render != main) timer = new System.Threading.Timer(static _ => Look(), null, 1000, Once);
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

    static byte[] Mask(int[] cpus)
    {
        var m = new byte[MaskBytes];
        foreach (int c in cpus) m[c >> 3] |= (byte)(1 << (c & 7));
        return m;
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
                int next = CacheGroups.Choose(groups, busy, current, own);
                if (next != current)
                {
                    var mask = next < 0 ? all : masks[next];
                    if (SetAffinity(main, MaskBytes, mask) != 0 | SetAffinity(render, MaskBytes, mask) != 0) { Free(); return; }   // not allowed here
                    EngineCalls.Print(next < 0 ? "cache groups: the main and render thread go free" : $"cache groups: the main and render thread stay on group {next} of {groups.Count} ({groups[next].CacheKb / 1024} MB)");
                }
                current = next;
                if (current >= 0) FreeOthers();
            }
            timer.Change(ready ? EverySeconds * 1000 : 1000, Once);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or IndexOutOfRangeException) { Free(); }
    }

    static void Free()
    {
        SetAffinity(main, MaskBytes, all);
        SetAffinity(render, MaskBytes, all);
    }

    /// <summary>A thread takes the processors of the one that starts it: those the main or the render thread started since go free.</summary>
    static void FreeOthers()
    {
        var mask = new byte[MaskBytes];
        foreach (var dir in Directory.EnumerateDirectories("/proc/self/task"))
        {
            if (!int.TryParse(Path.GetFileName(dir.AsSpan()), out int id) || id == main || id == render) continue;
            Array.Clear(mask);
            if (GetAffinity(id, MaskBytes, mask) > 0 && mask.AsSpan().SequenceEqual(masks[current])) SetAffinity(id, MaskBytes, all);
        }
    }

    /// <summary>The seconds a thread worked so far.</summary>
    static double Worked(int thread) => long.Parse(File.ReadAllText($"/proc/self/task/{thread}/schedstat").Split(' ')[0]) / 1e9;
}
