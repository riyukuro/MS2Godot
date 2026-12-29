using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Godot;
using Microsoft.Win32.SafeHandles;

namespace Ms2Godot;

/// <summary>
/// Diagnostic, off unless MS2_STALL=&lt;tsv path&gt; is set (then FrameRateClock adds it at start-up; when off nothing is created
/// and nothing runs per frame). It writes one row per long frame (MS2_STALL_MS, default 50) that says where the frame's time went:
/// <list type="bullet">
/// <item>by engine phase: before physics (window events, input, frame pacing), physics steps, _Process, after _Process (deferred calls,
///   message queue), draw. The six add up to the frame. With the render thread the draw is handed over, so its phase runs on to the
///   next iteration's first step, and a frame can hold parts of two iterations;</item>
/// <item>by main-thread state, from the kernel's per-thread schedstat: on a CPU, runnable but waiting for a CPU (another process or
///   thread had it), or blocked (lock, I/O, page fault, the GPU driver or the X server);</item>
/// <item>page faults (minor, major = read from disk or swap), .NET GC count and pause, managed bytes the main thread allocated, the main
///   thread's JIT count and time, pipeline compilations;</item>
/// <item>a sampler thread that, once a frame has run past half the threshold, reads the main thread's state, kernel wait channel and
///   system call (with the file's name for a file read) every MS2_STALL_SAMPLE_MS (default 2) and counts them by phase; plus the machine's CPU/memory/IO pressure (PSI) and
///   the other CPUs' load over the stall, so a wait on another process shows as such.</item>
/// </list>
/// Each row carries the frame's CLOCK_MONOTONIC start and end (ns), the clock `perf record -k CLOCK_MONOTONIC` stamps its samples
/// with, so tools/stall/stall-perf.py can put the main thread's samples (which code ran, where it blocked) under each stall.
/// The render thread's time on a CPU and ready for one over the same span stand beside the main thread's, and the processor each of
/// the two was on at the frame's end. MS2_STALL_GPU=1 also
/// reads the card's time of the newest frame whose time stamps are in (some frames before the row's; card_frame is its number).
/// Every 60 s a minute row counts the frames over 50, 100 and 250 ms. <see cref="Step"/> labels the rows (the live harness sets it).
/// Linux reads /proc; Windows gives the main thread's time on a CPU (GetThreadTimes, in steps of 15.6 ms), so its blocked column holds
/// the wait for a CPU too; elsewhere it writes the phase split alone.
/// </summary>
public sealed partial class StallRecorder : Node
{
    public static string OutPath => TestHooks.Env(Hook.STALL);
    public static bool Enabled => !string.IsNullOrEmpty(OutPath);
    /// <summary>The label of what the game is doing now, written into each row (a live harness step). Set it only from the main thread.</summary>
    public static string Step = "";
    /// <summary>The frame number of the recorder's current frame (its rows' frame column), for logs to name; 0 when the recorder is off.</summary>
    public static int CurrentFrame;

    public enum Phase { Input, Physics, Gap, Process, Post, Draw, Count }
    static readonly string[] PhaseNames = { "input", "phys", "gap", "proc", "post", "draw" };

