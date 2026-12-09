using System;
using System.Collections.Generic;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Field check (res://tests/rt_shadow.tscn) for the ray traced sun shadow option. It opens field.tscn (args after `--`:
/// --field XBLOCK --spawn x,y,z --dir SHOTDIR --label NAME --rt on|off [--ref SHOTDIR/OFFNAME] [--shadow-level N]), waits for the load and a fixed
/// settle, and saves NAME.png. Run with --fixed-fps so two runs draw the same frames.
/// Off (the option off): no ray traced object may exist (RtSunShadow.Current null, no RtSunPass on the camera), and the
/// shot must equal one taken before the option existed; it then turns the sun's shadow map off and saves NAME_lit.png, the
/// frame with no sun shadow at all, which the on run divides by.
/// The check sets the option itself from --rt before the field loads (as MS2_RT_SHADOWS or [render] rt_shadows would), so
/// one scene row runs both: the off run, then the on run against its shots. --shadow-level N sets the shadow option (a fresh
/// option file's level does not let the player cast, which the on run looks for).
/// On:
/// - against the shadow map: at a grid of screen pixels whose drawn surface (the frame's depth, RtSunPass.Pick) is inside
///   the map's unfaded distance, the on shot and the off run's map shot are each divided by the off run's lit frame; a pixel
///   is shadowed below 0.8 and lit above 0.93 (between: a soft edge, not judged), and at least 90% of the pixels both runs
///   judge must agree;
/// - the traced visibility is 1 at every grid pixel past the shadow distance;
/// - the ground in the player's shadow is shaded in the on shot (the player stays in the shadow map);
/// - the pass agrees with itself: grid pixels cast into the field's colliders up to the drawn surface (colliders in front
///   of it, invisible walls and roofs, are passed through), each hit traced toward the sun again (RtSunPass.Probe, the same
///   structures) must match the pass's visibility for at least 90% (left out: the sky, drawn surfaces with no collider and
///   ones farther than 2000 from the player), with some in shadow and some lit.
/// It prints the load and per-frame GPU times. Quits with 0, 1 when a check fails, or 2 when the field does not load in time.
/// </summary>
public partial class RtShadowCheck : Node
{
    const int LoadFrames = 60 * 300, Settle = 30, LitFrames = 3, GridX = 40, GridY = 22;
    const float ShadedBelow = 0.8f, LitAbove = 0.93f, DarkLit = 0.06f;
    // drawn surfaces farther from the player are not judged: past the walkable ground the colliders stop following the
    // drawn scenery
    const float Near = 2000f;
    int frames, wait = -1, litWait = -1;
    bool checking, rtOn;
    string dir = "", label = "rt", refPath = "";
    Image shot;
    DirectionalLight3D sun;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "--dir") dir = args[i + 1];
            if (args[i] == "--label") label = args[i + 1];
            if (args[i] == "--rt") rtOn = args[i + 1] == "on";
            if (args[i] == "--ref") refPath = args[i + 1];
            if (args[i] == "--shadow-level") GameOptions.Current.GraphicOption.ShadowLevel = int.Parse(args[i + 1]);
        }
        Settings.RtShadows = rtOn;   // the field reads it as it loads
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
        if (litWait >= 0)
        {
            if (--litWait > 0) return;
            string litPath = System.IO.Path.Combine(dir, label + "_lit.png");
            GetViewport().GetTexture().GetImage().SavePng(litPath);
            GD.Print($"rt shadow check: lit (no sun shadow) shot {litPath}");
            GetTree().Quit(0);
            return;
        }
        if (wait < 0)
        {
            if (Field.LoadComplete && GetTree().CurrentScene is Field) wait = Settle;
            else if (frames > LoadFrames) { GD.Print("rt shadow check: FAIL the field did not load"); GetTree().Quit(2); }
            return;
        }
        if (--wait > 0) return;
        string path = System.IO.Path.Combine(dir, label + ".png");
        shot = GetViewport().GetTexture().GetImage();
        shot.SavePng(path);
        GD.Print($"rt shadow check: shot {path}");
        sun = FindSun(GetTree().CurrentScene);
        if (!rtOn)
        {
            int passes = 0;
            if (GetViewport().GetCamera3D()?.Compositor is { } comp)
                foreach (var e in comp.CompositorEffects)
                    if (e is RtSunPass) passes++;
            GD.Print($"rt shadow check: off: ray traced shadow {(RtSunShadow.Current != null ? "present" : "absent")}, {passes} traced passes on the camera");
            if (RtSunShadow.Current != null || passes != 0) { GD.Print("rt shadow check: FAIL the option is off but a ray traced object runs"); GetTree().Quit(1); return; }
            if (sun == null) { GD.Print("rt shadow check: FAIL no shadow casting sun"); GetTree().Quit(1); return; }
            sun.ShadowEnabled = false;
            litWait = LitFrames;
            return;
        }
        if (RtSunShadow.Current is not { } rt) { GD.Print("rt shadow check: FAIL the option is on but no ray traced shadow runs"); GetTree().Quit(1); return; }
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
        // view depth of each drawn grid pixel (the distance Godot's directional shadow fades over)
        var view = cam.GlobalTransform.AffineInverse();
        var depths = new float[pixels.Length];
        for (int i = 0; i < pixels.Length; i++) depths[i] = drawn[i] is { } d ? -(view * d).Z : float.PositiveInfinity;
        Vector2I? shadePixel = shade is { } sp && !cam.IsPositionBehind(sp) ? (Vector2I)cam.UnprojectPosition(sp).Round() : null;
        GD.Print($"rt shadow check: {samples.Count} of {pixels.Length} grid pixels sampled ({sky} sky, {far} farther than {Near} from the player, {bare} drawn surfaces with no collider; {through} colliders in front of the drawn surface passed), player {(player != null ? player.GlobalPosition.ToString() : "none")}, to sun {toSun}");
        int ns = samples.Count;
        var points = new Vector3[ns];
        for (int i = 0; i < ns; i++) points[i] = samples[i].Point;
        pass.Probe(points, null, null, hits => pass.ReadVisibility((vis, visSize) => Judge(rt, samples, hits, pixels, depths, shadePixel, vis, visSize)));
    }

    static float Lum(Color c) => 0.2126f * c.R + 0.7152f * c.G + 0.0722f * c.B;

    /// <summary>The shot's shading at pixel <paramref name="p"/> over the lit frame's: -1 where the lit frame is too dark to
    /// tell.</summary>
    static float Ratio(Image img, Image lit, Vector2I p)
    {
        float l = Lum(lit.GetPixelv(p));
        return l < DarkLit ? -1 : Lum(img.GetPixelv(p)) / l;
    }

    static int Class(float r) => r < 0 ? 0 : r < ShadedBelow ? 1 : r > LitAbove ? 2 : 0;

    /// <summary>The look against the shadow map: the on shot's and the off run's map shot's shading at the grid pixels inside
    /// the map's unfaded distance must agree; past the shadow distance the traced visibility must be 1; the player's shadow
    /// must shade the on shot.</summary>
    bool AgainstMap(RtSunShadow rt, Vector2I[] pixels, float[] depths, Vector2I? shadePixel, byte[] vis, Vector2I visSize)
    {
        bool ok = true;
        float far = Math.Min(rt.Far, GetViewport().GetCamera3D().Far), fadeStart = 0.8f * far;
        int beyond = 0, beyondLit = 0;
        for (int i = 0; i < pixels.Length; i++)
        {
            if (float.IsPositiveInfinity(depths[i]) || depths[i] <= far * 1.02f) continue;
            beyond++;
            if (vis[pixels[i].Y * visSize.X + pixels[i].X] == 255) beyondLit++;
        }
        GD.Print($"rt shadow check: past the shadow distance {far}: {beyondLit} of {beyond} grid pixels lit");
        if (beyondLit != beyond) { GD.Print("rt shadow check: FAIL a pixel past the shadow distance is traced"); ok = false; }
        if (refPath == "") { GD.Print("rt shadow check: FAIL no --ref map shot"); return false; }
        var map = Image.LoadFromFile(refPath + ".png");
        var lit = Image.LoadFromFile(refPath + "_lit.png");
        if (map == null || lit == null || map.GetSize() != shot.GetSize() || lit.GetSize() != shot.GetSize())
        {
            GD.Print($"rt shadow check: FAIL the map shots {refPath}(.png, _lit.png) are missing or another size");
            return false;
        }
        int judged = 0, agree = 0, mapShaded = 0, onShaded = 0, soft = 0;
        var wrong = new List<string>();
        for (int i = 0; i < pixels.Length; i++)
        {
            if (depths[i] >= fadeStart) continue;
            int cm = Class(Ratio(map, lit, pixels[i])), co = Class(Ratio(shot, lit, pixels[i]));
            if (cm == 0 || co == 0) { soft++; continue; }
            judged++;
            if (cm == 1) mapShaded++;
            if (co == 1) onShaded++;
            if (cm == co) agree++;
            else if (wrong.Count < 8) wrong.Add($"{pixels[i]} depth {depths[i]:F0} map {(cm == 1 ? "shaded" : "lit")} traced {(co == 1 ? "shaded" : "lit")}");
        }
        float share = judged > 0 ? agree / (float)judged : 0;
        GD.Print($"rt shadow check: against the shadow map: agree {agree}/{judged} ({share:P1}) inside {fadeStart}; map {mapShaded} shaded, traced {onShaded} shaded; {soft} soft or dark not judged");
        foreach (var w in wrong) GD.Print("rt shadow check:   differs " + w);
        if (judged < 50 || share < 0.9f) { GD.Print("rt shadow check: FAIL the traced shadow and the shadow map disagree"); ok = false; }
        if (mapShaded == 0 || onShaded == 0) { GD.Print("rt shadow check: FAIL no shaded pixel"); ok = false; }
        if (shadePixel is { } sp && sp.X >= 2 && sp.Y >= 2 && sp.X < shot.GetWidth() - 2 && sp.Y < shot.GetHeight() - 2)
        {
            float best = float.MaxValue;
            bool staticShade = false;
            for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                {
                    var q = sp + new Vector2I(dx, dy);
                    float r = Ratio(shot, lit, q);
                    if (r >= 0) best = Math.Min(best, r);
                    if (q.X < visSize.X && q.Y < visSize.Y && vis[q.Y * visSize.X + q.X] < 128) staticShade = true;
                }
            GD.Print($"rt shadow check: player shadow pixel {sp}: shading {best:F2}{(staticShade ? " (inside a static shadow)" : "")}");
            if (!(best < ShadedBelow)) { GD.Print("rt shadow check: FAIL the player casts no shadow"); ok = false; }
        }
        else GD.Print("rt shadow check: player shadow pixel off screen, not judged");
        return ok;
    }

    void Judge(RtSunShadow rt, List<Sample> samples, bool[] hits, Vector2I[] pixels, float[] depths, Vector2I? shadePixel, byte[] vis, Vector2I visSize)
    {
        var pass = rt.Pass;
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
        ok &= AgainstMap(rt, pixels, depths, shadePixel, vis, visSize);
        GD.Print($"rt shadow check: load: {pass.BlasCount} meshes, {pass.InstanceCount} instances, {pass.TriangleCount} triangles; prep {pass.PrepMs:F1} ms, build {pass.BuildCpuMs:F1} ms cpu {pass.BuildGpuMs:F2} ms gpu, device memory +{pass.VramMb:F1} MB");
        GD.Print($"rt shadow check: per frame gpu: visibility pass {(pass.PassFrames > 0 ? pass.PassGpuMs / pass.PassFrames : 0):F3} ms over {pass.PassFrames} frames");
        GD.Print(ok ? "rt shadow check: OK" : "rt shadow check: FAIL");
        GetTree().Quit(ok ? 0 : 1);
    }

    /// <summary>The field's sun: the first directional light under <paramref name="n"/> with a shadow map.</summary>
    static DirectionalLight3D FindSun(Node n)
    {
        if (n == null) return null;
        if (n is DirectionalLight3D l && l.ShadowEnabled) return l;
        int c = n.GetChildCount();
        for (int i = 0; i < c; i++)
            if (FindSun(n.GetChild(i)) is { } f) return f;
        return null;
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
