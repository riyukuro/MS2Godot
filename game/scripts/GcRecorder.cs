using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Ms2Godot;

/// <summary>
/// Diagnostic, off unless MS2_GCLOG=&lt;tsv path&gt; is set (then FrameRateClock starts it at start-up; when off nothing is
/// created). It listens to the runtime's own GC events (EventPipe, in process) and writes one row per collection:
/// <list type="bullet">
/// <item>its index, generation, kind (blocking, background, foreground during a background one) and trigger (the runtime's
///   reason: small or large allocation, induced, low memory ...);</item>
/// <item>the pauses: every suspension of the managed threads (suspend begin to restart end, the time a frame waits), its
///   suspend part, and for a background collection its pauses summed;</item>
/// <item>each generation's size before and after (GC.GetGCMemoryInfo of that index), promoted bytes, pinned objects, GC
///   handles (every Godot wrapper holds one), finalization survivors, compacted or swept;</item>
/// <item>what was allocated since the previous collection, from the runtime's allocation ticks (one per ~100 KB allocated, with
///   the type of the object that crossed the mark): the share on the main thread, the large object heap's share, and the top
///   types by sampled bytes;</item>
/// <item>the objects the finalizer thread ran since the previous collection, counted and named by type (each one outlived a
///   collection to get there). They come one event each, thousands a second, so they are counted, not written.</item>
/// <item>a "tl" row per thread-local collection (runtimes that collect a thread's own heap while only that thread waits report
///   it with event 239, not through a suspension): its time, main thread or not, duration, occupancy before and after.</item>
/// </list>
/// Each row carries the CLOCK_MONOTONIC ns of the pause (StallRecorder's rows use the same clock) and the live harness's step
/// label (<see cref="StallRecorder.Step"/>), so a long frame and the collection inside it can be matched. The events come on the
/// runtime's dispatch thread, a little after the collection; nothing here calls the engine.
/// </summary>
public sealed class GcRecorder : EventListener
{
    public static string OutPath => System.Environment.GetEnvironmentVariable("MS2_GCLOG");
    public static bool Enabled => !string.IsNullOrEmpty(OutPath);

    static GcRecorder instance;

    /// <summary>The frame drew a loading screen (FieldContents.CoverUp), copied by the main thread each frame while recording
    /// (the dispatch thread may not call the engine).</summary>
    public static volatile bool Covered;

    /// <summary>The main thread's per-frame copy of what the dispatch thread may not read itself.</summary>
    public static void Tick()
    {
        if (instance != null) Covered = World.FieldContents.CoverUp;
    }

    /// <summary>Starts the recorder once, from the main thread (its OS thread id is the process id on Linux, where the
    /// engine's main thread is the process's first thread).</summary>
    public static void Start()
    {
        if (!Enabled || instance != null) return;
        instance = new GcRecorder();
        instance.Begin(OutPath);
    }

    const EventKeywords GcKeyword = (EventKeywords)0x1;
    const int GcStart = 1, GcEnd = 2, RestartEEEnd = 3, HeapStats = 4, SuspendEEBegin = 9, AllocTick = 10, SuspendEEEnd = 8, FinalizeObject = 29;
    const int ThreadLocalCollection = 239; // runtimes with thread-local collections (Satori): only the allocating thread waits
    const int TopTypes = 6;

    readonly object gate = new();
    EventSource runtime;
    StreamWriter writer;
    long monoAtStart; DateTime utcAtStart;
    ulong mainTid;

    // the pause in progress (suspend begin .. restart end) and the collections it holds
    DateTime suspendBegin, suspendEnd; bool suspended;
    readonly List<Gc> inPause = new();
    // collections started and not yet ended (a background one spans many pauses and ephemeral ones)
    readonly Dictionary<long, Gc> open = new();
    // allocation ticks since the previous collection
    readonly Dictionary<string, long> typeBytes = new();
    long tickBytes, tickMain, tickLarge, tickPinned;
    // objects finalized since the previous collection, by method table; names found once per type at the row
    readonly Dictionary<long, long> finalized = new();
    readonly Dictionary<long, string> typeNames = new();
    long finalizedCount;
    // one row's text: numbers are formatted into it, not boxed into a Join
    readonly char[] num = new char[32];

