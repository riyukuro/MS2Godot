using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>The frame rate part of the crowd check: how long whole frames take when nothing holds them back.</summary>
public partial class CrowdCostCheck
{
    /// <summary>MS2_CROWD_SIZE=WxH[,WxH]: the size of the picture; the frame times are taken at each.</summary>
    static readonly Vector2I[] PictureSizes = Env("MS2_CROWD_SIZE", "1920x1080").Split(',').Select(s => s.Split('x'))
        .Select(p => new Vector2I(int.Parse(p[0], CultureInfo.InvariantCulture), int.Parse(p[1], CultureInfo.InvariantCulture))).ToArray();

    /// <summary>One frame of a crowd whose fights and walks go by the clock (60 steps a second), not by the frame count: a
    /// faster run must not get more casts for it.</summary>
    async Task TimedStep(Crowd c, long since)
    {
        for (int due = (int)(Stopwatch.GetElapsedTime(since).TotalSeconds * 60) - timedSteps; due > 0; due--) { timedSteps++; c.Tick++; c.Step(); }
        await Frame();
        if (!present) RenderingServer.ForceDraw(false, GetProcessDeltaTime());
    }
    int timedSteps;

    /// <summary>Uncapped windows of MS2_CROWD_FRAMES seconds: the time between frames as a player gets it, which is the slower
    /// of the main thread, the render thread and the GPU. Without MS2_CROWD_PRESENT the frame is drawn but not shown. With the
    /// tables on and MS2_CROWD_TURNS=n, n more pairs of windows in the same process, the tables in and out of the shaders.</summary>
    async Task FrameTimes(string name, string state, Crowd c, double seconds)
    {
        int cap = Engine.MaxFps;
        Engine.MaxFps = 0;
        foreach (var size in PictureSizes)
        {
            screen.Size = size;
            await Window(name, state, c, seconds, DrawTables.On ? "tables" : "plain");
        }
        screen.Size = PictureSizes[0];
        int turns = DrawTables.On ? (int)Num("MS2_CROWD_TURNS", 0) : 0;
        if (turns > 0)
        {
            var shaders = ModelBuilder.CharacterAndGlowShaders().ToList();
            var codes = shaders.Select(s => s.Code).ToList();
            for (int r = 0; r < turns * 2; r++)
            {
                bool plain = r % 4 is 1 or 2;
                for (int i = 0; i < shaders.Count; i++) shaders[i].Code = plain ? DrawTables.PlainCode(codes[i]) : codes[i];
                await Window(name, state, c, seconds, plain ? "turn-plain" : "turn-tables");
            }
            for (int i = 0; i < shaders.Count; i++) shaders[i].Code = codes[i];
        }
        Engine.MaxFps = cap;
    }

    async Task Window(string name, string state, Crowd c, double seconds, string how)
    {
        var frames = new List<double>(1 << 14);
        long since = Stopwatch.GetTimestamp();
        timedSteps = 0;
        while (Stopwatch.GetElapsedTime(since).TotalSeconds < 1.5) await TimedStep(c, since);
        GC.Collect();
        for (int i = 0; i < 10; i++) await TimedStep(c, since);
        double waited = Queued();
        var k = new Clock();
        k.Begin();
        long last = Stopwatch.GetTimestamp();
        while (k.Elapsed < seconds)
        {
            await TimedStep(c, since);
            long now = Stopwatch.GetTimestamp();
            frames.Add((now - last) * 1000.0 / Stopwatch.Frequency);
            last = now;
            k.Frames++;
        }
        k.End();
        waited = (Queued() - waited) / k.Frames;
        for (int i = 0; i < 8; i++) { await TimedStep(c, since); k.GpuMs += RenderingServer.ViewportGetMeasuredRenderTimeGpu(view) / 8; }
        frames.Sort();
        double At(double part) => frames[Math.Min(frames.Count - 1, (int)(frames.Count * part))];
        GD.Print(F($"crowd FRAMES [{name} {state} {screen.Size.X}x{screen.Size.Y}] {how}: median {At(0.5):F3} p95 {At(0.95):F3} p99 {At(0.99):F3} mean {frames.Average():F3} ms, {frames.Count} frames; main {k.MainMs:F3} render {k.RenderMs:F3} gpu {k.GpuMs:F3} no core {waited:F3} ms, load {Load()}"));
    }
}
