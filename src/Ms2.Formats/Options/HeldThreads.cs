using System.Runtime.InteropServices;

namespace Ms2.Formats.Options;

/// <summary>
/// Linux: some threads of the game kept on one group of the processors (<see cref="Take"/>), and the one way to start another
/// program meanwhile. A new process, and a new thread of the engine or the driver (the runtime frees its own), has the
/// processors of the thread that starts it, for good: a browser opened by a held thread would stay on that group, and a
/// restarted game would take itself for held by the player. So every start of a program goes through <see cref="WhileFree"/>,
/// and the game's own restart, which the engine does at its very end, comes after <see cref="End"/>. Without held threads both
/// do nothing more than the start.
/// </summary>
public sealed class HeldThreads
{
    const int MaskBytes = 128;   // 1024 processors, the C library's cpu_set_t

    [DllImport("libc", EntryPoint = "sched_getaffinity")] static extern int GetAffinity(int thread, nint size, byte[] mask);
    [DllImport("libc", EntryPoint = "sched_setaffinity")] static extern int SetAffinity(int thread, nint size, byte[] mask);
    [DllImport("libc", EntryPoint = "gettid")] static extern int ThreadId();

    static readonly object gate = new();
    static HeldThreads current;
    static int starts;      // programs being started now
    static bool ended;

    readonly int[] threads;
    readonly byte[] all;
    readonly byte[][] groups;
    bool held;              // since the first time: threads started meanwhile can have a group's processors

    /// <summary>The group the threads are on, -1 while they are free.</summary>
    public int Group { get; private set; } = -1;

    /// <summary>The calling thread, as the system counts it.</summary>
    public static int Here => ThreadId();

    /// <summary>The processors a thread may use, null when the system does not say.</summary>
    public static int[] Of(int thread)
    {
        var mask = new byte[MaskBytes];
        return GetAffinity(thread, MaskBytes, mask) < 0 ? null : [.. Enumerable.Range(0, MaskBytes * 8).Where(c => (mask[c >> 3] >> (c & 7) & 1) != 0)];
    }

    /// <summary>These threads are the held ones from now on, free until the first <see cref="Take"/>.</summary>
    public HeldThreads(int[] threads, int[] all, IEnumerable<int[]> groups)
    {
        this.threads = threads;
        this.all = Mask(all);
        this.groups = [.. groups.Select(Mask)];
        lock (gate) current = this;
    }

    static byte[] Mask(int[] cpus)
    {
        var m = new byte[MaskBytes];
        foreach (int c in cpus) m[c >> 3] |= (byte)(1 << (c & 7));
        return m;
    }

    /// <summary>Puts the threads on a group, or lets them go (-1). They stay free while a program is started and after
    /// <see cref="End"/>. False when the system does not allow it: they are free then.</summary>
    public bool Take(int group)
    {
        lock (gate)
        {
            if (group < 0 || starts > 0 || ended) { Free(); return true; }
            held = true;
            foreach (int t in threads)
                if (SetAffinity(t, MaskBytes, groups[group]) != 0) { Free(); return false; }
            Group = group;
            return true;
        }
    }

    void Free()
    {
        if (held) foreach (int t in threads) SetAffinity(t, MaskBytes, all);
        Group = -1;
    }

    /// <summary>The threads the held ones started since go free, whichever group they were started on.</summary>
    public void FreeOthers()
    {
        if (!held) return;
        var mask = new byte[MaskBytes];
        foreach (var dir in Directory.EnumerateDirectories("/proc/self/task"))
            if (int.TryParse(Path.GetFileName(dir.AsSpan()), out int id) && Array.IndexOf(threads, id) < 0) FreeStarted(id, mask);
    }

    void FreeStarted(int id, byte[] mask)
    {
        Array.Clear(mask);
        if (GetAffinity(id, MaskBytes, mask) < 0) return;   // it ended
        foreach (var g in groups) if (mask.AsSpan().SequenceEqual(g)) { SetAffinity(id, MaskBytes, all); return; }
    }

    /// <summary>Starts another program: the held threads are free meanwhile, and so is the calling one, which a held thread may
    /// have started. The next <see cref="Take"/> after it holds them again.</summary>
    public static void WhileFree(Action start)
    {
        lock (gate)
        {
            starts++;
            if (current is { held: true } h) { h.Free(); h.FreeStarted(ThreadId(), new byte[MaskBytes]); }
        }
        try { start(); }
        finally { lock (gate) starts--; }
    }

    /// <summary>The game ends: the threads go free and stay so.</summary>
    public static void End()
    {
        lock (gate)
        {
            ended = true;
            current?.Free();
        }
    }

    /// <summary>For a test: as at the start of the process.</summary>
    internal static void Undo()
    {
        lock (gate)
        {
            current?.Free();
            (current, ended) = (null, false);
        }
    }
}