    readonly double thresholdMs = EnvDouble(Hook.STALL_MS, 50);
    readonly int sampleMs = (int)EnvDouble(Hook.STALL_SAMPLE_MS, 2);
    static double EnvDouble(string name, double fallback) =>
        double.TryParse(TestHooks.Env(name), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && v > 0 ? v : fallback;

    // Main-thread frame state. The sampler reads frameStart, frameNo and phase without a lock (single writer, torn reads are harmless).
    long frameStart, phaseStart;
    readonly long[] phaseTicks = new long[(int)Phase.Count];   // the frame's time by phase
    int physSteps;
    volatile int phase, frameNo;
    long frameStartShared;
    ThreadStats.Sample lastMain;
    int gc0, gc1, gc2; TimeSpan gcPause; long alloc; long jitN; TimeSpan jitTime;
    readonly ulong[] pipes = new ulong[PipeKinds.Length];
    const string NoPipes = "0/0/0/0/0";     // one per kind of PipeKinds
    static readonly RenderingServer.RenderingInfo[] PipeKinds = {
        RenderingServer.RenderingInfo.PipelineCompilationsCanvas, RenderingServer.RenderingInfo.PipelineCompilationsMesh,
        RenderingServer.RenderingInfo.PipelineCompilationsSurface, RenderingServer.RenderingInfo.PipelineCompilationsDraw,
        RenderingServer.RenderingInfo.PipelineCompilationsSpecialization };
    // frame counts per minute and per step
    Counts minute, stepCounts;
    string countedStep = "";

    ThreadStats mainStats;
    Sampler sampler;
    Thread samplerThread;
    readonly object handoff = new();
    readonly Row[] queue = new Row[64];
    int queued;
    static readonly double NsPerTick = 1e9 / Stopwatch.Frequency;
    static long Ns(long ticks) => (long)(ticks * NsPerTick);
    static double Ms(long ticks) => ticks * NsPerTick / 1e6;

    /// <summary>One long frame as the main thread saw it; the sampler adds its part and writes it.</summary>
    internal struct Row
    {
        public int Frame, PhysSteps; public long StartNs, EndNs; public string Step;
        public double FrameMs, InputMs, PhysMs, GapMs, ProcMs, PostMs, DrawMs;
        public double CpuMs, RunqMs; public long Slices, MinFlt, MajFlt;
        public int Gc0, Gc1, Gc2; public double GcPauseMs; public long AllocKb; public long JitN; public double JitMs; public ulong Pipes; public string PipesByKind;
        public double RenderMs, RenderReadyMs, CardMs; public ulong CardFrame;     // the render thread's, the card's
        public int MainCpu, RenderCpu;                // the processor each thread was on at the frame's end
        public string Notes;                          // what was made for the first time in it (Note)
        public bool Covered;                          // the frame drew a loading screen (FieldContents.CoverUp)
        public string Kind; public Counts Counts;     // "minute" or "step" rows: the counts; null for a stall row
    }

    /// <summary>Frames and long frames over a span (a minute, a step).</summary>
    internal struct Counts
    {
        public long Start; public int Frames, Over50, Over100, Over250; public double Worst;
        /// <summary>Of the long frames, those drawn under a loading screen.</summary>
        public int Covered50, Covered100, Covered250;
        public void Add(double ms, bool covered)
        {
            Frames++;
            if (ms > 50) { Over50++; if (covered) Covered50++; }
            if (ms > 100) { Over100++; if (covered) Covered100++; }
            if (ms > 250) { Over250++; if (covered) Covered250++; }
            if (ms > Worst) Worst = ms;
        }
    }

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        AddChild(new FirstHook { Owner2 = this, ProcessPriority = int.MinValue, ProcessPhysicsPriority = int.MinValue, ProcessMode = ProcessModeEnum.Always });
        AddChild(new LastHook { Owner2 = this, ProcessPriority = int.MaxValue, ProcessPhysicsPriority = int.MaxValue, ProcessMode = ProcessModeEnum.Always });
        RenderingServer.FramePreDraw += OnPreDraw;
        RenderingServer.FramePostDraw += OnPostDraw;
        mainStats = ThreadStats.ForCurrentThread();
        notesMain = mainThread;
        if (OperatingSystem.IsWindows()) windowsMain = OpenThread(QueryThread, false, GetCurrentThreadId());
        lastMain = ReadMain();
        RenderingServer.CallOnRenderThread(Callable.From(() => { if (System.Environment.CurrentManagedThreadId != mainThread) renderStats = ThreadStats.ForCurrentThread(); }));
        if (TestHooks.Env(Hook.STALL_GPU) == "1")
        {
            RenderingServer.ViewportSetMeasureRenderTime(GetTree().Root.GetViewportRid(), true);
            readCard = Callable.From(ReadCard);
        }
        gc0 = GC.CollectionCount(0); gc1 = GC.CollectionCount(1); gc2 = GC.CollectionCount(2); gcPause = GC.GetTotalPauseDuration();
        alloc = GC.GetAllocatedBytesForCurrentThread();
        jitN = System.Runtime.JitInfo.GetCompiledMethodCount(true); jitTime = System.Runtime.JitInfo.GetCompilationTime(true);
        for (int k = 0; k < PipeKinds.Length; k++) pipes[k] = RenderingServer.GetRenderingInfo(PipeKinds[k]);
        frameStart = phaseStart = minute.Start = stepCounts.Start = Stopwatch.GetTimestamp();
        Volatile.Write(ref frameStartShared, frameStart);
        sampler = new Sampler(this, OutPath, mainStats);
        samplerThread = new Thread(sampler.Run) { IsBackground = true, Name = "stall-sampler" };
        samplerThread.Start();
        GD.Print($"stall recorder: frames over {thresholdMs} ms to {OutPath}, sampling every {sampleMs} ms, main thread stats {(mainStats != null ? "on" : "off")}");
    }

