using System;
using Godot;

namespace Ms2Godot;

/// <summary>Diagnostic, off unless MS2_FRAMEPROBE is set: managed bytes allocated on the main thread per frame, the Godot object
/// count, the frame time (mean and the window's longest frame) and the physics step time (Performance TimePhysicsProcess), printed every 120 frames after a warm-up. It runs first in the frame, so the difference between two
/// calls is everything the frame did (all _Process and _PhysicsProcess calls, signals, input). Each window also prints the
/// root viewport's render rows (RenderProbe: GPU and render CPU ms, draw calls, primitives, objects drawn, video memory) and,
/// before the first window, the device line; MS2_FRAMEPROBE_GPU=0 keeps the render time measuring off (counts only), to compare its cost.</summary>
public sealed partial class FrameProbe : Node
{
    public static bool Enabled => TestHooks.Env(Hook.FRAMEPROBE) != null;
    const int Warm = 300, Window = 120, RenderLead = 10;
    long last, total, max; int frames, gc0; double ms, maxMs, physMs, probeMs; long objs;

    RenderProbe render;
    static readonly AllocSampler Sampler = TestHooks.Env(Hook.FRAMEPROBE) == "sites" ? new AllocSampler() : null;

    public FrameProbe() { ProcessPriority = int.MinValue; ProcessMode = ProcessModeEnum.Always; }

    public override void _Process(double delta)
    {
        long now = GC.GetAllocatedBytesForCurrentThread();
        if (++frames <= Warm)
        {
            // the render probe starts inside the warm-up: its allocations stay out of the first window, and the measured
            // times (0 until the renderer has timed a frame, then 2 frames late) are real by the window's first frame
            if (frames == Warm - RenderLead)
            {
                render = new RenderProbe(GetViewport(), TestHooks.Env(Hook.FRAMEPROBE_GPU) != "0");
                GD.Print("frameprobe device " + RenderProbe.Device());
            }
            last = GC.GetAllocatedBytesForCurrentThread(); gc0 = GC.CollectionCount(0);
            return;
        }
        render.Sample();
        long d = now - last; last = now;
        total += d; if (d > max) max = d; ms += delta * 1000; maxMs = Math.Max(maxMs, delta * 1000 - probeMs); probeMs = 0; physMs += Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000;
        int n = frames - Warm;
        if (n % Window != 0) return;
        objs = (long)Performance.GetMonitor(Performance.Monitor.ObjectCount);
        long printed = System.Diagnostics.Stopwatch.GetTimestamp();
        GD.Print($"frameprobe frames {n} bytes/frame avg {total / Window} max {max} objects {objs} frame ms {ms / Window:F2} max ms {maxMs:F1} physics ms {physMs / Window:F3} gen0 {GC.CollectionCount(0) - gc0}");
        GD.Print("frameprobe render " + render.Line());
        Census("window " + n);
        Sampler?.Print();
        total = 0; max = 0; ms = 0; maxMs = 0; physMs = 0; gc0 = GC.CollectionCount(0);
        last = GC.GetAllocatedBytesForCurrentThread();      // the census above allocates MBs (reflection); not the next frame's
        probeMs = System.Diagnostics.Stopwatch.GetElapsedTime(printed).TotalMilliseconds;   // nor its time (10-25 ms): the next frame's max
    }

    /// <summary>How many C# wrappers of exactly <typeparamref name="T"/> are neither disposed nor collected (for the checks: a resource stays
    /// as long as its wrapper); -1 when the SDK's internals changed. By reflection, as <see cref="Census"/>.</summary>
    public static int Live<T>() where T : GodotObject
    {
        const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        if (typeof(GodotObject).Assembly.GetType("Godot.DisposablesTracker")?.GetProperty("GodotObjectInstances", F)?.GetValue(null)
            is not System.Collections.IDictionary dict) return -1;
        int n = 0;
        foreach (var key in dict.Keys)
            if (key is System.WeakReference<GodotObject> w && w.TryGetTarget(out var o) && o.GetType() == typeof(T)) n++;
        return n;
    }

    /// <summary>Prints how many wrappers GodotSharp's DisposablesTracker holds, by type (its dictionaries are what rebuilds every
    /// entry when they grow). Reads the tracker by reflection, so it only works on the SDK's current internals.</summary>
    public static void Census(string label)
    {
        var tracker = typeof(GodotObject).Assembly.GetType("Godot.DisposablesTracker");
        if (tracker == null) return;
        const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        foreach (var prop in new[] { "GodotObjectInstances", "OtherInstances" })
        {
            if (tracker.GetProperty(prop, F)?.GetValue(null) is not System.Collections.IDictionary dict) continue;
            var byType = new System.Collections.Generic.Dictionary<string, int>();
            int live = 0, total = dict.Count;
            foreach (System.Collections.DictionaryEntry e in dict)
            {
                var wr = e.Key;
                object o = null;
                var m = wr.GetType().GetMethod("TryGetTarget");
                var args = new object[1];
                if (m != null && (bool)m.Invoke(wr, args)) o = args[0];
                if (o == null) continue;
                live++;
                var n = o.GetType().Name;
                byType.TryGetValue(n, out var c); byType[n] = c + 1;
            }
            GD.Print($"census {label} {prop}: entries {total} live {live}");
            foreach (var kv in System.Linq.Enumerable.Take(System.Linq.Enumerable.OrderByDescending(byType, k => k.Value), 10)) GD.Print($"  census {kv.Key} {kv.Value}");   // perf-ok: env-gated probe, one census per 120 frames
        }
    }

    /// <summary>MS2_FRAMEPROBE=sites: the runtime's allocation ticks (one per ~100 KB) by type (the runtime delivers them on its own thread, so no stack), printed per window with the window's top 12. Samples, so only large sites show; it is a finder, not a counter.</summary>
    sealed class AllocSampler : System.Diagnostics.Tracing.EventListener
    {
        readonly System.Collections.Generic.Dictionary<string, long> bytes = new();
        readonly object gate = new();
        int armed = 1;

        protected override void OnEventSourceCreated(System.Diagnostics.Tracing.EventSource src)
        {
            if (src.Name == "Microsoft-Windows-DotNETRuntime")
                EnableEvents(src, System.Diagnostics.Tracing.EventLevel.Verbose, (System.Diagnostics.Tracing.EventKeywords)0x1);
        }

        protected override void OnEventWritten(System.Diagnostics.Tracing.EventWrittenEventArgs e)
        {
            if (e.EventName == null || !e.EventName.StartsWith("GCAllocationTick") || System.Threading.Volatile.Read(ref armed) == 0) return;
            string type = "?"; long amount = 0;
            for (int i = 0; i < e.PayloadNames.Count; i++)
            {
                if (e.PayloadNames[i] == "TypeName") type = e.Payload[i]?.ToString();
                else if (e.PayloadNames[i] == "AllocationAmount64") amount = Convert.ToInt64(e.Payload[i]);
            }
            string site = "";
            lock (gate) { var k = type + " @ " + site; bytes.TryGetValue(k, out var c); bytes[k] = c + amount; }
        }

        public void Print()
        {
            System.Threading.Volatile.Write(ref armed, 1);
            string[] top;
            lock (gate)
            {
                top = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(System.Linq.Enumerable.Take(System.Linq.Enumerable.OrderByDescending(bytes, k => k.Value), 12), k => $"  sites {k.Value / 1024} KB {k.Key}")); // perf-ok: env-gated probe, once per window
                bytes.Clear();
            }
            foreach (var l in top) GD.Print(l);
        }
    }
}
