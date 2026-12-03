using System;
using Godot;

namespace Ms2Godot;

/// <summary>Diagnostic render counters over a window of frames: GPU and CPU render time of one viewport (its measured render
/// time, ms, which the renderer only takes while measuring is on, and reads 0 for the first frames after that), draw calls,
/// primitives and objects drawn (the frame's RenderingInfo, which counts every viewport drawn that frame, sub-viewports
/// included), and the video, texture and buffer memory at the window's end. Call Sample once per frame and Line at the
/// window's end (it resets). Headless (the dummy renderer) every value reads 0. Used by FrameProbe and the perf gate;
/// nothing in the game creates one.</summary>
public sealed class RenderProbe
{
    readonly Rid vp;
    public readonly bool Timing;
    int n;
    double gpu, gpuMax, cpu, cpuMax;
    long draws, drawsMax, prims, primsMax, objs, objsMax;

    /// <param name="timing">turns the viewport's render time measuring on (it stays on); false reads counts only, so a
    /// run can compare the frame time with measuring on and off.</param>
    public RenderProbe(Viewport viewport, bool timing)
    {
        vp = viewport.GetViewportRid();
        Timing = timing;
        if (timing) RenderingServer.ViewportSetMeasureRenderTime(vp, true);
    }

    public int Frames => n;
    public double GpuAvg => n == 0 ? 0 : gpu / n;
    public double GpuMax => gpuMax;
    public double CpuAvg => n == 0 ? 0 : cpu / n;
    public double CpuMax => cpuMax;
    public long DrawsAvg => n == 0 ? 0 : draws / n;
    public long DrawsMax => drawsMax;
    public long PrimsAvg => n == 0 ? 0 : prims / n;
    public long PrimsMax => primsMax;
    public long ObjsAvg => n == 0 ? 0 : objs / n;
    public long ObjsMax => objsMax;

    /// <summary>Adds the last drawn frame. The measured times lag the frame by the renderer's frame queue (2 frames), so a
    /// window's max can belong to the frame just before it.</summary>
    public void Sample()
    {
        n++;
        if (Timing)
        {
            double g = RenderingServer.ViewportGetMeasuredRenderTimeGpu(vp), c = RenderingServer.ViewportGetMeasuredRenderTimeCpu(vp);
            gpu += g; cpu += c;
            if (g > gpuMax) gpuMax = g;
            if (c > cpuMax) cpuMax = c;
        }
        long d = (long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame);
        long p = (long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame);
        long o = (long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalObjectsInFrame);
        draws += d; prims += p; objs += o;
        if (d > drawsMax) drawsMax = d;
        if (p > primsMax) primsMax = p;
        if (o > objsMax) objsMax = o;
    }

    public void Reset() { n = 0; gpu = gpuMax = cpu = cpuMax = 0; draws = drawsMax = prims = primsMax = objs = objsMax = 0; }

    public static long VideoMem => (long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed);
    public static long TextureMem => (long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TextureMemUsed);
    public static long BufferMem => (long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.BufferMemUsed);

    /// <summary>One line for the window, then resets.</summary>
    public string Line()
    {
        string t = Timing ? $"gpu ms {GpuAvg:F2} max {GpuMax:F2} render cpu ms {CpuAvg:F2} max {CpuMax:F2} " : "gpu ms off ";
        string s = t + $"draws {DrawsAvg} max {DrawsMax} prims {PrimsAvg} max {PrimsMax} drawn {ObjsAvg} max {ObjsMax} " +
                   $"vmem MB {VideoMem / 1048576.0:F1} tex {TextureMem / 1048576.0:F1} buf {BufferMem / 1048576.0:F1}";
        Reset();
        return s;
    }

    /// <summary>The adapter, its API version, the driver and the rendering method, for the head of a run's log.</summary>
    public static string Device()
    {
        return $"{RenderingServer.GetVideoAdapterName()} ({RenderingServer.GetVideoAdapterVendor()}, {RenderingServer.GetVideoAdapterType()}) " +
               $"{RenderingServer.GetCurrentRenderingDriverName()} {RenderingServer.GetVideoAdapterApiVersion()} {RenderingServer.GetCurrentRenderingMethod()}";
    }
}