    public override void _ExitTree()
    {
        RenderingServer.FramePreDraw -= OnPreDraw;
        RenderingServer.FramePostDraw -= OnPostDraw;
        // the open step and minute: their rows are otherwise written only when the next one starts, so the last step had none
        if (stepCounts.Frames > 0) Enqueue(new Row { Kind = "step", Step = countedStep, StartNs = Ns(stepCounts.Start), EndNs = Ns(frameStart), Counts = stepCounts });
        if (minute.Frames > 0) Enqueue(new Row { Kind = "minute", StartNs = Ns(minute.Start), EndNs = Ns(frameStart), Step = Step, Counts = minute });
        sampler?.Stop();
        // the sampler writes what is queued and closes the file; the main thread's /proc handles go once it no longer reads them
        if (samplerThread == null || samplerThread.Join(500)) mainStats?.Dispose();
        renderStats?.Dispose();
    }

    static readonly System.Text.StringBuilder notes = new();
    static int notesMain;

    IntPtr windowsMain;
    const uint QueryThread = 0x0800;     // THREAD_QUERY_LIMITED_INFORMATION
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr OpenThread(uint access, bool inherit, uint id);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool GetThreadTimes(IntPtr thread, out long made, out long ended, out long kernel, out long user);

    ThreadStats.Sample ReadMain() => mainStats?.Read()
        ?? (windowsMain != IntPtr.Zero && GetThreadTimes(windowsMain, out _, out _, out long kernel, out long user) ? new() { CpuNs = (kernel + user) * 100 } : default);

    /// <summary>Something was made for the first time in this frame (a shader, an effect's model): named in the frame's row.
    /// Any thread (one of a worker is marked); only while <see cref="Enabled"/>.</summary>
    internal static void Note(string what)
    {
        lock (notes)
            if (notes.Length < 2000)
                notes.Append(System.Environment.CurrentManagedThreadId == notesMain ? "" : "worker: ").Append(what.Replace('\t', ' ').Replace('\n', ' ')).Append("; ");
    }

    readonly int mainThread = System.Environment.CurrentManagedThreadId;
    /// <summary>The render thread's files, once it has answered; null when the main thread renders.</summary>
    volatile ThreadStats renderStats;
    ThreadStats.Sample lastRender;
    bool renderSeen;
    Callable? readCard;
    /// <summary>The card's newest answer, written by the render thread.</summary>
    readonly object cardLock = new();
    ulong cardFrame; double cardMs;

    /// <summary>Render thread: the last frame whose time stamps are in, from its first stamp to its last.</summary>
    void ReadCard()
    {
        var rd = RenderingServer.GetRenderingDevice();
        uint n = rd?.GetCapturedTimestampsCount() ?? 0;
        if (n < 2) return;
        ulong f = rd.GetCapturedTimestampsFrame();
        double ms = (rd.GetCapturedTimestampGpuTime(n - 1) - rd.GetCapturedTimestampGpuTime(0)) / 1e6;
        lock (cardLock) { cardFrame = f; cardMs = ms; }
    }

    /// <summary>Charges the time since the last change to the phase that ended. With the render thread FramePostDraw comes through
    /// the message queue, often in the middle of the next iteration: a frame then holds parts of two iterations, so each phase's
    /// time is added up (the start and end of the last one alone lost the first's _Process and gave negative columns).</summary>
    void Enter(Phase next)
    {
        long now = Stopwatch.GetTimestamp();
        phaseTicks[phase] += now - phaseStart;
        phaseStart = now;
        phase = (int)next;
    }

    void OnPhysicsFirst() { EndHeadlessFrame(); physSteps++; Enter(Phase.Physics); }
    void OnPhysicsLast() => Enter(Phase.Gap);
    void OnProcessFirst() { EndHeadlessFrame(); Enter(Phase.Process); }

    /// <summary>A headless run draws nothing, so FramePostDraw never comes: there the frame ends where the next one's first hook
    /// runs (its first physics step, else its _Process), and its post column holds everything after _Process up to that point
    /// (deferred calls, the message queue, the main loop's own work); draw is 0.</summary>
    void EndHeadlessFrame()
    {
        if (headless && phase == (int)Phase.Post) OnPostDraw();
    }
    readonly bool headless = DisplayServer.GetName() == "headless";
    void OnProcessLast() => Enter(Phase.Post);
    void OnPreDraw() => Enter(Phase.Draw);

