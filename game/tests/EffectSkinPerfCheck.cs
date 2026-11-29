using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Perf probe (res://tests/effect_skin_perf.tscn, on a display, game data) of skinned effect meshes: MS2_SKIN_FX_N effects
/// (default 50) round-robin over three common effects whose skinned meshes sit on keyed bones (the move-click marker, a
/// berserker cast and a ranger cast), each played again as soon as it ends (Release -> Restart), on a grid in front of one
/// camera, with vsync off and no fps cap. After a 300 frame warm-up it records 600 frames: wall frame time (median, p95,
/// worst), the main viewport's measured render CPU and GPU time, main-thread bytes per frame, the effects' own _Process
/// time and bytes (EffectInstance.Count), ObjectCount, and the Skeleton3D nodes and bones drawn. Prints one "skin fx perf:"
/// line and quits 0.
/// </summary>
public partial class EffectSkinPerfCheck : Node3D
{
    const string Archive = "Resource/Model/Effect";
    // the move-click marker (every click-to-move), Blood Slash's cast (10200252) and Eagle Strike's cast (10500081);
    // MS2_SKIN_FX_NIFS (comma separated, Resource/Model/Effect paths) plays others
    static readonly string[] Nifs = (System.Environment.GetEnvironmentVariable("MS2_SKIN_FX_NIFS") ??
        "ch/common/eff_mouse_cilck.nif,ch/skill/berserker/eff_berserker_bloodslash_cast_01.nif,ch/skill/ranger/eff_ranger_eaglestrike_cast_01_a.nif").Split(',');
    const int Warm = 300, Window = 600;
    readonly List<double> frameMs = new(Window), cpuMs = new(Window), gpuMs = new(Window);
    readonly Stopwatch sw = new();
    EffectInstance[] pending;
    int npending, frame, restarts;
    long bytes0, gen0, objects0;
    TimeSpan cpu0;
    Rid vp;

    public override void _Ready()
    {
        int n = int.TryParse(System.Environment.GetEnvironmentVariable("MS2_SKIN_FX_N"), out var v) && v > 0 ? v : 50;
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Engine.MaxFps = 0;
        var packs = PackSet.Shared(Settings.DataDir);
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        var builder = new ModelBuilder(spec, packs) { TextureArchives = new[] { ModelBuilder.TextureArchive, Archive } };
        var scenes = new EffectScene[Nifs.Length];
        for (int i = 0; i < Nifs.Length; i++) scenes[i] = EffectScene.Load(NifFile.Load(spec, packs.Read(Archive, Nifs[i])));
        pending = new EffectInstance[n];
        int cols = (int)Math.Ceiling(Math.Sqrt(n));
        const float step = 350;
        Action<EffectInstance> release = fx => pending[npending++] = fx;
        for (int i = 0; i < n; i++)
        {
            var sc = scenes[i % scenes.Length];
            var fx = new EffectInstance(sc, builder, (float)sc.Duration, i + 1)
            {
                Position = new Vector3((i % cols - (cols - 1) * 0.5f) * step, 0, -(i / cols) * step),
                Delay = i % 10 * 0.07f,                              // spread the phases
                Release = release,
            };
            fx.FileSpace = Transform3D.Identity;
            AddChild(fx);
        }
        float depth = (n / cols) * step;
        var cam = new Camera3D { Far = 100000, Fov = 50 };
        AddChild(cam);
        cam.LookAtFromPosition(new Vector3(0, cols * step * 0.6f + 400, cols * step * 0.6f + 600), new Vector3(0, 0, -depth * 0.5f));
        cam.Current = true;
        vp = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(vp, true);
    }

    public override void _Process(double delta)
    {
        for (int i = 0; i < npending; i++) { pending[i].Restart(0); restarts++; }
        npending = 0;
        if (frame == Warm)
        {
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            EffectInstance.CountBytes = EffectInstance.CountTicks = EffectInstance.CountInstances = 0;
            EffectInstance.Count = true;
            bytes0 = GC.GetAllocatedBytesForCurrentThread();
            gen0 = GC.CollectionCount(0);
            objects0 = (long)Performance.GetMonitor(Performance.Monitor.ObjectCount);
            cpu0 = Process.GetCurrentProcess().TotalProcessorTime;
        }
        if (frame > Warm)
        {
            frameMs.Add(sw.Elapsed.TotalMilliseconds);
            cpuMs.Add(RenderingServer.ViewportGetMeasuredRenderTimeCpu(vp));
            gpuMs.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(vp));
        }
        sw.Restart();
        if (++frame <= Warm + Window) return;
        EffectInstance.Count = false;
        long bytes = GC.GetAllocatedBytesForCurrentThread() - bytes0;
        double cpu = (Process.GetCurrentProcess().TotalProcessorTime - cpu0).TotalMilliseconds / Window;
        long objects = (long)Performance.GetMonitor(Performance.Monitor.ObjectCount);
        int skels = 0, bones = 0, fxs = 0;
        foreach (var c in GetChildren())
            if (c is EffectInstance e) { fxs++; Count(e, ref skels, ref bones); }
        GD.Print($"skin fx perf: {fxs} effects ({Nifs.Length} nifs round-robin), {Window} frames, {restarts} restarts: " +
                 $"process cpu {cpu:0.000} ms/frame (all threads), frame median {P(frameMs, 0.5):0.000} p95 {P(frameMs, 0.95):0.000} worst {P(frameMs, 1):0.000} ms, " +
                 $"render cpu median {P(cpuMs, 0.5):0.000} gpu median {P(gpuMs, 0.5):0.000} p95 {P(gpuMs, 0.95):0.000} ms, " +
                 $"effects _Process {EffectInstance.CountTicks * 1000.0 / Stopwatch.Frequency / Window:0.000} ms/frame {EffectInstance.CountBytes / Window} B/frame, " +
                 $"{bytes / Window} B/frame main thread, gen0 {GC.CollectionCount(0) - gen0}, ObjectCount {objects} ({objects - objects0:+0;-0} over the window), " +
                 $"{skels} Skeleton3D with {bones} bones, draw calls {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)}, " +
                 $"objects drawn {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalObjectsInFrame)}");
        SetProcess(false);
        GetTree().Quit(0);
    }

    static void Count(Node n, ref int skels, ref int bones)
    {
        foreach (var c in n.GetChildren())
        {
            if (c is Skeleton3D s) { skels++; bones += s.GetBoneCount(); }
            Count(c, ref skels, ref bones);
        }
    }

    static double P(List<double> l, double q)
    {
        var a = l.ToArray();
        Array.Sort(a);
        return a[Math.Min(a.Length - 1, (int)(q * a.Length))];
    }
}
