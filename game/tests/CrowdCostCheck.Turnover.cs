using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>The parts of the crowd check about players who come and go: the memory they leave behind and the frames they cost
/// when they are first seen.</summary>
public partial class CrowdCostCheck
{
    /// <summary>The crowd leaves and another of the same size comes, as at a change of the field.</summary>
    async Task Changes(string what, int times)
    {
        for (int i = 0; i <= times; i++)
        {
            if (i > 0)
            {
                Crowd c = what[0] == 'p' ? new Players(this, int.Parse(what[1..], CultureInfo.InvariantCulture)) : new Npcs(this, what[0] == 'b', int.Parse(what[1..], CultureInfo.InvariantCulture));
                await c.Enter();
                for (int k = 0; k < 30; k++) await Step(c);
                await c.Leave();
            }
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            for (int k = 0; k < 20; k++) { await Frame(); RenderingServer.ForceDraw(false, 0.016); }
            double Mb(RenderingServer.RenderingInfo k) => RenderingServer.GetRenderingInfo(k) / 1048576.0;
            GD.Print(F($"crowd CHANGE [{what}] {i}: buffers {Mb(RenderingServer.RenderingInfo.BufferMemUsed):F2} MB, textures {Mb(RenderingServer.RenderingInfo.TextureMemUsed):F2} MB, video {Mb(RenderingServer.RenderingInfo.VideoMemUsed):F2} MB"));
        }
    }

    async Task FirstSight(string what, Players c, int more)
    {
        for (int i = 0; i < 60; i++) await Step(c);
        var worst = new List<(double Main, double Render, double Wall, double Free)>();
        for (int p = 0; p < more; p++)
        {
            c.Come(c.Count + p);
            var w = (Main: 0.0, Render: 0.0, Wall: 0.0, Free: 0.0);
            for (int i = 0; i < 45; i++)
            {
                long wall = Stopwatch.GetTimestamp();
                double main = OnCore(System.Environment.ProcessId), render = OnCore(Clock.RenderTid), queued = Queued();
                await Step(c);
                double passed = Stopwatch.GetElapsedTime(wall).TotalMilliseconds;
                w = (Math.Max(w.Main, OnCore(System.Environment.ProcessId) - main), Math.Max(w.Render, OnCore(Clock.RenderTid) - render), Math.Max(w.Wall, passed), Math.Max(w.Free, passed - (Queued() - queued)));
            }
            worst.Add(w);
            if (w.Wall > 100) GD.Print(F($"crowd SIGHT [{what}] coming {p}: a frame of {w.Wall:F0} ms (main {w.Main:F0}, render {w.Render:F0}, without the waits for a core {w.Free:F0})"));
        }
        string Of(Func<(double Main, double Render, double Wall, double Free), double> of) { var l = worst.Select(of).OrderBy(x => x).ToList(); return F($"{l[l.Count / 2]:F2} ({l[^1]:F2})"); }
        GD.Print(F($"crowd SIGHT [{what}] {more} more players, the dearest frame of each coming, middle (most) in ms: main {Of(w => w.Main)}, render {Of(w => w.Render)}, passed {Of(w => w.Wall)}, without the waits for a core {Of(w => w.Free)}, load {Load()}"));
    }

    /// <summary>The time the main and the render thread have been ready but without a core, in ms.</summary>
    static double Queued()
    {
        double sum = 0;
        foreach (int tid in new[] { System.Environment.ProcessId, Clock.RenderTid })
            sum += long.Parse(File.ReadAllText($"/proc/self/task/{tid}/schedstat").Split(' ')[1], CultureInfo.InvariantCulture) / 1e6;
        return sum;
    }

    /// <summary>The time a thread has been on a core, in ms.</summary>
    static double OnCore(int tid)
    {
        string s = File.ReadAllText($"/proc/self/task/{tid}/schedstat");
        return long.Parse(s.AsSpan(0, s.IndexOf(' ')), CultureInfo.InvariantCulture) / 1e6;
    }
}