    void OnPostDraw()
    {
        // a late FramePostDraw (render thread) leaves the phase the next iteration is in
        Enter(phase == (int)Phase.Draw ? Phase.Input : (Phase)phase);
        long now = phaseStart;
        double frameMs = Ms(now - frameStart);
        // the counts take every frame; a step's row is written when the next step starts (the frame goes to the step it ran in)
        if (!ReferenceEquals(Step, countedStep))
        {
            Enqueue(new Row { Kind = "step", Step = countedStep, StartNs = Ns(stepCounts.Start), EndNs = Ns(frameStart), Counts = stepCounts });
            stepCounts = new Counts { Start = frameStart };
            countedStep = Step;
        }
        // the frame drew a loading screen (a field move's, the first field's): its long frames hold no visible stutter of play
        bool covered = World.FieldContents.CoverUp;
        minute.Add(frameMs, covered);
        stepCounts.Add(frameMs, covered);
        var main = ReadMain();
        var render = renderStats?.Read() ?? default;
        if (!renderSeen) { lastRender = render; renderSeen = renderStats != null; }
        if (readCard is { } ask) RenderingServer.CallOnRenderThread(ask);
        if (frameMs > thresholdMs)
        {
            var r = new Row
            {
                Frame = frameNo, StartNs = Ns(frameStart), EndNs = Ns(now), Step = Step, FrameMs = frameMs, PhysSteps = physSteps, Covered = covered,
                InputMs = Ms(phaseTicks[(int)Phase.Input]), PhysMs = Ms(phaseTicks[(int)Phase.Physics]), GapMs = Ms(phaseTicks[(int)Phase.Gap]),
                ProcMs = Ms(phaseTicks[(int)Phase.Process]), PostMs = Ms(phaseTicks[(int)Phase.Post]), DrawMs = Ms(phaseTicks[(int)Phase.Draw]),
                CpuMs = (main.CpuNs - lastMain.CpuNs) / 1e6, RunqMs = (main.RunqNs - lastMain.RunqNs) / 1e6, Slices = main.Slices - lastMain.Slices,
                MinFlt = main.MinFlt - lastMain.MinFlt, MajFlt = main.MajFlt - lastMain.MajFlt,
                Gc0 = GC.CollectionCount(0) - gc0, Gc1 = GC.CollectionCount(1) - gc1, Gc2 = GC.CollectionCount(2) - gc2,
                GcPauseMs = (GC.GetTotalPauseDuration() - gcPause).TotalMilliseconds,
                AllocKb = (GC.GetAllocatedBytesForCurrentThread() - alloc) / 1024,
                JitN = System.Runtime.JitInfo.GetCompiledMethodCount(true) - jitN,
                JitMs = (System.Runtime.JitInfo.GetCompilationTime(true) - jitTime).TotalMilliseconds,
            };
            r.RenderMs = (render.CpuNs - lastRender.CpuNs) / 1e6; r.RenderReadyMs = (render.RunqNs - lastRender.RunqNs) / 1e6;
            r.MainCpu = mainStats == null ? -1 : main.Cpu; r.RenderCpu = renderStats == null ? -1 : render.Cpu;
            lock (notes) r.Notes = notes.Length == 0 ? null : notes.ToString();
            lock (cardLock) { r.CardMs = cardMs; r.CardFrame = cardFrame; }
            // canvas, then those made ahead with a mesh, those a surface or a draw waited for, and the specialised ones made beside the drawing
            for (int k = 0; k < PipeKinds.Length; k++) r.Pipes += RenderingServer.GetRenderingInfo(PipeKinds[k]) - pipes[k];
            r.PipesByKind = NoPipes;     // nearly every frame: a text of its own only when one was made
            if (r.Pipes != 0)
            {
                r.PipesByKind = "";
                for (int k = 0; k < PipeKinds.Length; k++) r.PipesByKind += (k == 0 ? "" : "/") + (RenderingServer.GetRenderingInfo(PipeKinds[k]) - pipes[k]);
            }
            Enqueue(r);
        }
        if (Ms(now - minute.Start) >= 60_000)
        {
            Enqueue(new Row { Kind = "minute", StartNs = Ns(minute.Start), EndNs = Ns(now), Step = Step, Counts = minute });
            minute = new Counts { Start = now };
        }
        // the next frame's start values (read every frame: the frame's own deltas need them; a few µs, only while recording)
        lastMain = main; lastRender = render;
        lock (notes) notes.Clear();
        gc0 = GC.CollectionCount(0); gc1 = GC.CollectionCount(1); gc2 = GC.CollectionCount(2); gcPause = GC.GetTotalPauseDuration();
        alloc = GC.GetAllocatedBytesForCurrentThread();
        jitN = System.Runtime.JitInfo.GetCompiledMethodCount(true); jitTime = System.Runtime.JitInfo.GetCompilationTime(true);
        for (int k = 0; k < PipeKinds.Length; k++) pipes[k] = RenderingServer.GetRenderingInfo(PipeKinds[k]);
        physSteps = 0;
        Array.Clear(phaseTicks);
        frameStart = phaseStart = Stopwatch.GetTimestamp();
        frameNo++;
        CurrentFrame = frameNo;
        Volatile.Write(ref frameStartShared, frameStart);
    }

