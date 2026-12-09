using System;
using System.Collections.Generic;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Field check (res://tests/sun_shadow_contrast.tscn) of how dark a standing player's sun shadow is on screen, against the
/// lit ground around it, with HDR (the bloom) on. It opens field.tscn (args after `--`: --field XBLOCK
/// --spawn x,y,z --dir SHOTDIR --label NAME [--view DIST [--pitch DEG]] [--want R] [--measure-only]), waits for the load,
/// the camera and a settle, pauses the tree (the idle pose holds) and draws frame pairs: the player's casters drawn as shadow
/// only with the rest of the player not drawn, then the player not drawn at all. The pair's per-pixel ratio on the screen's
/// values is the player's shadow over the same ground lit (the floor's pattern, static shadows and the body cancel out),
/// sampled on a ground grid every half unit around the feet. The shadow's on-screen ratio is the median over its core (the
/// cells at least 90% as deep as the 99th percentile). Two pairs: the post chain on (Ms2Bloom's bloom) and off (the scene only, the bloom's ConvertOnly), so a lift by the bloom shows as the difference.
/// The client's shadow on screen at its camera (ground distance 1100, 30 degrees from up, 1280x720, the bloom on) is
/// 0.42 of lit at Tria on the plaza floor tile, whose NIF material (diffuse 1.0, ambient 0.588) the client keeps because
/// the entity's MaterialColor is the 180/255 grey SetEntityTint skips (EntityTint), and 0.51 at Lith Harbor's spawn.
/// The bloom moves the ratio by under 0.04 in both (the scene-only pair shows it). The check wants the post-on ratio within
/// <see cref="Band"/> of --want (default 0.42).
/// Files: NAME_{post,scene}_{a,b}.png. Quits with 0, 1 when a check fails, or 2 when the field does not load.
/// </summary>
public partial class SunShadowContrastCheck : Node
{
    const int LoadFrames = 60 * 300, Settle = 90, Swap = 4;
    const float Step = 0.5f, Back = 60f, Ahead = 220f, Side = 120f, Band = 0.04f, MinDepth = 0.2f;
    int frames, wait = -1, phase;
    string dir = "", label = "contrast";
    float view = -1, want = 0.42f;
    float? pitch;
    bool measureOnly;
    Image shotA;
    Node3D player;
    Camera3D cam;
    DirectionalLight3D sun;
    Ms2Bloom bloom;
    bool convertOnly;
    float postRatio = float.NaN, sceneRatio = float.NaN;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        var args = OS.GetCmdlineUserArgs();
        var c = System.Globalization.CultureInfo.InvariantCulture;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--measure-only") measureOnly = true;
            if (i + 1 >= args.Length) continue;
            if (args[i] == "--dir") dir = args[i + 1];
            if (args[i] == "--label") label = args[i + 1];
            if (args[i] == "--view") view = float.Parse(args[i + 1], c);
            if (args[i] == "--pitch") pitch = float.Parse(args[i + 1], c);
            if (args[i] == "--want") want = float.Parse(args[i + 1], c);
        }
        GameOptions.Current.GraphicOption.ShadowLevel = 3;   // the sun and the player cast
        GameOptions.Current.GraphicOption.DisplayHdr = true;   // the bloom on, as the client's shots have it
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
        if (wait < 0)
        {
            if (Field.LoadComplete && GetTree().CurrentScene is Field f)
            {
                if (view > 0) f.SetCameraView(view, pitch, null);
                wait = Settle;
            }
            else if (frames > LoadFrames) { GD.Print("sun shadow contrast: FAIL the field did not load"); GetTree().Quit(2); }
            return;
        }
        if (--wait > 0) return;
        switch (phase)
        {
            case 0:
                player = FindPlayer(GetTree().CurrentScene);
                cam = GetViewport().GetCamera3D();
                sun = FindSun(GetTree().CurrentScene);
                bloom = FindBloom(cam);
                if (player == null || cam == null || sun == null || bloom == null) { GD.Print("sun shadow contrast: FAIL no player, camera, shadowed sun or bloom"); GetTree().Quit(1); return; }
                convertOnly = bloom.ConvertOnly;
                if (convertOnly) { GD.Print("sun shadow contrast: FAIL the bloom is off (the field has HDR off)"); GetTree().Quit(1); return; }
                GetTree().Paused = true;
                ShadowOnly(player);
                phase = 1; wait = Swap;
                return;
            case 1 or 4:
                shotA = GetViewport().GetTexture().GetImage();
                player.Visible = false;
                phase++; wait = Swap;
                return;
            case 2:
                postRatio = Measure(shotA, GetViewport().GetTexture().GetImage(), "post");
                bloom.ConvertOnly = true;   // the scene alone: the same frame without the bloom sum
                player.Visible = true;
                phase = 4; wait = Swap;
                return;
            case 5:
                sceneRatio = Measure(shotA, GetViewport().GetTexture().GetImage(), "scene");
                bloom.ConvertOnly = convertOnly;
                phase = 6;
                GetTree().Quit(Verdict() ? 0 : 1);
                return;
        }
    }

    /// <summary>The player's casting meshes drawn as shadow only, every other drawn part of it out of the camera's layers
    /// (a hidden parent would hide the shadow-only twins under it).</summary>
    static void ShadowOnly(Node n)
    {
        if (n is GeometryInstance3D g)
        {
            if (g.CastShadow != GeometryInstance3D.ShadowCastingSetting.Off) g.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
            else g.Layers = 0;
        }
        foreach (var c in n.GetChildren()) ShadowOnly(c);
    }

    static float Lum(Color c) => 0.2126f * c.R + 0.7152f * c.G + 0.0722f * c.B;

    static float Bilinear(Image img, Vector2 p)
    {
        int w = img.GetWidth(), h = img.GetHeight();
        float x = p.X - 0.5f, y = p.Y - 0.5f;
        int x0 = (int)Mathf.Floor(x), y0 = (int)Mathf.Floor(y);
        if (x0 < 0 || y0 < 0 || x0 + 1 >= w || y0 + 1 >= h) return float.NaN;
        float fx = x - x0, fy = y - y0;
        float a = Lum(img.GetPixel(x0, y0)), b = Lum(img.GetPixel(x0 + 1, y0)), c = Lum(img.GetPixel(x0, y0 + 1)), d = Lum(img.GetPixel(x0 + 1, y0 + 1));
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
    }

    /// <summary>The shadow's on-screen ratio to lit: the median of shadow / lit over the shadow's core.</summary>
    float Measure(Image a, Image b, string what)
    {
        string name = label + "_" + what;
        a.SavePng(System.IO.Path.Combine(dir, name + "_a.png"));
        b.SavePng(System.IO.Path.Combine(dir, name + "_b.png"));
        var feet = player.GlobalPosition;
        var space = cam.GetWorld3D().DirectSpaceState;
        var q = PhysicsRayQueryParameters3D.Create(feet + Vector3.Up * 30f, feet + Vector3.Down * 200f);
        if (player is CollisionObject3D co) q.Exclude = new Godot.Collections.Array<Rid> { co.GetRid() };
        var hit = space.IntersectRay(q);
        float groundY = hit.Count > 0 ? hit["position"].AsVector3().Y : feet.Y;
        var travel = -sun.GlobalTransform.Basis.Z;
        var along = new Vector3(travel.X, 0, travel.Z).Normalized();
        var across = along.Cross(Vector3.Up).Normalized();
        var scale = (Vector2)a.GetSize() / GetViewport().GetVisibleRect().Size;
        int nu = (int)((Back + Ahead) / Step) + 1, nv = (int)(2 * Side / Step) + 1;
        var ratios = new List<float>();
        var origin = new Vector3(feet.X, groundY + 0.5f, feet.Z);
        for (int iu = 0; iu < nu; iu++)
            for (int iv = 0; iv < nv; iv++)
            {
                var p = origin + along * (-Back + iu * Step) + across * (-Side + iv * Step);
                if (cam.IsPositionBehind(p)) continue;
                var px = cam.UnprojectPosition(p) * scale;
                float la = Bilinear(a, px), lb = Bilinear(b, px);
                if (float.IsNaN(la) || lb < 0.05f) continue;
                ratios.Add(Mathf.Clamp(la / lb, 0f, 1.5f));
            }
        if (ratios.Count == 0) { GD.Print($"sun shadow contrast: {what}: no ground cell on screen"); return float.NaN; }
        ratios.Sort();
        float deep = ratios[(int)(ratios.Count * 0.01f)];
        float cut = 1f - 0.9f * (1f - deep);
        var core = ratios.FindAll(r => r <= cut);
        float ratio = core[core.Count / 2];
        GD.Print($"sun shadow contrast: {what}: shadow/lit on screen {ratio:F3} over {core.Count} core cells (1st percentile {deep:F3}, {ratios.Count} cells), ground y {groundY:F1}");
        return ratio;
    }

    bool Verdict()
    {
        GD.Print($"sun shadow contrast: post on {postRatio:F3}, scene only {sceneRatio:F3}, want {want:F3} +- {Band:F2} with the post on");
        var fails = new List<string>();
        if (!measureOnly)
        {
            if (float.IsNaN(postRatio) || 1f - postRatio < MinDepth) fails.Add($"no shadow measured (ratio {postRatio:F3})");
            else if (Math.Abs(postRatio - want) > Band) fails.Add($"shadow/lit {postRatio:F3} not within {Band:F2} of {want:F3}");
        }
        GD.Print($"sun shadow contrast: {(measureOnly ? "measured, no verdict" : fails.Count == 0 ? "OK" : "FAIL " + string.Join("; ", fails))}");
        return fails.Count == 0;
    }

    static Ms2Bloom FindBloom(Camera3D c)
    {
        if (c?.Compositor == null) return null;
        foreach (var e in c.Compositor.CompositorEffects)
            if (e is Ms2Bloom b) return b;
        return null;
    }

    static DirectionalLight3D FindSun(Node n)
    {
        if (n == null) return null;
        if (n is DirectionalLight3D l && l.ShadowEnabled) return l;
        foreach (var c in n.GetChildren()) if (FindSun(c) is { } f) return f;
        return null;
    }

    static Node3D FindPlayer(Node n)
    {
        if (n == null) return null;
        if (n is Player p) return p;
        foreach (var c in n.GetChildren()) if (FindPlayer(c) is { } f) return f;
        return null;
    }
}
