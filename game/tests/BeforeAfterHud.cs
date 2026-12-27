// The "hud" scene of BeforeAfter: what each part of the user interface costs while the player stands still in the first town.
//   cost <what> ms per frame of every script node's _Process (the nodes are called by hand for the window, so each is timed alone);
//               a movie's row also counts the frames in which its display list changed
//   canvas      the draw calls that go away when one layer, or one movie, is hidden for a few frames
//   inner       the viewports beside the main one, their size, how often they are drawn and what drawing them costs
//   hide_*      windows with one of the dearest movies hidden, each between two untouched ones (render thread and script)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using Godot;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

public sealed partial class BeforeAfter
{
    partial void HudScenes(ref IEnumerable<Func<bool>> scene) => scene = HudCosts();

    sealed class NodeCost { public Node Node; public string Name; public double Ms, Max; public int Changed; public long Marks; }
    List<NodeCost> byHand;
    int handFrames;

    static string NameOf(Node n) => n is As3View v ? $"movie {v.Player.Main?.Key ?? "native " + v.GetParent()?.Name}" : n.GetType().Name;
    static bool HasProcess(Type t) => t.GetMethod("_Process", BindingFlags.Instance | BindingFlags.Public, new[] { typeof(double) }) is { } m && m.DeclaringType!.Assembly == typeof(Field).Assembly;

    void TakeByHand()
    {
        byHand = Under<Node>(GetTree().Root).Where(n => n != this && n.GetParent() != this && n.IsProcessing() && n.CanProcess() && HasProcess(n.GetType()))
            .Select(n => new NodeCost { Node = n, Name = NameOf(n) }).OrderBy(c => c.Node.ProcessPriority).ToList();
        handFrames = 0;
        foreach (var c in byHand) { c.Node.SetProcess(false); if (c.Node is As3View v) c.Marks = v.Player.RT.DisplayMarks; }
    }

    bool StepByHand(double delta, int frames)
    {
        foreach (var c in byHand)
        {
            if (!IsInstanceValid(c.Node) || !c.Node.IsInsideTree()) continue;
            long t = Stopwatch.GetTimestamp();
            c.Node._Process(delta);
            double ms = Stopwatch.GetElapsedTime(t).TotalMilliseconds;
            c.Ms += ms; c.Max = Math.Max(c.Max, ms);
            if (c.Node is As3View v && v.Player is { } p) { if (p.RT.DisplayMarks != c.Marks) c.Changed++; c.Marks = p.RT.DisplayMarks; }
        }
        return ++handFrames >= frames;
    }

    void GiveBack(string window)
    {
        foreach (var c in byHand) if (IsInstanceValid(c.Node)) c.Node.SetProcess(true);
        int n = handFrames;
        Say($"cost {window} frames {n} nodes {byHand.Count} total {F(byHand.Sum(c => c.Ms) / n, "F3")}");
        foreach (var g in byHand.GroupBy(c => c.Name).OrderByDescending(g => g.Sum(c => c.Ms)).Take(45))
            Say($"cost {window} ms {F(g.Sum(c => c.Ms) / n, "F4")} max {F(g.Max(c => c.Max), "F2")} count {g.Count()} changed {g.Sum(c => c.Changed)}/{n} name {g.Key}");
        byHand = null;
    }

    long CanvasDraws() => RenderingServer.ViewportGetRenderInfo(GetTree().Root.GetViewportRid(), RenderingServer.ViewportRenderInfoType.Canvas, RenderingServer.ViewportRenderInfo.DrawCallsInFrame);
    Func<bool> Frames(int n) => () => n-- <= 0;

    IEnumerable<Func<bool>> HudCosts()
    {
        yield return For(6);
        foreach (string w in new[] { "stand1", "stand2" })
        {
            TakeByHand();
            yield return () => StepByHand(GetProcessDeltaTime(), 100);
            GiveBack(w);
            yield return For(1);
        }
        var root = GetTree().Root;
        foreach (var v in Under<SubViewport>(root))
        {
            RenderingServer.ViewportSetMeasureRenderTime(v.GetViewportRid(), true);
        }
        yield return For(1);
        foreach (var v in Under<SubViewport>(root))
        {
            var rid = v.GetViewportRid();
            long Calls(RenderingServer.ViewportRenderInfoType t) => RenderingServer.ViewportGetRenderInfo(rid, t, RenderingServer.ViewportRenderInfo.DrawCallsInFrame);
            Say($"inner size {v.Size} update {v.RenderTargetUpdateMode} calls 3d {Calls(RenderingServer.ViewportRenderInfoType.Visible)} shadow {Calls(RenderingServer.ViewportRenderInfoType.Shadow)} canvas {Calls(RenderingServer.ViewportRenderInfoType.Canvas)} " +
                $"render_ms {F(RenderingServer.ViewportGetMeasuredRenderTimeCpu(rid), "F3")} gpu_ms {F(RenderingServer.ViewportGetMeasuredRenderTimeGpu(rid), "F3")} at {v.GetPath()}");
        }
        yield return Frames(4);
        Say($"canvas all calls {CanvasDraws()}");
        foreach (var l in Under<CanvasLayer>(root).Where(l => l.Visible).ToList())
        {
            yield return Frames(4);
            long before = CanvasDraws();
            if (!IsInstanceValid(l)) continue;
            l.Visible = false; yield return Frames(4); long without = CanvasDraws();
            if (IsInstanceValid(l)) { l.Visible = true; if (before != without) Say($"canvas layer {l.Layer} calls {before - without} {l.GetType().Name} at {l.GetPath()}"); }
        }
        var draws = new List<(As3View View, long Calls)>();
        foreach (var v in Under<As3View>(root).Where(v => v.IsVisibleInTree()).ToList())
        {
            yield return Frames(4);
            long before = CanvasDraws();
            if (!IsInstanceValid(v)) continue;
            v.Visible = false; yield return Frames(4); long without = CanvasDraws();
            if (!IsInstanceValid(v)) continue;
            v.Visible = true;
            draws.Add((v, before - without));
        }
        foreach (var (v, calls) in draws.OrderByDescending(d => d.Calls)) Say($"canvas movie calls {calls} {NameOf(v)}");
        foreach (int round in new[] { 1, 2 })
            foreach (var (v, _) in draws.OrderByDescending(d => d.Calls).Take(6))
            {
                string name = NameOf(v).Replace(' ', '_');
                yield return For(0.5);
                Begin(); yield return For(4); End($"hide_{round}_{name}_a");
                v.Visible = false; yield return For(0.5);
                Begin(); yield return For(4); End($"hide_{round}_{name}_hidden");
                v.Visible = true; yield return For(0.5);
                Begin(); yield return For(4); End($"hide_{round}_{name}_b");
            }
    }
}
