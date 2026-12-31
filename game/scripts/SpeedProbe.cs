using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime;
using System.Text;
using System.Threading;
using Godot;

namespace Ms2Godot;

/// <summary>
/// Diagnostic, off unless MS2_SPEEDPROBE=&lt;tsv path&gt; is set (FrameRateClock adds it at start-up): where the time of a start,
/// a login and a load goes, by the wall clock (seconds since 1970, the clock of the phone's log). A thread of its own writes a row every 100 ms:
/// <code>T  time  frames drawn  longest frame ms  methods compiled  compile ms (all threads)  CPU ms of the process  of the main thread  collections 0/2  pause ms</code>
/// all but the longest frame since the start, and between them a row for each packet (<see cref="Ms2.Net.PacketTrace"/>):
/// <code>P  time  &gt;|&lt;|h  opcode  bytes  handling ms</code>
/// Mono counts what it compiles for the whole process only, so the frame recorders' own columns stay 0 there.
/// </summary>
public sealed partial class SpeedProbe : Node
{
    public static string OutPath => TestHooks.Env(Hook.SPEEDPROBE);
    public static bool Enabled => !string.IsNullOrEmpty(OutPath);

    readonly ConcurrentQueue<string> packets = new();
    int frames; double longest; long last;
    readonly object frameLock = new();
    volatile bool stop;
    Thread writer;

    static string Now() => ((DateTime.UtcNow - DateTime.UnixEpoch).TotalSeconds).ToString("F3", CultureInfo.InvariantCulture);
    static string F(double v) => v.ToString("F1", CultureInfo.InvariantCulture);

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        ProcessPriority = int.MinValue;
        Ms2.Net.PacketTrace.Seen = (kind, op, bytes, ms) => packets.Enqueue($"P\t{Now()}\t{kind}\t0x{op:X4}\t{bytes}\t{ms.ToString("F2", CultureInfo.InvariantCulture)}\n");
        int main = OperatingSystem.IsLinux() || OperatingSystem.IsAndroid() ? MainThreadId() : 0;
        writer = new Thread(() => Run(OutPath, main)) { IsBackground = true, Name = "speed-probe", Priority = ThreadPriority.AboveNormal };
        writer.Start();
    }

    static int MainThreadId()
    {
        try { return int.Parse(new FileInfo("/proc/thread-self").LinkTarget?.Split('/')[^1] ?? "0", CultureInfo.InvariantCulture); }
        catch (Exception e) when (e is IOException or FormatException or UnauthorizedAccessException) { return 0; }
    }

    static double MainCpuMs(int id)
    {
        if (id == 0) return 0;
        try { return long.Parse(File.ReadAllText($"/proc/self/task/{id}/schedstat").Split(' ')[0], CultureInfo.InvariantCulture) / 1e6; }
        catch (Exception e) when (e is IOException or FormatException or UnauthorizedAccessException) { return 0; }
    }

    public override void _Process(double delta)
    {
        long now = Stopwatch.GetTimestamp();
        lock (frameLock) { frames++; if (last != 0) longest = Math.Max(longest, (now - last) * 1000.0 / Stopwatch.Frequency); }
        last = now;
    }

    void Run(string path, int main)
    {
        using var file = new StreamWriter(path, append: false, Encoding.UTF8, 1 << 16);
        using var self = Process.GetCurrentProcess();
        while (!stop)
        {
            Thread.Sleep(100);
            while (packets.TryDequeue(out var row)) file.Write(row);
            int f; double l;
            lock (frameLock) { f = frames; l = longest; longest = 0; }
            self.Refresh();
            file.Write($"T\t{Now()}\t{f}\t{F(l)}\t{JitInfo.GetCompiledMethodCount()}\t{F(JitInfo.GetCompilationTime().TotalMilliseconds)}\t{F(self.TotalProcessorTime.TotalMilliseconds)}\t{F(MainCpuMs(main))}\t{GC.CollectionCount(0)}/{GC.CollectionCount(2)}\t{F(GC.GetTotalPauseDuration().TotalMilliseconds)}\n");
            file.Flush();
        }
    }

    public override void _ExitTree()
    {
        stop = true;
        Ms2.Net.PacketTrace.Seen = null;
        writer?.Join(1000);
    }
}