    void Enqueue(in Row r)
    {
        lock (handoff)
        {
            if (queued < queue.Length) queue[queued++] = r;
        }
    }

    /// <summary>Takes the rows the main thread queued (sampler thread).</summary>
    int Take(Row[] into)
    {
        lock (handoff)
        {
            int n = queued;
            Array.Copy(queue, into, n);
            queued = 0;
            return n;
        }
    }

    sealed partial class FirstHook : Node
    {
        public StallRecorder Owner2;
        public override void _PhysicsProcess(double delta) => Owner2.OnPhysicsFirst();
        public override void _Process(double delta) => Owner2.OnProcessFirst();
    }

    sealed partial class LastHook : Node
    {
        public StallRecorder Owner2;
        public override void _PhysicsProcess(double delta) => Owner2.OnPhysicsLast();
        public override void _Process(double delta) => Owner2.OnProcessLast();
    }

    /// <summary>The sampler thread: watches the running frame, samples the main thread during a long one, writes the rows.</summary>
    sealed class Sampler
    {
        readonly StallRecorder rec;
        readonly ThreadStats main;
        readonly StreamWriter w;
        volatile bool stop;
        readonly long t0 = Stopwatch.GetTimestamp();
        public Sampler(StallRecorder rec, string path, ThreadStats main)
        {
            this.rec = rec; this.main = main;
            w = new StreamWriter(path, false) { AutoFlush = false };
            w.WriteLine("kind\tt_s\tframe\tstep\tframe_ms\tinput\tphys\tgap\tproc\tpost\tdraw\tphys_steps\tcpu_ms\trunq_ms\tblocked_ms\tslices\tminflt\tmajflt"
                + "\tgc0\tgc1\tgc2\tgc_pause_ms\talloc_kb\tjit_n\tjit_ms\tpipelines\tsamples\tstates_by_phase\twchan\tsyscall"
                + "\tpsi_cpu_ms\tpsi_mem_ms\tpsi_io_ms\tother_cpus_busy\tproc_threads_cpu_ms\tstart_ns\tend_ns\tcovered\tpipelines_canvas_mesh_surface_draw_special\trender_ms\trender_ready_ms\tcard_ms\tcard_frame\tmain_cpu\trender_cpu\tnotes");
            w.Flush();
        }
        public void Stop() => stop = true;

        // the current stall's samples
        int armedFrame = -1, samples;
        readonly int[,] states = new int[(int)Phase.Count, 4];     // R, S, D, other
        readonly Tally wchan = new(), syscall = new();
        Machine.Sample armMachine;
        readonly System.Collections.Generic.Dictionary<int, Done> done = new();
        readonly Row[] rows = new Row[64];
        readonly System.Text.StringBuilder row = new(1024);

        /// <summary>The sampler's part of one finished stall, kept until the main thread's row for that frame arrives.</summary>
        sealed class Done { public int Samples; public string States, Wchan, Syscall; public Machine.Delta Machine; }

        public void Run()
        {
            try { Loop(); }
            catch (Exception) { }     // a diagnostic must not end the game: an exception left on this thread would end the process
            finally
            {
                try { int n = rec.Take(rows); for (int i = 0; i < n; i++) Write(rows[i]); } catch (Exception) { }     // the rows queued at exit
                try { w.Dispose(); } catch (Exception) { }
            }
        }

        void Loop()
        {
            // a run that keeps every frame has a threshold near zero: only a frame that is really late is looked at (the machine's
            // numbers cost some 30 KB each, and their garbage made the collections such a run then showed)
            double arm = Math.Max(rec.thresholdMs / 2, 4);
            int lastSeen = -1;
            while (!stop)
            {
                Thread.Sleep(rec.sampleMs);
                long start = Volatile.Read(ref rec.frameStartShared);
                int frame = rec.frameNo;
                if (armedFrame >= 0 && frame != armedFrame) Finish();
                if (frame != lastSeen) lastSeen = frame;
                if (Ms(Stopwatch.GetTimestamp() - start) > arm)
                {
                    if (armedFrame != frame) { Reset(); armedFrame = frame; armMachine = Machine.Read(); }
                    SampleMain(rec.phase);
                }
                int n = rec.Take(rows);
                for (int i = 0; i < n; i++)
                {
                    // the main thread can queue a frame's row before this loop has seen the frame number move on
                    if (rows[i].Kind == null && rows[i].Frame == armedFrame) Finish();
                    Write(rows[i]);
                }
                if (n > 0) w.Flush();
            }
        }