    sealed class Gc
    {
        public long Index; public int Gen, Reason, Type;
        public DateTime Start; public double PauseMs, SuspendMs, FirstPauseNs; public int Pauses; public string Step;
        public bool Covered;
    }

    protected override void OnEventSourceCreated(EventSource source)
    {
        // called from the base constructor for the sources that exist already: only remember it here, Begin enables it
        if (source.Name == "Microsoft-Windows-DotNETRuntime") runtime = source;
    }

    void Begin(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".");
        writer = new StreamWriter(path, false, new UTF8Encoding(false)) { AutoFlush = true };
        writer.WriteLine("# gc recorder: " + System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription
            + $", gc {UiCode.GcName}, server {System.Runtime.GCSettings.IsServerGC}, latency {System.Runtime.GCSettings.LatencyMode}"
            + $", concurrent {Ctx("System.GC.Concurrent")}, conserve {Ctx("System.GC.ConserveMemory")}, gen0size {System.Environment.GetEnvironmentVariable("DOTNET_GCgen0size") ?? "-"}"
            + $", heap limit {GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1048576} MiB, cpus {System.Environment.ProcessorCount}");
        writer.WriteLine(string.Join('\t', "kind", "mono_ns", "index", "gen", "type", "reason", "pause_ms", "suspend_ms", "pauses", "step", "covered",
            "gen0_before_kb", "gen0_after_kb", "gen1_before_kb", "gen1_after_kb", "gen2_before_kb", "gen2_after_kb", "loh_before_kb", "loh_after_kb", "poh_after_kb",
            "promoted_kb", "pinned", "handles", "fin_promoted", "compacted", "frag_after_kb", "committed_kb",
            "alloc_kb", "alloc_main_kb", "alloc_loh_kb", "top_types", "finalized", "top_finalized"));
        monoAtStart = MonoNs(); utcAtStart = DateTime.UtcNow;
        mainTid = (ulong)System.Environment.ProcessId;
        if (runtime != null) EnableEvents(runtime, EventLevel.Verbose, GcKeyword);
    }

    static string Ctx(string name) => AppContext.GetData(name)?.ToString() ?? "-";

    static long MonoNs() => (long)(Stopwatch.GetTimestamp() * (1e9 / Stopwatch.Frequency));

    long ToMono(DateTime utc) => monoAtStart + (long)((utc.ToUniversalTime() - utcAtStart).TotalMilliseconds * 1e6);

    static object Get(EventWrittenEventArgs e, string name)
    {
        var names = e.PayloadNames;
        if (names == null) return null;
        for (int i = 0; i < names.Count; i++) if (names[i] == name) return e.Payload[i];
        return null;
    }

    static long Num(EventWrittenEventArgs e, string name) => Get(e, name) switch
    {
        null => 0, uint u => u, int i => i, ulong ul => (long)ul, long l => l, ushort us => us, byte b => b, nint p => p, nuint up => (long)up, var o => Convert.ToInt64(o, CultureInfo.InvariantCulture),
    };

    protected override void OnEventWritten(EventWrittenEventArgs e)
    {
        if (writer == null) return;
        lock (gate)
        {
            try { Handle(e); }
            catch (Exception ex) { writer.WriteLine("# error " + ex.GetType().Name + ": " + ex.Message); }
        }
    }

    void Handle(EventWrittenEventArgs e)
    {
        // the raw pause and collection events too: the dispatch can bring two threads' events out of time order (a background
        // collection's thread and the thread that triggered it), so an offline reader re-sorts them by time
        if (e.EventId == FinalizeObject)
        {
            long mt = Num(e, "TypeID");
            finalized[mt] = finalized.GetValueOrDefault(mt) + 1;
            finalizedCount++;
            return;
        }
        if (e.EventId is GcStart or GcEnd or RestartEEEnd or SuspendEEBegin or SuspendEEEnd)
        {
            writer.Write("ev");
            Col(ToMono(e.TimeStamp)); Col(e.EventId); Col(Num(e, "Count")); Col(Num(e, "Depth")); Col(Num(e, "Type")); Col(Num(e, "Reason")); Col(e.OSThreadId);
            writer.Write('\t'); writer.Write(StallRecorder.Step); Col(Covered ? 1 : 0);
            writer.WriteLine();
        }
        else if (e.EventId == ThreadLocalCollection)
            writer.WriteLine(string.Join('\t', "tl", ToMono(e.TimeStamp), e.OSThreadId == (long)mainTid ? 1 : 0, Num(e, "DurationNs"),
                Num(e, "OccupancyBefore"), Num(e, "OccupancyAfter"), StallRecorder.Step, Covered ? 1 : 0));
        else if (e.EventId is not (AllocTick or HeapStats or 23))
            writer.WriteLine(string.Join('\t', "ph", ToMono(e.TimeStamp), e.EventId, e.EventName, e.OSThreadId, Num(e, "Type"), Num(e, "Bytes")));
        switch (e.EventId)
        {
            case SuspendEEBegin:
                suspendBegin = e.TimeStamp; suspended = true; inPause.Clear();
                break;
            case SuspendEEEnd:
                suspendEnd = e.TimeStamp;
                break;
            case GcStart:
            {
                var g = new Gc
                {
                    Index = Num(e, "Count"), Gen = (int)Num(e, "Depth"), Reason = (int)Num(e, "Reason"), Type = (int)Num(e, "Type"),
                    Start = e.TimeStamp, Step = StallRecorder.Step, Covered = Covered,
                };
                open[g.Index] = g;
                inPause.Add(g);
                break;
            }
            case RestartEEEnd:
                if (!suspended) break;
                suspended = false;
                {
                    double ms = (e.TimeStamp - suspendBegin).TotalMilliseconds, sms = Math.Max(0, (suspendEnd - suspendBegin).TotalMilliseconds);
                    // the pause belongs to the collections that started in it, else to the background collection in progress
                    // (its final mark): every open background collection takes it
                    IEnumerable<Gc> owners = inPause.Count > 0 ? inPause : open.Values.Where(g => g.Type == 1);
                    bool any = false;
                    foreach (var g in owners)
                    {
                        any = true;
                        if (g.Pauses == 0) g.FirstPauseNs = ToMono(suspendBegin);
                        g.Pauses++; g.PauseMs += ms; g.SuspendMs += sms;
                    }
                    // a suspension with no collection (a debugger, a thread abort, the runtime's own) is a pause too
                    if (!any) writer.WriteLine(string.Join('\t', "pause", ToMono(suspendBegin), "-", "-", "-", "-", F(ms), F(sms), 1, StallRecorder.Step, Covered ? 1 : 0));
                }
                // a blocking collection's stats come before the restart: its row waits for the pause it is in
                foreach (var (g, stats) in deferred) Write(g, stats);
                deferred.Clear();
                break;
            case AllocTick:
            {
                long amount = Num(e, "AllocationAmount64"); if (amount == 0) amount = Num(e, "AllocationAmount");
                int kind = (int)Num(e, "AllocationKind");
                string type = Get(e, "TypeName") as string ?? "?";
                tickBytes += amount;
                if (kind == 1) tickLarge += amount; else if (kind == 2) tickPinned += amount;
                if (e.OSThreadId == (long)mainTid) tickMain += amount;
                typeBytes[type] = typeBytes.GetValueOrDefault(type) + amount;
                break;
            }
            case HeapStats:
            {
                // the last event of a collection; the collection is the newest open one that ended (GcEnd came before)
                Gc g = lastEnded;
                lastEnded = null;
                if (g == null) break;
                open.Remove(g.Index);
                if (suspended && inPause.Contains(g)) deferred.Add((g, e));
                else Write(g, e);
                break;
            }
            case GcEnd:
            {
                long idx = Num(e, "Count");
                lastEnded = open.GetValueOrDefault(idx);
                break;
            }
        }
    }

    Gc lastEnded;
    readonly List<(Gc, EventWrittenEventArgs)> deferred = new();

    void Write(Gc g, EventWrittenEventArgs stats)
    {
        // GetGCMemoryInfo keeps the last collection of each kind; the row's own index is taken where it matches
        GCMemoryInfo info = default; bool have = false;
        foreach (var k in new[] { GCKind.Any, GCKind.Ephemeral, GCKind.FullBlocking, GCKind.Background })
        {
            var i = GC.GetGCMemoryInfo(k);
            if (i.Index == g.Index) { info = i; have = true; break; }
        }
        string Before(int gen) => have && info.GenerationInfo.Length > gen ? (info.GenerationInfo[gen].SizeBeforeBytes / 1024).ToString(CultureInfo.InvariantCulture) : "-";
        string After(int gen) => have && info.GenerationInfo.Length > gen ? (info.GenerationInfo[gen].SizeAfterBytes / 1024).ToString(CultureInfo.InvariantCulture) : (Num(stats, $"GenerationSize{gen}") / 1024).ToString(CultureInfo.InvariantCulture);
        long frag = 0;
        if (have) foreach (var gi in info.GenerationInfo) frag += gi.FragmentationAfterBytes;
        var top = typeBytes.OrderByDescending(kv => kv.Value).Take(TopTypes).Select(kv => $"{kv.Key}={kv.Value / 1024}");
        writer.WriteLine(string.Join('\t', "gc", g.Pauses > 0 ? (long)g.FirstPauseNs : ToMono(g.Start), g.Index, g.Gen, g.Type, g.Reason, F(g.PauseMs), F(g.SuspendMs), g.Pauses, g.Step, g.Covered ? 1 : 0,
            Before(0), After(0), Before(1), After(1), Before(2), After(2), Before(3), After(3), After(4),
            (Num(stats, "TotalPromotedSize0") + Num(stats, "TotalPromotedSize1") + Num(stats, "TotalPromotedSize2") + Num(stats, "TotalPromotedSize3") + Num(stats, "TotalPromotedSize4")) / 1024,
            Num(stats, "PinnedObjectCount"), Num(stats, "GCHandleCount"), Num(stats, "FinalizationPromotedCount"),
            have ? (info.Compacted ? 1 : 0).ToString(CultureInfo.InvariantCulture) : "-", have ? (frag / 1024).ToString(CultureInfo.InvariantCulture) : "-",
            have ? (info.TotalCommittedBytes / 1024).ToString(CultureInfo.InvariantCulture) : "-",
            tickBytes / 1024, tickMain / 1024, tickLarge / 1024, string.Join(';', top),
            finalizedCount, string.Join(';', finalized.OrderByDescending(kv => kv.Value).Take(TopTypes).Select(kv => $"{TypeName(kv.Key)}={kv.Value}"))));
        typeBytes.Clear(); tickBytes = tickMain = tickLarge = tickPinned = 0;
        finalized.Clear(); finalizedCount = 0;
    }

    void Col(long v)
    {
        writer.Write('\t');
        v.TryFormat(num, out int n, default, CultureInfo.InvariantCulture);
        writer.Write(num, 0, n);
    }

    /// <summary>A finalized object's type from its method table (the type is loaded while one of its objects lives).</summary>
    string TypeName(long mt)
    {
        if (typeNames.TryGetValue(mt, out var name)) return name;
        try { name = Type.GetTypeFromHandle(RuntimeTypeHandle.FromIntPtr((nint)mt))?.ToString() ?? "?"; }
        catch (Exception) { name = "0x" + mt.ToString("x", CultureInfo.InvariantCulture); }
        typeNames[mt] = name;
        return name;
    }

    static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
}
