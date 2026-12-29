using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Which script a slow frame of a standing field spends its extra time in (res://tests/frame_share.tscn; headless it measures the
/// main thread alone). Opens --scene (default the field with its HUD, which takes the same --field), waits --wait seconds after the
/// field stands (default 20), then measures --rounds times (default 3) --seconds (default 10) for each entry of --off, in turn.
/// --off=none;TypeA,TypeB;TypeC: the node types whose _Process and _PhysicsProcess do not run in that part ("none": all run);
/// AnimationPlayer stops the engine's players.
/// --hitch NxMS: N frames held up by MS milliseconds in the last ten seconds of the wait, 40 frames apart, as a play session has them.
/// --fps N: the frame cap (default none), so that work on a clock falls on as many frames as in a game that draws.
/// A marker (an internal child, so no code that walks the children sees it) runs right after every C# node that processes, at the
/// node's own priority, and takes the time and the managed bytes since the marker before it. What runs outside the nodes'
/// callbacks is charged to "engine: ..." entries: before the first physics step, between the steps, between physics and _Process, after _Process.
/// Nodes made after a part began have no marker: their time goes to the next one's type. The markers are placed again for each part.
/// --count: thousands of instructions in place of the milliseconds of the entries (Linux, our own code and the engine's, not the
/// kernel's): they do not depend on what else the PC does. Reading the counter costs more than the time, so frames get longer.
/// --recording FILE: the other players and npcs of a recorded town stay, see FrameShareCheck.Others.cs.
/// --looks FILE: how each of those players looks at ten moments, see FrameShareCheck.Looks.cs.
/// --out FILE: FILE.tsv holds the columns' names, FILE.bin one record a frame of 32-bit floats: part, round, end of the frame (s
/// since the start), wall ms, main thread ms on a core, ms ready for one, physics steps, collections, their pause ms, bytes, the render thread's
/// ms on a core and ready, the movie frames the windows played, the ms this thread compiled (an export has most of it done before); then the
/// milliseconds of every entry, then its bytes. tools/perf/frame-share.py reads them. Everything is kept in arrays made before the first part.
/// Not a check of a limit: quits with 0 once everything was measured.
/// </summary>
public partial class FrameShareCheck : Node
{
    const int LoadFrames = 60 * 600, MostFps = 4000, Most = 400, Fixed = 14;
    /// <summary>A long frame of --hitch: what a load or another program does to the clocks that count the steps.</summary>
    double hitchMs; int hitches;
    static readonly string[] FixedNames = { "part", "round", "at_s", "wall", "on_core", "ready", "phys_steps", "gcs", "gc_pause", "bytes", "render_core", "render_ready", "ui_frames", "jit" };
    static readonly string[] Engine_ = { "engine: before the frame's first step", "engine: physics", "engine: between physics and process", "engine: after process" };

    /// <summary>Runs right after its parent's callback.</summary>
    sealed partial class Marker : Node
    {
        public FrameShareCheck Owner2; public int Entry;
        public override void _Process(double delta) => Owner2.Mark(Entry);
        public override void _PhysicsProcess(double delta) => Owner2.Mark(Entry);
    }

    /// <summary>The first node of a pass: what ran before it is the engine's.</summary>
    sealed partial class First : Node
    {
        public FrameShareCheck Owner2;
        public override void _PhysicsProcess(double delta) { Owner2.Mark(Owner2.steps == 0 ? 0 : 1); Owner2.steps++; }
        public override void _Process(double delta) { Owner2.FrameEnd(); Owner2.PlayOthers(); }
    }

    [DllImport("libc")] static extern int gettid();
    [DllImport("libc", SetLastError = true)] static extern long syscall(long number, ref CounterAsk ask, int thread, int core, int group, ulong flags);
    [DllImport("libc")] static extern unsafe nint read(int file, void* to, nint length);

    /// <summary>perf_event_attr's first form (64 bytes): what perf_event_open counts.</summary>
    [StructLayout(LayoutKind.Sequential, Size = 64)]
    struct CounterAsk { public uint Type, Size; public ulong Config, Period, SampleType, ReadFormat, Flags; }

    bool count;
    int counter = -1;

    /// <summary>The clock of the entries: the time, or with --count this thread's instructions so far.</summary>
    unsafe long Clock()
    {
        if (counter < 0) return Stopwatch.GetTimestamp();
        long v = 0;
        read(counter, &v, sizeof(long));
        return v;
    }

    readonly List<string> names = new();
    readonly Dictionary<string, int> entryOf = new();
    readonly List<Marker> markers = new();
    readonly List<(Node node, bool process, bool physics)> stopped = new();
    readonly List<AnimationMixer> mixers = new();
    float[] rows = [];
    int rowCount;
    float[] ms = [], bytes = [];
    long uiFrames, last, lastBytes, frameAt, frameBytes, began, cpu, ready, renderCpu, renderReady;
    int cap, steps, gcs, frames, rounds = 3, round, part = -1, lastEntry;
    TimeSpan pause, compiled;
    double seconds = 10, wait = 20;
    bool measuring, found;
    string scene = "res://ui/hud.tscn", outFile;
    string[] off = { "none" };
    FileStream sched, renderSched;
    readonly byte[] text = new byte[96];

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        ProcessPriority = int.MaxValue; ProcessPhysicsPriority = int.MaxValue;
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i < args.Length; i++)
        {
            string v = i + 1 < args.Length ? args[i + 1] : null;
            if (args[i].StartsWith("--off=")) off = args[i][6..].Split(';');
            else if (args[i] == "--count") count = true;
            else if (args[i] == "--whole") Net.RemoteLayer.BodiesWhole = v == "1";
            else if (args[i] == "--long") longMs = double.Parse(v, CultureInfo.InvariantCulture);
            else if (args[i] == "--methods") compiledNames = new();
            else if (args[i] == "--scene") scene = v;
            else if (args[i] == "--recording") recording = v;
            else if (args[i] == "--looks") looks = v;
            else if (args[i] == "--looks-shots") shots = v;
            else if (args[i] == "--every") every = double.Parse(v, CultureInfo.InvariantCulture);
            else if (args[i] == "--out") outFile = v;
            else if (args[i] == "--rounds") rounds = int.Parse(v, CultureInfo.InvariantCulture);
            else if (args[i] == "--fps") cap = int.Parse(v, CultureInfo.InvariantCulture);
            else if (args[i] == "--seconds") seconds = double.Parse(v, CultureInfo.InvariantCulture);
            else if (args[i] == "--hitch") { var h = v.Split('x'); hitches = int.Parse(h[0], CultureInfo.InvariantCulture); hitchMs = double.Parse(h[1], CultureInfo.InvariantCulture); }
            else if (args[i] == "--wait") wait = double.Parse(v, CultureInfo.InvariantCulture);
        }
        foreach (var n in Engine_) Entry(n);
        ThreadCost.FindRenderThread();
        CallDeferred(MethodName.Move);
    }

    void Move()
    {
        var root = GetTree().Root;
        GetParent().RemoveChild(this);
        root.AddChild(this);
        root.MoveChild(this, 0);      // before the autoloads of the same first priority
        AddChild(new First { Owner2 = this, ProcessPriority = int.MinValue, ProcessPhysicsPriority = int.MinValue }, false, InternalMode.Front);
        GetTree().ChangeSceneToFile(scene);
    }

    int Entry(string name)
    {
        if (entryOf.TryGetValue(name, out int e)) return e;
        if (names.Count == Most) return Most - 1;
        entryOf[name] = names.Count;
        names.Add(name);
        return names.Count - 1;
    }

    /// <summary>Charges what ran since the last mark to an entry.</summary>
    void Mark(int entry)
    {
        long b = GC.GetAllocatedBytesForCurrentThread(), now = Clock();
        if (measuring) { ms[entry] += now - last; bytes[entry] += b - lastBytes; }
        if (entry == 0) { restFrom = last; restTo = now; }
        last = now; lastBytes = b;
    }
    long restFrom, restTo;     // the last "before the frame's first step", for a sampler's stacks (--long)

    /// <summary>The first callback of a _Process pass: the frame before it ends here.</summary>
    void FrameEnd()
    {
        Mark(steps == 0 ? 0 : 2);
        LongFrame();
        if (!measuring) { steps = 0; return; }
        long now = Stopwatch.GetTimestamp(), was = cpu, wasReady = ready, wasRender = renderCpu, wasRenderReady = renderReady;
        ReadSched(sched, ref cpu, ref ready);
        ReadSched(renderSched, ref renderCpu, ref renderReady);
        int g = GC.CollectionCount(0);
        var held = GC.GetTotalPauseDuration();
        int width = Fixed + 2 * Most;
        if (frameAt != 0 && (rowCount + 1) * width <= rows.Length)
        {
            var r = rows.AsSpan(rowCount * width, width);
            r[0] = part; r[1] = round; r[2] = (float)((now - began) / (double)Stopwatch.Frequency);
            r[3] = (float)((now - frameAt) * 1000.0 / Stopwatch.Frequency);
            r[4] = (cpu - was) / 1e6f; r[5] = (ready - wasReady) / 1e6f;
            r[6] = steps; r[7] = g - gcs; r[8] = (float)(held - pause).TotalMilliseconds; r[9] = lastBytes - frameBytes;
            r[10] = (renderCpu - wasRender) / 1e6f; r[11] = (renderReady - wasRenderReady) / 1e6f;
            r[12] = Ui.As3View.Ticks - uiFrames;
            var jit = System.Runtime.JitInfo.GetCompilationTime(true);
            r[13] = (float)(jit - compiled).TotalMilliseconds; compiled = jit;
            float scale = counter >= 0 ? 0.001f : 1000f / Stopwatch.Frequency;
            for (int i = 0; i < names.Count; i++) { r[Fixed + i] = ms[i] * scale; r[Fixed + Most + i] = bytes[i]; }
            rowCount++;
        }
        Array.Clear(ms); Array.Clear(bytes);
        steps = 0; gcs = g; pause = held;
        frameAt = now; frameBytes = lastBytes; uiFrames = Ui.As3View.Ticks;
        last = Clock(); lastBytes = GC.GetAllocatedBytesForCurrentThread();
    }

    void ReadSched(FileStream of, ref long onCore, ref long waited)
    {
        if (of == null) return;
        of.Position = 0;
        int n = of.Read(text, 0, text.Length), i = 0;
        onCore = Number(ref i, n); waited = Number(ref i, n);
    }

    long Number(ref int i, int n)
    {
        long v = 0;
        while (i < n && text[i] is >= (byte)'0' and <= (byte)'9') v = v * 10 + (text[i++] - '0');
        i++;
        return v;
    }

    /// <summary>The last callback of the pass.</summary>
    public override void _Process(double delta)
    {
        Mark(3);   // nothing processes after the last marker but this node: the entry holds what follows _Process with it
        frames++;
        if (!found)
        {
            if (Field.LoadComplete) { found = true; GD.Print($"frame share: the field stands after {frames} frames"); if (recording != null) AddOthers(); }
            else if (frames > LoadFrames) { GD.Print("frame share: FAIL the field did not load"); GetTree().Quit(2); }
            return;
        }
        if (hitches > 0 && wait < 10 && frames % 40 == 0) { hitches--; System.Threading.Thread.Sleep((int)hitchMs); }
        if ((wait -= delta) > 0) return;
        if (!measuring) Begin();
        else if (Stopwatch.GetElapsedTime(began).TotalSeconds >= seconds) End();
    }

    void Begin()
    {
        if (rows.Length == 0)
        {
            int most = cap > 0 ? cap + 50 : MostFps;
            rows = new float[(long)(rounds * off.Length * seconds * most) * (Fixed + 2 * Most)];
            ms = new float[Most]; bytes = new float[Most];
            if (OperatingSystem.IsLinux())
            {
                static FileStream Of(int tid) => new($"/proc/self/task/{tid}/schedstat", FileMode.Open, System.IO.FileAccess.Read, FileShare.ReadWrite, 1);
                sched ??= Of(gettid());
                if (ThreadCost.RenderTid != 0) renderSched = Of(ThreadCost.RenderTid);
            }
        }
        if (part < 0)
        {
            if (count)
            {
                var ask = new CounterAsk { Size = 64, Config = 1, Flags = 1 << 5 | 1 << 6 };     // instructions, without the kernel's
                counter = (int)syscall(298, ref ask, 0, -1, -1, 0);
                if (counter < 0) { GD.Print($"frame share: FAIL no instruction counter (error {Marshal.GetLastWin32Error()})"); GetTree().Quit(2); wait = 1e9; return; }
            }
            RendererSettings.SetPerfFpsOverride(cap);      // over the options' own
            if (cap > 0) OS.LowProcessorUsageModeSleepUsec = 1000000 / cap;     // a headless run draws nothing and is held by this one alone
        }
        part++;
        if (part == off.Length) { part = 0; round++; }
        if (round == rounds) { Write(); SayOthers(); WriteLong(); GetTree().Quit(); wait = 1e9; return; }
        foreach (var m in markers) if (IsInstanceValid(m)) m.Free();
        markers.Clear();
        foreach (var (n, p, h) in stopped) if (IsInstanceValid(n)) { n.SetProcess(p); n.SetPhysicsProcess(h); }
        stopped.Clear();
        foreach (var a in mixers) if (IsInstanceValid(a)) a.Active = true;
        mixers.Clear();
        var types = off[part].Split(',').ToHashSet();
        Walk(GetTree().Root, types);
        if (round == 0) GD.Print($"frame share: part {part} ({off[part]}): {markers.Count} markers, {stopped.Count + mixers.Count} nodes stopped");
        GC.Collect(); GC.WaitForPendingFinalizers();
        steps = 0; frameAt = 0; Array.Clear(ms); Array.Clear(bytes);
        compiled = System.Runtime.JitInfo.GetCompilationTime(true);
        began = Stopwatch.GetTimestamp(); last = Clock(); uiFrames = Ui.As3View.Ticks; lastBytes = GC.GetAllocatedBytesForCurrentThread();
        measuring = true;
    }

    void End() { measuring = false; wait = 0.5; }

    void Walk(Node n, HashSet<string> types)
    {
        if (n == this || n is Marker) return;
        if (n.GetScript().Obj != null && (n.IsProcessing() || n.IsPhysicsProcessing()))
        {
            string type = n.GetType().Name;
            if (types.Contains(type))
            {
                stopped.Add((n, n.IsProcessing(), n.IsPhysicsProcessing()));
                n.SetProcess(false); n.SetPhysicsProcess(false);
            }
            else
            {
                var m = new Marker { Owner2 = this, Entry = Entry(type), ProcessPriority = n.ProcessPriority, ProcessPhysicsPriority = n.ProcessPhysicsPriority };
                n.AddChild(m, false, InternalMode.Front);
                m.SetProcess(n.IsProcessing()); m.SetPhysicsProcess(n.IsPhysicsProcessing());
                markers.Add(m);
            }
        }
        else if (n is AnimationMixer || n.IsProcessingInternal() || n.IsPhysicsProcessingInternal())
        {
            // the engine's own nodes that step: an animation player's advance would else be charged to the script after it
            string type = "engine: " + n.GetClass();
            if (types.Contains(n.GetClass()))
            {
                if (n is AnimationMixer { Active: true } a) { a.Active = false; mixers.Add(a); }
                return;
            }
            var m = new Marker { Owner2 = this, Entry = Entry(type), ProcessPriority = n.ProcessPriority, ProcessPhysicsPriority = n.ProcessPhysicsPriority };
            n.AddChild(m, false, InternalMode.Front);
            m.SetProcess(n is AnimationMixer || n.IsProcessingInternal()); m.SetPhysicsProcess(n.IsPhysicsProcessingInternal());
            markers.Add(m);
        }
        foreach (var c in n.GetChildren(true)) Walk(c, types);
    }

    void Write()
    {
        int width = Fixed + 2 * Most, used = names.Count;
        for (int p = 0; p < off.Length; p++)
        {
            var w = new List<float>();
            for (int i = 0; i < rowCount; i++) if ((int)rows[i * width] == p) w.Add(rows[i * width + 3]);
            if (w.Count < 100) { GD.Print($"frame share: {off[p]}: only {w.Count} frames"); continue; }
            w.Sort();
            int one = Math.Max(1, w.Count / 100);
            GD.Print(string.Create(CultureInfo.InvariantCulture, $"frame share: {off[p]}: {w.Count} frames, average {w.Average():0.000}, median {w[w.Count / 2]:0.000}, worst 1 % {w.Skip(w.Count - one).Average():0.000}"));
        }
        if (outFile == null) return;
        File.WriteAllLines(outFile + ".tsv", FixedNames.Concat(names.Select(static n => "ms " + n)).Concat(names.Select(static n => "bytes " + n)).Append("#off " + string.Join(";", off)));
        using var f = File.Create(outFile + ".bin");
        for (int i = 0; i < rowCount; i++)
        {
            var r = rows.AsSpan(i * width, width);
            f.Write(MemoryMarshal.AsBytes(r[..(Fixed + used)]));
            f.Write(MemoryMarshal.AsBytes(r.Slice(Fixed + Most, used)));
        }
        GD.Print($"frame share: {rowCount} frames to {outFile}.bin");
    }
}