        void Reset()
        {
            samples = 0; Array.Clear(states); wchan.Clear(); syscall.Clear();
        }

        void SampleMain(int ph)
        {
            samples++;
            if (main == null) { states[ph, 3]++; return; }
            char s = main.State();
            int col = s == 'R' ? 0 : s == 'S' ? 1 : s == 'D' ? 2 : 3;
            states[ph, col]++;
            if (s != 'R')
            {
                wchan.Add(main.Wchan());
                syscall.Add(main.Syscall());
            }
        }

        void Finish()
        {
            var d = new Done { Samples = samples, Machine = Machine.Read().Since(armMachine), Wchan = wchan.ToString(), Syscall = syscall.ToString() };
            var sb = new System.Text.StringBuilder();
            for (int p = 0; p < (int)Phase.Count; p++)
            {
                if (states[p, 0] + states[p, 1] + states[p, 2] + states[p, 3] == 0) continue;
                if (sb.Length > 0) sb.Append(';');
                sb.Append(PhaseNames[p]).Append(':');
                bool first = true;
                for (int c = 0; c < 4; c++)
                {
                    if (states[p, c] == 0) continue;
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append("RSD?"[c]).Append('=').Append(states[p, c]);
                }
            }
            d.States = sb.ToString();
            done[armedFrame] = d;
            if (done.Count > 256) done.Clear();     // rows that never came (a frame armed but finished under the threshold)
            armedFrame = -1;
            Reset();
        }

        void Write(in Row r)
        {
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            double t = Ms(Stopwatch.GetTimestamp() - t0) / 1000;
            if (r.Kind != null)
            {
                // the count rows keep the stall rows' columns: frame_ms = the worst frame, input = frames, phys/gap/proc = over 50/100/250 ms,
                // post = seconds, covered = of those over 50/100/250 ms, the ones under a loading screen
                var c = r.Counts;
                w.WriteLine(string.Format(ci, "{0}\t{1:F1}\t\t{2}\t{3:F1}\t{4}\t{5}\t{6}\t{7}\t{8:F1}" + new string('\t', 26) + "{9}\t{10}\t{11}/{12}/{13}" + new string('\t', 8),
                    r.Kind, t, r.Step, c.Worst, c.Frames, c.Over50, c.Over100, c.Over250, (r.EndNs - r.StartNs) / 1e9, r.StartNs, r.EndNs, c.Covered50, c.Covered100, c.Covered250));
                return;
            }
            done.TryGetValue(r.Frame, out var d);
            done.Remove(r.Frame);
            double blocked = Math.Max(0, r.FrameMs - r.CpuMs - r.RunqMs);
            var m = d?.Machine ?? default;
            // one builder for all rows, no text and no boxed number of its own: a run that keeps every frame writes hundreds a second
            row.Clear();
            row.Append(ci, $"stall\t{t:F1}\t{r.Frame}\t{r.Step}\t{r.FrameMs:F1}\t{r.InputMs:F1}\t{r.PhysMs:F1}\t{r.GapMs:F1}\t{r.ProcMs:F1}\t{r.PostMs:F1}");
            row.Append(ci, $"\t{r.DrawMs:F1}\t{r.PhysSteps}\t{r.CpuMs:F1}\t{r.RunqMs:F1}\t{blocked:F1}\t{r.Slices}\t{r.MinFlt}\t{r.MajFlt}\t{r.Gc0}\t{r.Gc1}");
            row.Append(ci, $"\t{r.Gc2}\t{r.GcPauseMs:F1}\t{r.AllocKb}\t{r.JitN}\t{r.JitMs:F1}\t{r.Pipes}\t{d?.Samples ?? 0}\t{d?.States}\t{d?.Wchan}");
            row.Append(ci, $"\t{d?.Syscall}\t{m.PsiCpuMs:F1}\t{m.PsiMemMs:F1}\t{m.PsiIoMs:F1}\t{m.OtherBusy:F2}\t{m.ProcCpuMs:F0}\t{r.StartNs}");
            row.Append(ci, $"\t{r.EndNs}\t{(r.Covered ? 1 : 0)}\t{r.PipesByKind}\t{r.RenderMs:F2}\t{r.RenderReadyMs:F2}\t{r.CardMs:F3}\t{r.CardFrame}\t{r.MainCpu}\t{r.RenderCpu}\t{r.Notes}");
            row.Append('\n');
            foreach (var part in row.GetChunks()) w.Write(part.Span);
        }
    }

