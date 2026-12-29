using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Ms2Godot.Tests;

/// <summary>
/// frame_share's --long MS (with --recording): a line in OUT.long.txt for each frame whose main thread worked that long, while the
/// recording plays (the settling before the first round too: the other players' first arrivals are in it): what of it was compiling,
/// the collector's pause, and the parts of a player's arrival and of the packets (<see cref="SpawnCost"/>). --methods adds the names
/// of the methods the main thread compiled in it (they come from the runtime's event stream, which slows the run: for names, not for times).
/// </summary>
public partial class FrameShareCheck
{
    double longMs;
    readonly List<(double At, string Text, long From, long To)> longFrames = new();
    long longFrom, longCpu, longReady, longBytes, longJits;
    TimeSpan longJit, longPause;
    CompiledNames compiledNames;

    /// <summary>The methods the runtime starts to compile, with their time and thread.</summary>
    sealed class CompiledNames : EventListener
    {
        public readonly List<(long At, long Thread, string Name)> All = new();
        protected override void OnEventSourceCreated(EventSource s)
        {
            if (s.Name == "Microsoft-Windows-DotNETRuntime") EnableEvents(s, EventLevel.Verbose, (EventKeywords)0x10);
        }
        protected override void OnEventWritten(EventWrittenEventArgs e)
        {
            if (e.EventName?.StartsWith("MethodJittingStarted", StringComparison.Ordinal) != true) return;
            int ns = e.PayloadNames.IndexOf("MethodNamespace"), name = e.PayloadNames.IndexOf("MethodName");
            lock (All) All.Add((e.TimeStamp.Ticks, e.OSThreadId, $"{e.Payload[ns]}.{e.Payload[name]}"));
        }
    }

    int longThread;

    readonly List<string> longReads = new();

    /// <summary>The entries the main thread reads from the packages, with their time (nested reads count in the outer one).</summary>
    sealed class MainReads(List<string> reads) : Ms2.Formats.Pack.PackSet.IReadWatch
    {
        /// <summary>MS2_READ_STACKS=1: every read with its callers (written beside the long frames).</summary>
        public readonly List<string> Stacks = System.Environment.GetEnvironmentVariable("MS2_READ_STACKS") == "1" ? new() : null;
        readonly int main = Environment.CurrentManagedThreadId;
        string reading;
        long from;
        int depth;
        public void Begin(string archive, string entry)
        {
            if (Environment.CurrentManagedThreadId != main || depth++ > 0) return;
            (reading, from) = (entry, Stopwatch.GetTimestamp());
            SpawnCost.Enter(SpawnCost.Part.Read);
        }
        public void End()
        {
            if (Environment.CurrentManagedThreadId != main || --depth > 0) return;
            SpawnCost.Leave();
            if (Stacks != null)
            {
                var way = string.Join(" < ", new StackTrace(2, false).GetFrames().Select(static f => f.GetMethod()).Where(static m => m?.DeclaringType != null)
                    .Select(static m => $"{m.DeclaringType.Name}.{m.Name}").Where(static n => !n.StartsWith("PackSet.", StringComparison.Ordinal)).Distinct().Take(16));
                Stacks.Add(string.Create(CultureInfo.InvariantCulture, $"{Stopwatch.GetElapsedTime(from).TotalMilliseconds:0.0}\t{reading}\t{way}"));
            }
            reads.Add(string.Create(CultureInfo.InvariantCulture, $"{reading} {Stopwatch.GetElapsedTime(from).TotalMilliseconds:0.0}"));
        }
    }

    /// <summary>At the end of each frame.</summary>
    void LongFrame()
    {
        if (longMs <= 0 || others == null) return;
        if (OperatingSystem.IsLinux() && sched == null) { sched = new FileStream($"/proc/self/task/{gettid()}/schedstat", FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1); longThread = gettid(); Ms2.Formats.Pack.PackSet.Watch = new MainReads(longReads); }
        long was = longCpu, wasReady = longReady, now = DateTime.UtcNow.Ticks, b = GC.GetAllocatedBytesForCurrentThread(), jits = System.Runtime.JitInfo.GetCompiledMethodCount(true);
        ReadSched(sched, ref longCpu, ref longReady);
        var jit = System.Runtime.JitInfo.GetCompilationTime(true);
        var held = GC.GetTotalPauseDuration();
        double core = (longCpu - was) / 1e6;
        if (longFrom != 0 && (core >= longMs || (now - longFrom) / 1e4 > 25))
        {
            var parts = string.Join(", ", Enumerable.Range(0, SpawnCost.Parts).Where(static p => SpawnCost.Ms((SpawnCost.Part)p) >= 0.3).OrderByDescending(static p => SpawnCost.Ticks[p])
                .Select(static p => string.Create(CultureInfo.InvariantCulture, $"{(SpawnCost.Part)p} {SpawnCost.Ms((SpawnCost.Part)p):0.0}/{SpawnCost.Bytes[p] / 1024}K/{SpawnCost.Calls[p]}")));
            double at = Stopwatch.GetElapsedTime(playFrom).TotalSeconds;
            longFrames.Add((at, string.Create(CultureInfo.InvariantCulture,
                $"{at:0.000}\twall {(now - longFrom) / 1e4:0.0}\tcore {core:0.0}\twaited {(longReady - wasReady) / 1e6:0.0}\tcompiled {(jit - longJit).TotalMilliseconds:0.0}/{jits - longJits}\tcollector {(held - longPause).TotalMilliseconds:0.0}\tbytes {(b - longBytes) / 1024}K\tdressed {SpawnCost.Calls[(int)SpawnCost.Part.Skeleton]}\t{parts}\t{string.Join("; ", longReads.Take(12))}\trest {restFrom} {restTo}"), longFrom, now));
        }
        longReads.Clear();
        longFrom = now; longBytes = GC.GetAllocatedBytesForCurrentThread(); longJit = jit; longJits = jits; longPause = held;
        SpawnCost.Reset(); SpawnCost.On = true;
    }

    void WriteLong()
    {
        if (longMs <= 0 || outFile == null) return;
        SpawnCost.On = false;
        if (Ms2.Formats.Pack.PackSet.Watch is MainReads { Stacks: { } stacks }) File.WriteAllLines(outFile + ".reads.txt", stacks);
        Ms2.Formats.Pack.PackSet.Watch = null;
        if (compiledNames != null) System.Threading.Thread.Sleep(1500);   // the stream runs behind
        using var w = new StreamWriter(outFile + ".long.txt");
        File.WriteAllLines(outFile + ".turns.txt", Net.RemoteLayer.Turns.Select(t => string.Create(CultureInfo.InvariantCulture, $"{t.Frames}\t{t.Ms:0.0}\t{(t.Since - playFrom) / 1e6:0.0}\t{t.ObjectId}")));
        foreach (var (_, text, from, to) in longFrames)
        {
            w.WriteLine(text);
            if (compiledNames == null) continue;
            lock (compiledNames.All)
                foreach (var (_, _, name) in compiledNames.All.Where(m => m.Thread == longThread && m.At >= from && m.At < to)) w.WriteLine("\t\t" + name);
        }
        Godot.GD.Print($"frame share: {longFrames.Count} frames of {longMs} ms and more to {outFile}.long.txt");
    }
}
