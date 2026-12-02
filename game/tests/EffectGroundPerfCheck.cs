using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using Ms2.Formats.Model;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless bench (res://tests/effect_ground_perf.tscn, no game data; MS2_FX_GROUND_N roots, default 200): the cost of the
/// per-step onGround snap (EffectInstance.SetOnGround) with many live onGround roots, each on its own node walking a circle
/// over sloped triangle ground and stair boxes, then the same nodes standing still. Four phases of 300 frames after 30 to
/// settle: moving with the snap, moving without it (the start snap only, as before), still with it, still without it. Each
/// prints the median and mean frame ms, the effects' own _Process ms and bytes per frame (EffectInstance.Count) and the
/// main thread's bytes per frame. Quits with 0, or 1 when the snap allocates.
/// </summary>
public partial class EffectGroundPerfCheck : Node3D
{
    const int Settle = 30, Window = 300;
    readonly List<Node3D> hosts = new();
    readonly List<EffectInstance> fxs = new();
    readonly List<float> phaseOf = new();
    readonly List<double> frameMs = new(Window);
    readonly Stopwatch sw = new();
    readonly List<string> lines = new();
    int n, phase, frame;
    long bytes0;
    bool moving = true;
    float t;

    static StaticBody3D Slopes()
    {
        // a 48 x 48 grid of 20-unit cells, height a sum of two waves (up to 60), as triangles: 4608 faces
        const int G = 48; const float Cell = 20;
        float H(int i, int j) => 30 * Mathf.Sin(i * 0.31f) + 30 * Mathf.Cos(j * 0.23f);
        var faces = new Vector3[G * G * 6];
        int k = 0;
        for (int i = 0; i < G; i++)
            for (int j = 0; j < G; j++)
            {
                Vector3 P(int a, int b) => new((a - G / 2) * Cell, H(a, b), (b - G / 2) * Cell);
                Vector3 a00 = P(i, j), a10 = P(i + 1, j), a01 = P(i, j + 1), a11 = P(i + 1, j + 1);
                faces[k++] = a00; faces[k++] = a11; faces[k++] = a10;
                faces[k++] = a00; faces[k++] = a01; faces[k++] = a11;
            }
        var shape = new ConcavePolygonShape3D { BackfaceCollision = true };
        shape.SetFaces(faces);
        var body = new StaticBody3D { CollisionLayer = 1, CollisionMask = 0 };
        body.AddChild(new CollisionShape3D { Shape = shape });
        return body;
    }

    public override void _Ready()
    {
        n = int.TryParse(System.Environment.GetEnvironmentVariable("MS2_FX_GROUND_N"), out int v) && v > 0 ? v : 200;
        AddChild(Slopes());
        for (int s = 0; s < 8; s++)   // stairs: 8 steps of 15 up along x, one a group 8 entity
            AddChild(EffectGroundCheck.Box(new Vector3(-150 + s * 30, 60 + s * 15, 300), new Vector3(30, 30, 120), s == 4 ? 8 : 0));
        var scene = EffectGroundCheck.Scene();
        var mb = new ModelBuilder(null, null);
        var rng = new RandomNumberGenerator { Seed = 7 };
        for (int i = 0; i < n; i++)
        {
            var host = new Node3D { Position = new Vector3(rng.RandfRange(-400, 400), 200, rng.RandfRange(-400, 400)) };
            AddChild(host);
            var fx = new EffectInstance(scene, mb, 1e7f, i);
            fx.FileSpace = Transform3D.Identity;
            fx.PlaceOnGround(Transform3D.Identity, host);
            host.AddChild(fx);
            hosts.Add(host); fxs.Add(fx); phaseOf.Add(rng.Randf() * Mathf.Tau);
        }
        AddChild(new EffectGroundPerfProbe { Bench = this, ProcessPriority = 2000 });
    }

    public override void _Process(double delta)
    {
        if (!moving) return;
        t += 1f / 60;
        for (int i = 0; i < hosts.Count; i++)
        {
            var p = hosts[i].Position;
            float a = t + phaseOf[i];
            hosts[i].Position = new Vector3(p.X + 2 * Mathf.Cos(a), 200, p.Z + 2 * Mathf.Sin(a));
        }
    }

    static readonly string[] Names = { "moving, snap on each step", "moving, start snap only", "still, snap on each step", "still, start snap only" };

    public void Frame()
    {
        frame++;
        if (frame == Settle)
        {
            frameMs.Clear(); sw.Restart();
            EffectInstance.CountTicks = EffectInstance.CountBytes = EffectInstance.CountInstances = 0; EffectInstance.Count = true;
            bytes0 = System.GC.GetAllocatedBytesForCurrentThread();
            return;
        }
        if (frame < Settle) return;
        frameMs.Add(sw.Elapsed.TotalMilliseconds); sw.Restart();
        if (frameMs.Count < Window) return;
        long bytes = System.GC.GetAllocatedBytesForCurrentThread() - bytes0;
        EffectInstance.Count = false;
        var sorted = new List<double>(frameMs); sorted.Sort();
        double mean = 0; foreach (var m in frameMs) mean += m; mean /= frameMs.Count;
        lines.Add($"{Names[phase]}: frame {sorted[sorted.Count / 2]:0.000} ms median ({mean:0.000} mean), effects _Process "
            + $"{EffectInstance.CountTicks * 1000.0 / Stopwatch.Frequency / Window:0.000} ms/frame {EffectInstance.CountBytes / Window} B/frame, "
            + $"main thread {bytes / Window} B/frame");
        if (phase == 0 || phase == 2) snapBytes += EffectInstance.CountBytes;
        phase++;
        if (phase == Names.Length)
        {
            GD.Print($"fx ground perf: {n} onGround roots");
            foreach (var l in lines) GD.Print("fx ground perf:   " + l);
            GD.Print(snapBytes == 0 ? "fx ground perf: PASS (the snap allocates nothing managed)" : $"fx ground perf: FAIL (the snap steps allocated {snapBytes} B)");
            GetTree().Quit(snapBytes == 0 ? 0 : 1);
            return;
        }
        bool on = phase == 0 || phase == 2;
        moving = phase < 2;
        foreach (var fx in fxs) if (on) fx.SetOnGround(true, Transform3D.Identity); else fx.SetOnGround(false, Transform3D.Identity);
        frame = 0;
    }
    long snapBytes;
}

/// <summary>Times the bench's frames after every effect's step (priority 2000).</summary>
public partial class EffectGroundPerfProbe : Node
{
    public EffectGroundPerfCheck Bench;
    public override void _Process(double delta) => Bench.Frame();
}