    /// <summary>A small count of short strings (wait channels, system call numbers), printed most common first.</summary>
    sealed class Tally
    {
        readonly System.Collections.Generic.Dictionary<string, int> n = new();
        public void Add(string s) { if (string.IsNullOrEmpty(s)) s = "?"; n.TryGetValue(s, out int c); n[s] = c + 1; }
        public void Clear() => n.Clear();
        public override string ToString()
        {
            var l = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, int>>(n);
            l.Sort((a, b) => b.Value.CompareTo(a.Value));
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < l.Count && i < 6; i++) { if (i > 0) sb.Append(','); sb.Append(l[i].Key).Append('=').Append(l[i].Value); }
            return sb.ToString();
        }
    }

    /// <summary>A thread's /proc files, read with pread into one buffer (no allocation for the numbers).</summary>
    internal sealed class ThreadStats : IDisposable
    {
        readonly SafeFileHandle schedstat, stat;
        readonly string wchanPath, syscallPath;
        readonly byte[] buf = new byte[1024];
        // State is the sampler thread's read of the main thread's files while the main thread reads them with Read:
        // one shared buffer let either read parse the other's bytes
        readonly byte[] stateBuf = new byte[1024];
        internal struct Sample { public long CpuNs, RunqNs, Slices, MinFlt, MajFlt; public int Cpu; }

        ThreadStats(string dir)
        {
            schedstat = File.OpenHandle(dir + "/schedstat");
            stat = File.OpenHandle(dir + "/stat");
            wchanPath = dir + "/wchan"; syscallPath = dir + "/syscall";
        }

        public void Dispose() { schedstat.Dispose(); stat.Dispose(); }

        /// <summary>The calling thread's files (/proc/thread-self names the caller only, so resolve it to the task path), or null off Linux.</summary>
        public static ThreadStats ForCurrentThread()
        {
            try
            {
                if (!OperatingSystem.IsLinux()) return null;
                var target = new FileInfo("/proc/thread-self").LinkTarget;     // "<pid>/task/<tid>"
                return target == null ? null : new ThreadStats("/proc/" + target);
            }
            catch (Exception e) { GD.Print($"stall recorder: no thread stats ({e.Message})"); return null; }
        }

        public Sample Read()
        {
            var s = new Sample();
            int n = RandomAccess.Read(schedstat, buf, 0);
            int i = 0;
            s.CpuNs = Num(buf, n, ref i); s.RunqNs = Num(buf, n, ref i); s.Slices = Num(buf, n, ref i);
            n = RandomAccess.Read(stat, buf, 0);
            i = AfterComm(buf, n);
            // fields after the comm: state(3) ppid pgrp session tty tpgid flags minflt(10) cminflt majflt(12)
            Skip(buf, n, ref i, 7);
            s.MinFlt = Num(buf, n, ref i); Num(buf, n, ref i); s.MajFlt = Num(buf, n, ref i);
            Skip(buf, n, ref i, 26);     // cmajflt(13) ... exit_signal(38)
            s.Cpu = (int)Num(buf, n, ref i);     // the processor it ran on last (39)
            return s;
        }

        /// <summary>The thread's state letter (R running or runnable, S sleeping, D uninterruptible: disk, swap, some driver waits).</summary>
        public char State()
        {
            int n = RandomAccess.Read(stat, stateBuf, 0);
            int i = AfterComm(stateBuf, n);
            while (i < n && stateBuf[i] == ' ') i++;
            return i < n ? (char)stateBuf[i] : '?';
        }

        public string Wchan() { try { return File.ReadAllText(wchanPath).Trim(); } catch { return "?"; } }
        public string Syscall()
        {
            try
            {
                var p = File.ReadAllText(syscallPath).Trim().Split(' ');
                var name = SyscallName(p[0]);
                // a file read: name the file (the first argument is the descriptor), so a page-cache miss on this thread shows what it read
                if ((p[0] == "0" || p[0] == "17") && p.Length > 1 && int.TryParse(p[1].AsSpan(2), System.Globalization.NumberStyles.HexNumber, null, out int fd))
                {
                    try { name += ":" + Path.GetFileName(new FileInfo("/proc/self/fd/" + fd).LinkTarget); } catch { }
                }
                return name;
            }
            catch { return "?"; }
        }

        /// <summary>x86-64 numbers of the calls a game thread waits in.</summary>
        static string SyscallName(string nr) => nr switch
        {
            "0" => "read", "1" => "write", "7" => "poll", "9" => "mmap", "11" => "munmap", "16" => "ioctl", "17" => "pread64", "23" => "select",
            "35" => "nanosleep", "45" => "recvfrom", "47" => "recvmsg", "202" => "futex", "230" => "clock_nanosleep", "232" => "epoll_wait",
            "257" => "openat", "270" => "pselect6", "271" => "ppoll", "281" => "epoll_pwait", "running" => "running", _ => "nr" + nr,
        };

        static int AfterComm(byte[] b, int n) { int i = n - 1; while (i > 0 && b[i] != (byte)')') i--; return i + 1; }
        static void Skip(byte[] b, int n, ref int i, int fields)
        {
            for (int f = 0; f < fields; f++) { while (i < n && b[i] == ' ') i++; while (i < n && b[i] != ' ') i++; }
        }
        internal static long Num(byte[] b, int n, ref int i)
        {
            while (i < n && (b[i] == ' ' || b[i] == '\n')) i++;
            bool neg = i < n && b[i] == '-'; if (neg) i++;
            long v = 0;
            while (i < n && b[i] >= '0' && b[i] <= '9') v = v * 10 + (b[i++] - '0');
            return neg ? -v : v;
        }
    }

    /// <summary>Machine-wide numbers over a stall: pressure stall totals (PSI "some", µs), other CPUs' busy share, this process's CPU.</summary>
    internal struct Machine
    {
        internal struct Sample { public long PsiCpu, PsiMem, PsiIo, Busy, Total, ProcTicks; public bool Ok; }
        internal struct Delta { public double PsiCpuMs, PsiMemMs, PsiIoMs, OtherBusy, ProcCpuMs; }

        public static Sample Read()
        {
            var s = new Sample();
            try
            {
                s.PsiCpu = PsiSome("/proc/pressure/cpu"); s.PsiMem = PsiSome("/proc/pressure/memory"); s.PsiIo = PsiSome("/proc/pressure/io");
                var cpu = File.ReadLines("/proc/stat").GetEnumerator();
                if (cpu.MoveNext())
                {
                    var f = cpu.Current.Split(' ', StringSplitOptions.RemoveEmptyEntries);     // cpu user nice system idle iowait irq softirq steal
                    long idle = long.Parse(f[4]) + long.Parse(f[5]);
                    long total = 0; for (int k = 1; k < f.Length && k <= 8; k++) total += long.Parse(f[k]);
                    s.Busy = total - idle; s.Total = total;
                }
                cpu.Dispose();
                var ps = File.ReadAllText("/proc/self/stat");
                var pf = ps[(ps.LastIndexOf(')') + 2)..].Split(' ');     // state is pf[0]; utime pf[11], stime pf[12]
                s.ProcTicks = long.Parse(pf[11]) + long.Parse(pf[12]);
                s.Ok = true;
            }
            catch (Exception) { }
            return s;
        }

        static long PsiSome(string path)
        {
            foreach (var line in File.ReadLines(path))
            {
                if (!line.StartsWith("some")) continue;
                int t = line.IndexOf("total=", StringComparison.Ordinal);
                return t < 0 ? 0 : long.Parse(line[(t + 6)..]);
            }
            return 0;
        }
    }
}

static class StallMachineExt
{
    /// <summary>The change since an earlier sample; the other CPUs' busy share is the machine's busy share without this process's own CPU time.</summary>
    internal static StallRecorder.Machine.Delta Since(this StallRecorder.Machine.Sample now, StallRecorder.Machine.Sample then)
    {
        if (!now.Ok || !then.Ok) return default;
        double tick = 1000.0 / 100;     // USER_HZ
        long total = now.Total - then.Total, busy = now.Busy - then.Busy, mine = now.ProcTicks - then.ProcTicks;
        return new StallRecorder.Machine.Delta
        {
            PsiCpuMs = (now.PsiCpu - then.PsiCpu) / 1000.0, PsiMemMs = (now.PsiMem - then.PsiMem) / 1000.0, PsiIoMs = (now.PsiIo - then.PsiIo) / 1000.0,
            OtherBusy = total > 0 ? Math.Max(0, (double)(busy - mine) / total) : 0,
            ProcCpuMs = mine * tick,
        };
    }
}
