using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using Godot;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// The spread of the frame times (MS2_CENSUS_SPREAD=1, tools/perfgate/spread.sh): how far the worst 1 % and the worst
/// 0.1 % of the measured frames are over the median. Only the clock is read in a measured frame: the census's render times
/// wait on the render thread every frame, and its per-window lines are work of their own, which would be the worst frames.
/// With the engine's --fixed-fps every run does the same work in the same frame.
/// <list type="bullet">
/// <item>MS2_CENSUS_WINDOWS=1: the perf gate's windows opened and closed in turn. The warm-up ends with one round, so the
/// measured opens are repeats; the first opens' worst frames are in a line of their own.</item>
/// <item>MS2_CENSUS_SPREAD_LOSS=ms[:every]: every so many frames (100 without a number) wait that long: a loss made on
/// purpose, to see that the limit catches it.</item>
/// </list>
/// </summary>
public sealed partial class GpuCensus
{
    readonly bool spread = Env("MS2_CENSUS_SPREAD") == "1";
    readonly bool windows = Env("MS2_CENSUS_WINDOWS") == "1";
    // a window is open for OpenFrames of its WindowFrames
    const int WindowFrames = 90, OpenFrames = 60;
    double[] spreadMs;
    double[] firstOpen;
    long spreadLast, spreadStart, lossTicks;
    int lossEvery;
    HudScene windowHud;
    CpuTimes cpu0;
    int spreadGc0, spreadGc1, spreadGc2, spreadJit;

    void TickWindows()
    {
        int round = HudScene.GateDialogs.Length * WindowFrames, f = frame - SpawnAt - (warm - round);
        if (f < 0) return;
        windowHud ??= GetTree().CurrentScene as HudScene;
        string d = HudScene.GateDialogs[f / WindowFrames % HudScene.GateDialogs.Length];
        if (f % WindowFrames == 0) windowHud.PerfToggle(d, true);
        else if (f % WindowFrames == OpenFrames) windowHud.PerfToggle(d, false);
    }

    /// <summary>One frame: <paramref name="n"/> 1 to the frame count are the measured ones.</summary>
    void SpreadFrame(int n)
    {
        if (spreadMs == null)
        {
            spreadMs = new double[frames];
            firstOpen = new double[HudScene.GateDialogs.Length];
            var loss = Env("MS2_CENSUS_SPREAD_LOSS").Split(':');
            if (loss[0].Length > 0) lossTicks = (long)(double.Parse(loss[0], CultureInfo.InvariantCulture) / 1000 * Stopwatch.Frequency);
            lossEvery = loss.Length > 1 ? int.Parse(loss[1]) : 100;
        }
        if (lossTicks > 0 && n > 0 && n % lossEvery == 0)
            for (long from = Stopwatch.GetTimestamp(); Stopwatch.GetTimestamp() - from < lossTicks;) { }
        long now = Stopwatch.GetTimestamp();
        double took = (now - spreadLast) * 1000.0 / Stopwatch.Frequency;
        spreadLast = now;
        if (n > 0) spreadMs[n - 1] = took;
        else if (windows && n + firstOpen.Length * WindowFrames is > 0 and var f)
        {
            // a window opened in frame f is in the time read one frame later
            ref double worst = ref firstOpen[(f - 1) / WindowFrames];
            worst = Math.Max(worst, took);
        }
        if (n == 0)
        {
            spreadGc0 = GC.CollectionCount(0); spreadGc1 = GC.CollectionCount(1); spreadGc2 = GC.CollectionCount(2);
            spreadJit = (int)System.Runtime.JitInfo.GetCompiledMethodCount();
            cpu0 = CpuTimes.Read();
            spreadStart = spreadLast = Stopwatch.GetTimestamp();
        }
        if (n == frames) SpreadEnd();
    }

    void SpreadEnd()
    {
        double wall = Stopwatch.GetElapsedTime(spreadStart).TotalSeconds;
        var cpu1 = CpuTimes.Read();
        // the other programs' share of the machine, in cores: a measurement is worth nothing on a busy one
        string other = cpu0 == null || cpu1 == null ? "-" : Num(Math.Max(0, cpu1.Machine - cpu0.Machine - (cpu1.Own - cpu0.Own)) / wall);
        var sorted = spreadMs.Order().ToArray();
        double median = (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
        double Worst(int share) => sorted.AsSpan(^Math.Max(1, sorted.Length / share)..).ToArray().Average();
        GD.Print($"census-spread {name} frames {frames} median {Num(median)} mean {Num(sorted.Average())} worst1 {Num(Worst(100))} worst01 {Num(Worst(1000))} max {Num(sorted[^1])} " +
                 $"other_cores {other} cores {System.Environment.ProcessorCount} gc0 {GC.CollectionCount(0) - spreadGc0} gc1 {GC.CollectionCount(1) - spreadGc1} gc2 {GC.CollectionCount(2) - spreadGc2} jit {System.Runtime.JitInfo.GetCompiledMethodCount() - spreadJit}");
        if (windows) GD.Print($"census-spread-first {name} {string.Join(" ", HudScene.GateDialogs.Select((d, i) => $"{d} {Num(firstOpen[i])}"))}");
        // which frames the worst ones are: the same ones in every run are the game's own work
        var worst = new StringBuilder();
        foreach (int i in Enumerable.Range(0, frames).OrderByDescending(i => spreadMs[i]).Take(Math.Max(1, frames / 100))) worst.Append(CultureInfo.InvariantCulture, $" {i + 1}:{spreadMs[i]:F1}");
        GD.Print($"census-spread-worst {name}{worst}");
        // every frame's time in its order: the tool takes its values from these, and other shares can be worked out later
        GD.Print($"census-spread-times {name} {string.Join(" ", spreadMs.Select(Num))}");
        var size = DisplayServer.WindowGetSize();
        GD.Print($"census-spread-device {name} {size.X}x{size.Y} vsync {DisplayServer.WindowGetVsyncMode()} | {RenderProbe.Device()}");
        if (Env("MS2_CENSUS_SHOT").Length > 0) GetViewport().GetTexture().GetImage().SavePng(Env("MS2_CENSUS_SHOT"));
        GetTree().Quit();
    }

    static string Num(double v) => v.ToString("F3", CultureInfo.InvariantCulture);

    /// <summary>The CPU seconds the machine and this process have used (Linux /proc; null elsewhere).</summary>
    sealed record CpuTimes(double Machine, double Own)
    {
        public static CpuTimes Read()
        {
            try
            {
                if (!System.IO.File.Exists("/proc/stat")) return null;
                // "cpu  user nice system idle iowait irq softirq steal ...", in ticks of 10 ms
                var all = System.IO.File.ReadLines("/proc/stat").First().Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(long.Parse).ToArray();
                return new((all[0] + all[1] + all[2] + all[5] + all[6]) / 100.0, Process.GetCurrentProcess().TotalProcessorTime.TotalSeconds);
            }
            catch (Exception e) when (e is System.IO.IOException or FormatException or IndexOutOfRangeException or UnauthorizedAccessException or InvalidOperationException)
            {
                GD.PushWarning("census: no machine times: " + e.Message);
                return null;
            }
        }
    }
}
