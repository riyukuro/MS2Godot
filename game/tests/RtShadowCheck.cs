using System;
using System.Collections.Generic;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Field check (res://tests/rt_shadow.tscn) for the ray traced sun shadow option. It opens field.tscn (args after `--`:
/// --field XBLOCK --spawn x,y,z --dir SHOTDIR --label NAME), waits for the load and a fixed settle, and saves NAME.png. Run with
/// --fixed-fps so two runs draw the same frames: with the option off the shot must equal one taken before the option existed.
/// With the option on (MS2_RT_SHADOWS=1) it also checks the traced visibility: a grid of screen pixels is cast into the
/// field's colliders up to the surface the frame draws there (its depth buffer, RtSunPass.Pick; colliders in front of it,
/// invisible walls and roofs, are passed through), each hit point is traced toward the sun again (RtSunPass.Probe, the same
/// structures) and must agree with the pass's visibility at that pixel (left out: the sky, drawn surfaces with no collider
/// and ones farther than 2000 from the player); at least 90% must agree, some must be in shadow and some lit, and the ground
/// in the player's shadow must be blocked (the player's capsule). It prints the load and per-frame GPU times.
/// Quits with 0, 1 when a traced check fails, or 2 when the field does not load in time.
/// </summary>
public partial class RtShadowCheck : Node
{
    const int LoadFrames = 60 * 300, Settle = 30, GridX = 40, GridY = 22;
    // drawn surfaces farther from the player are not judged: past the walkable ground the colliders stop following the
    // drawn scenery
    const float Near = 2000f;
    int frames, wait = -1;
    bool checking;
    string dir = "", label = "rt";

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "--dir") dir = args[i + 1];
            if (args[i] == "--label") label = args[i + 1];
        }
        DirAccess.MakeDirRecursiveAbsolute(dir);
        CallDeferred(MethodName.Move);
    }

    void Move()
    {
        var root = GetTree().Root;
        GetParent().RemoveChild(this);
        root.AddChild(this);
        GetTree().ChangeSceneToFile("res://field.tscn");
    }

    public override void _Process(double delta)
    {
        frames++;
        if (checking) return;
        if (wait < 0)
        {
            if (Field.LoadComplete && GetTree().CurrentScene is Field) wait = Settle;
            else if (frames > LoadFrames) { GD.Print("rt shadow check: FAIL the field did not load"); GetTree().Quit(2); }
            return;
        }
        if (--wait > 0) return;
        string path = System.IO.Path.Combine(dir, label + ".png");
        GetViewport().GetTexture().GetImage().SavePng(path);
        GD.Print($"rt shadow check: shot {path}");
        if (RtSunShadow.Current is not { } rt) { GetTree().Quit(0); return; }
        checking = true;
        Traced(rt);
    }

    sealed class Sample { public Vector2I Pixel; public Vector3 Point; }

    /// <summary>The traced checks: the drawn surface at each grid pixel, the grid samples, the player's shadow, then the GPU
    /// times.</summary>
    void Traced(RtSunShadow rt)
    {
        var size = GetViewport().GetVisibleRect().Size;
        var pixels = new Vector2I[GridX * GridY];
        for (int gy = 0; gy < GridY; gy++)
            for (int gx = 0; gx < GridX; gx++)
                pixels[gy * GridX + gx] = new Vector2I((int)((gx + 0.5f) * size.X / GridX), (int)((gy + 0.5f) * size.Y / GridY));
        rt.Pass.Pick(pixels, drawn => Cast(rt, pixels, drawn));
    }

    /// <summary>Casts each grid pixel's camera ray into the colliders, through any collider in front of the surface the frame
    /// draws there (an invisible wall or roof); the sample is the collider hit at the drawn surface. Pixels drawing the sky,
    /// a surface with no collider, or one farther than <see cref="Near"/> from the player are left out.</summary>
    void Cast(RtSunShadow rt, Vector2I[] pixels, Vector3?[] drawn)
    {
        if (drawn == null) { GD.Print("rt shadow check: FAIL no depth readback"); GetTree().Quit(1); return; }
        var pass = rt.Pass;
        var cam = GetViewport().GetCamera3D();
        var space = cam.GetWorld3D().DirectSpaceState;
        var samples = new List<Sample>();
        var player = FindPlayer(GetTree().CurrentScene);
        int sky = 0, far = 0, through = 0, bare = 0;
        for (int i = 0; i < pixels.Length; i++)
        {
            if (drawn[i] is not { } at) { sky++; continue; }
            if (player != null && at.DistanceTo(player.GlobalPosition) > Near) { far++; continue; }
            var px = (Vector2)pixels[i];
            var from = cam.ProjectRayOrigin(px);
            float atDist = from.DistanceTo(at), margin = Math.Max(4f, 0.01f * atDist);
            var query = PhysicsRayQueryParameters3D.Create(from, from + cam.ProjectRayNormal(px) * (atDist + 2 * margin));
            var skip = new Godot.Collections.Array<Rid>();
            Sample sample = null;
            for (int tries = 0; tries < 8 && sample == null; tries++)
            {
                query.Exclude = skip;
                var hit = space.IntersectRay(query);
                if (hit.Count == 0) break;
                var p = hit["position"].AsVector3();
                float dist = from.DistanceTo(p);
                if (dist < atDist - margin) { skip.Add(hit["rid"].AsRid()); through++; continue; }
                if (p.DistanceTo(at) > margin) break;
                var n = hit["normal"].AsVector3();
                sample = new Sample { Pixel = pixels[i], Point = p + n * Math.Max(2f, 0.003f * dist) };
            }
            if (sample != null) samples.Add(sample);
            else bare++;
        }
        // the ground in the player's shadow: from a point 80 up the body, along the light to the feet's height
        Vector3? shade = null;
        var toSun = rt.ToSun;
        if (player != null && toSun.Y > 0.05f)
        {
            var feet = player.GlobalPosition;
            shade = feet + Vector3.Up * 80f - toSun * (80f / toSun.Y) + Vector3.Up * 2f;
        }
        GD.Print($"rt shadow check: {samples.Count} of {pixels.Length} grid pixels sampled ({sky} sky, {far} farther than {Near} from the player, {bare} drawn surfaces with no collider; {through} colliders in front of the drawn surface passed), player {(player != null ? player.GlobalPosition.ToString() : "none")}, to sun {toSun}");
        int ns = samples.Count;
        var points = new Vector3[ns + 1];
        for (int i = 0; i < ns; i++) points[i] = samples[i].Point;
        points[ns] = shade ?? Vector3.Zero;
        pass.Probe(points, null, null, hits => pass.ReadVisibility((vis, visSize) => Judge(pass, samples, hits, shade.HasValue, vis, visSize)));
    }

    void Judge(RtSunPass pass, List<Sample> samples, bool[] hits, bool haveShade, byte[] vis, Vector2I visSize)
    {
        bool ok = true;
        if (hits == null || vis == null) { GD.Print("rt shadow check: FAIL no probe or visibility readback"); GetTree().Quit(1); return; }
        var visPath = System.IO.Path.Combine(dir, label + "_vis.png");
        Image.CreateFromData(visSize.X, visSize.Y, false, Image.Format.R8, vis).SavePng(visPath);
        GD.Print($"rt shadow check: visibility {visSize} saved {visPath}");
        int agree = 0, shadowed = 0, lit = 0, n = samples.Count;
        var wrong = new List<string>();
        for (int i = 0; i < n; i++)
        {
            var sm = samples[i];
            var p = sm.Pixel;
            bool visLit = vis[p.Y * visSize.X + p.X] > 127;
            if (hits[i]) shadowed++; else lit++;
            if (visLit != hits[i]) agree++;
            else if (wrong.Count < 8) wrong.Add($"{p} probe {(hits[i] ? "blocked" : "lit")} pass {(visLit ? "lit" : "blocked")}");
        }
        float share = n > 0 ? agree / (float)n : 0;
        GD.Print($"rt shadow check: probe vs pass agree {agree}/{n} ({share:P1}); probe {shadowed} blocked, {lit} lit");
        foreach (var w in wrong) GD.Print("rt shadow check:   differs " + w);
        if (n < 50 || share < 0.9f) { GD.Print("rt shadow check: FAIL the pass and the probe disagree"); ok = false; }
        if (shadowed == 0 || lit == 0) { GD.Print("rt shadow check: FAIL no shadowed or no lit sample"); ok = false; }
        if (haveShade)
        {
            bool blocked = hits[n];
            GD.Print($"rt shadow check: player shadow point {(blocked ? "blocked" : "lit")}");
            if (!blocked) { GD.Print("rt shadow check: FAIL the player's capsule casts no shadow"); ok = false; }
        }
        GD.Print($"rt shadow check: load: {pass.BlasCount} meshes, {pass.InstanceCount} instances, {pass.TriangleCount} triangles; prep {pass.PrepMs:F1} ms, build {pass.BuildCpuMs:F1} ms cpu {pass.BuildGpuMs:F2} ms gpu, device memory +{pass.VramMb:F1} MB");
        GD.Print($"rt shadow check: per frame gpu: visibility pass {(pass.PassFrames > 0 ? pass.PassGpuMs / pass.PassFrames : 0):F3} ms over {pass.PassFrames} frames, body structure {(pass.TlasFrames > 0 ? pass.TlasGpuMs / pass.TlasFrames : 0):F3} ms over {pass.TlasFrames} builds");
        GD.Print(ok ? "rt shadow check: OK" : "rt shadow check: FAIL");
        GetTree().Quit(ok ? 0 : 1);
    }

    static Node3D FindPlayer(Node n)
    {
        if (n == null) return null;
        if (n is Player p) return p;
        int c = n.GetChildCount();
        for (int i = 0; i < c; i++)
            if (FindPlayer(n.GetChild(i)) is { } f) return f;
        return null;
    }
}
