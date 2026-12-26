using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// field_steady's --cost 1: what the sampled frames cost, for a comparison of two builds on the same field and server npcs
/// (run with --fixed-fps 60 --disable-vsync, so both draw the same frames). Prints the median and 95th percentile of the
/// frame's wall time, the viewport's render CPU and GPU time, the median of the effects' own process time, the effects per
/// frame, their bytes per effect frame, and the draw calls.
/// </summary>
public partial class FieldSteadyCheck
{
    bool costOn;
    Rid costVp;
    long costLast, costTicks, costBytes, costInstances;
    readonly List<double> costWall = new(8192), costCpu = new(8192), costGpu = new(8192), costFx = new(8192), costDraws = new(8192);

    void StepCost(int n)
    {
        if (n > Run) return;
        long now = Stopwatch.GetTimestamp();
        if (n == 0)
        {
            costVp = GetViewport().GetViewportRid();
            RenderingServer.ViewportSetMeasureRenderTime(costVp, true);
            EffectInstance.Count = true;
            EffectInstance.CountBytes = EffectInstance.CountTicks = EffectInstance.CountInstances = 0;
        }
        else if (n > 3)   // the first measured frames' times are read back a few frames late
        {
            costWall.Add((now - costLast) * 1000.0 / Stopwatch.Frequency);
            costCpu.Add(RenderingServer.ViewportGetMeasuredRenderTimeCpu(costVp));
            costGpu.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(costVp));
            costFx.Add((EffectInstance.CountTicks - costTicks) * 1000.0 / Stopwatch.Frequency);
            costDraws.Add(RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame));
        }
        costTicks = EffectInstance.CountTicks; costBytes = EffectInstance.CountBytes; costInstances = EffectInstance.CountInstances;
        costLast = Stopwatch.GetTimestamp();
    }

    bool threadsOn, pan;
    readonly ThreadCost threads = new();
    Transform3D panFrom, panTo;

    (long field, long body, long effect) sortWrites;

    AlphaSort fieldSort;

    static AlphaSort FindSort(Node at)
    {
        if (at is AlphaSort s) return s;
        foreach (var c in at.GetChildren())
            if (FindSort(c) is { } found) return found;
        return null;
    }

    (long field, long body, long effect) SortWrites() => ((fieldSort ??= FindSort(GetTree().CurrentScene))?.Writes ?? 0, CharacterAlphaSort.OffsetWrites, EffectInstance.KeyWrites);

    void StepThreads(int n)
    {
        if (n == 0) { ThreadCost.FindRenderThread(); costVp = GetViewport().GetViewportRid(); RenderingServer.ViewportSetMeasureRenderTime(costVp, true); }
        else if (n == 10) { threads.Begin(); sortWrites = SortWrites(); }
        else if (n > 10 && n < Run) threads.Frame(costVp);
        else if (n == Run) { threads.End(); var s = SortWrites(); sortWrites = (s.field - sortWrites.field, s.body - sortWrites.body, s.effect - sortWrites.effect); }
    }

    // up to 3 degrees around the eye's own up axis, from wherever the field's camera is
    void Pan()
    {
        if (GetViewport().GetCamera3D() is not { } cam) return;
        if (cam.GlobalTransform != panTo) panFrom = cam.GlobalTransform;
        cam.GlobalTransform = panFrom with { Basis = panFrom.Basis * new Basis(Vector3.Up, Mathf.DegToRad(3f) * Mathf.Sin(frames * 0.02f)) };
        panTo = cam.GlobalTransform;
    }

    void PrintCost()
    {
        if (!costOn || costWall.Count == 0) return;
        static string P(List<double> v) { v.Sort(); return $"{v[v.Count / 2]:0.000} / {v[v.Count * 95 / 100]:0.000}"; }
        GD.Print($"field steady: cost over {costWall.Count} frames, median / p95: wall {P(costWall)} ms, render CPU {P(costCpu)} ms, GPU {P(costGpu)} ms, "
            + $"effects {P(costFx)} ms, draws {P(costDraws)}; {(double)costInstances / costWall.Count:0.0} effects per frame, {(double)costBytes / Math.Max(costInstances, 1):0.0} B per effect frame");
    }
}
