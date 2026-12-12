using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Godot;

namespace Ms2Godot;

/// <summary>
/// Diagnostic, off unless MS2_FIRSTUSE=&lt;tsv path&gt; is set (FrameRateClock adds it at start-up; when off nothing is created
/// and nothing runs per frame). It writes one row per frame, for the first-use stutter census: the frame's length (from the
/// start of one process step to the next, so it holds the draw too), the engine's pipeline compilations during it by source
/// (canvas, mesh, surface, draw, specialization), and the other costs a first use pays: methods the JIT compiled on the main
/// thread and the time it took (jit_us), collections, bytes the main thread allocated, engine objects gained, and the video and texture memory used. <see cref="Step"/>
/// labels the rows (a scripted run sets it as it opens a window, plays an effect or switches a mode), so a spike is read
/// against what the run was doing. The file is written when the tree exits; tools/stall/firstuse-census.py turns it into
/// the census table (a spike is a frame over twice the median).
/// </summary>
public sealed partial class FirstUseCensus : Node
{
    public static string OutPath => TestHooks.Env(Hook.FIRSTUSE);
    public static bool Enabled => !string.IsNullOrEmpty(OutPath);
    /// <summary>The label of what the run is doing now, written into each row. Set it only from the main thread.</summary>
    public static string Step = "";

    static readonly RenderingServer.RenderingInfo[] PipeKinds = {
        RenderingServer.RenderingInfo.PipelineCompilationsCanvas, RenderingServer.RenderingInfo.PipelineCompilationsMesh,
        RenderingServer.RenderingInfo.PipelineCompilationsSurface, RenderingServer.RenderingInfo.PipelineCompilationsDraw,
        RenderingServer.RenderingInfo.PipelineCompilationsSpecialization };

    struct Row
    {
        public long Frame; public double Ms; public string Step;
        public int P0, P1, P2, P3, P4, Jit, Gc0, Gc2; public long AllocKb, Objects, VideoKb, JitUs;
    }

    Row[] rows = new Row[4096];
    int count;
    readonly ulong[] pipes = new ulong[PipeKinds.Length], p = new ulong[PipeKinds.Length];
    long last, frame, alloc;
    int jit, gc0, gc2;
    TimeSpan jitTime;
    long objects;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        ProcessPriority = int.MinValue;
        Snap();
        GD.Print($"first use census: every frame to {OutPath}, from process frame {Engine.GetProcessFrames() + 1}");
    }

    void Snap()
    {
        for (int k = 0; k < PipeKinds.Length; k++) pipes[k] = RenderingServer.GetRenderingInfo(PipeKinds[k]);
        jit = (int)System.Runtime.JitInfo.GetCompiledMethodCount(true);
        jitTime = System.Runtime.JitInfo.GetCompilationTime(true);
        gc0 = GC.CollectionCount(0); gc2 = GC.CollectionCount(2);
        alloc = GC.GetAllocatedBytesForCurrentThread();
        objects = (long)Performance.GetMonitor(Performance.Monitor.ObjectCount);
    }

    public override void _Process(double delta)
    {
        long now = Stopwatch.GetTimestamp();
        if (last != 0)
        {
            if (count == rows.Length) Array.Resize(ref rows, rows.Length * 2);
            ref var r = ref rows[count++];
            r.Frame = frame; r.Ms = (now - last) * 1000.0 / Stopwatch.Frequency; r.Step = Step;
            for (int k = 0; k < p.Length; k++) p[k] = RenderingServer.GetRenderingInfo(PipeKinds[k]);
            r.P0 = (int)(p[0] - pipes[0]); r.P1 = (int)(p[1] - pipes[1]); r.P2 = (int)(p[2] - pipes[2]);
            r.P3 = (int)(p[3] - pipes[3]); r.P4 = (int)(p[4] - pipes[4]);
            int j = (int)System.Runtime.JitInfo.GetCompiledMethodCount(true);
            r.Jit = j - jit;
            r.JitUs = (long)(System.Runtime.JitInfo.GetCompilationTime(true) - jitTime).TotalMicroseconds;
            r.Gc0 = GC.CollectionCount(0) - gc0; r.Gc2 = GC.CollectionCount(2) - gc2;
            r.AllocKb = (GC.GetAllocatedBytesForCurrentThread() - alloc) / 1024;
            long o = (long)Performance.GetMonitor(Performance.Monitor.ObjectCount);
            r.Objects = o - objects;
            r.VideoKb = (long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed) / 1024;
            frame++;
        }
        Snap();
        last = Stopwatch.GetTimestamp();
    }

    public override void _ExitTree()
    {
        var sb = new StringBuilder("frame\tms\tstep\tcanvas\tmesh\tsurface\tdraw\tspec\tjit\tjit_us\tgc0\tgc2\talloc_kb\tobjects\tvideo_kb\n");
        var ic = CultureInfo.InvariantCulture;
        for (int i = 0; i < count; i++)
        {
            ref var r = ref rows[i];
            sb.Append(r.Frame).Append('\t').Append(r.Ms.ToString("F2", ic)).Append('\t').Append(r.Step ?? "").Append('\t')
              .Append(r.P0).Append('\t').Append(r.P1).Append('\t').Append(r.P2).Append('\t').Append(r.P3).Append('\t').Append(r.P4).Append('\t')
              .Append(r.Jit).Append('\t').Append(r.JitUs).Append('\t').Append(r.Gc0).Append('\t').Append(r.Gc2).Append('\t').Append(r.AllocKb).Append('\t')
              .Append(r.Objects).Append('\t').Append(r.VideoKb).Append('\n');
        }
        File.WriteAllText(OutPath, sb.ToString());
        GD.Print($"first use census: {count} frames written to {OutPath}");
    }
}
