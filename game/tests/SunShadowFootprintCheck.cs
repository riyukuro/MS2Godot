using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Field check (res://tests/sun_shadow_footprint.tscn) of a standing player's sun shadow on flat ground, in world units,
/// against the client's. It opens field.tscn (args after `--`: --field XBLOCK --spawn x,y,z --dir SHOTDIR --label NAME
/// [--view DIST [--pitch DEG]] [--hold FRAMES] [--shadow-level N] [--blur B] [--shot PNG [--keep-hdr]] [--measure-only]; the shadow option
/// is set to N, default 3, so the sun and the player cast, and HDR is off, since its glow widens every edge on screen by
/// about 2 units at distance 400 which the reference has too; --blur B sets the sun's ShadowBlur to B once the field
/// is in (the hold and the second pair draw with it), for a sweep or a perf pair; --shot saves the settled frame with the player drawn, for a side by side with the
/// client (--pitch sets the camera angle to the client's), and --keep-hdr leaves the option file's HDR for it, which makes the measured rise wider), waits for the load, the camera distance and a fixed settle (plus
/// --hold frames, for a GPU profile), holds the idle at its start and pauses the tree and draws two frame pairs: the player's casters
/// drawn as shadow only with the rest of the player not drawn, then the player not drawn at all. The pair's ratio is the
/// player's shadow alone (static shadows, the floor's pattern and the body cancel out), sampled on a ground grid every half
/// unit around the feet, along the sun's ground direction (the shadow's length) and across it (its width). The first pair
/// uses a sharp reference map (an 8192 atlas, no blur): its edges measure what the grid, the screen pixels and the
/// silhouette's slant add to any edge. The second pair is the field's own sun. Files: NAME_{ref,sun}_{a,b,map}.png.
/// The client's shadow (HandleCameraFollowDirectionalLight @0x141509e60, ms2shadowclickgenerator.cpp:597-674; the light
/// flat's NiPCFShadowTechnique 2048 map over a 4000 box; the PCFShadowMap fragment's 4x4 taps weighted (1-frac, 1, 1, frac)
/// per axis) has a 1.953 unit texel and a 3 texel box filter. A straight edge square to a profile rises from 10% to 90% over
/// 0.8 * 3 * 1.953 = 4.69 units of it, but the body's outline crosses most profiles at a slant, so the median is higher. The
/// expected rise is therefore measured: the reference map is blurred with the client's box (<see cref="ClientBlur"/>) and its
/// edges are read by the same rule as the field's own. A rise is the median 10-90% rise of the step edges whose shadow side
/// holds 90% or more for 6 units. It checks:
/// - the field's rise across the sun is within 90% to 110% of the client's, and along it within 85% to 115% (the along edges
///   are fewer);
/// - Field.SunShadowTexel, the map texel the blur is sized from, gives Godot's fit: 1.749 units at fov 40, 16:9, near 10,
///   far 4000 on a 4096 atlas, and a wider fov a larger texel;
/// - the shape is the body's, not a widened pill: the width of the half-depth region across the sun over its length along
///   it is at most 0.72;
/// - the umbra is there: the 99.5th percentile depth is at least 0.15.
/// Quits with 0, 1 when a check fails, or 2 when the field does not load.
/// </summary>
public partial class SunShadowFootprintCheck : Node
{
    const int LoadFrames = 60 * 300, Settle = 90, Swap = 4, RefAtlas = 8192;
    const float Step = 0.5f, Back = 60f, Ahead = 220f, Side = 120f;
    const float ClientHalf = 1.5f * 4000f / 2048f, AcrossBand = 0.10f, AlongBand = 0.15f, MaxWidthOverLength = 0.72f, MinUmbra = 0.15f, PlateauRun = 6f;
    int frames, wait = -1, phase, hold, shadowLevel = 3;
    string dir = "", label = "footprint";
    float view = -1, sunBlur, blurOverride = -1;
    float? pitch;
    int atlas;
    bool measureOnly, keepHdr, posed;
    string texelFail;
    string shot;
    Image shotA;
    Node3D player;
    Camera3D cam;
    DirectionalLight3D sun;
    Footprint reference, client;

    record struct Footprint(float Umbra, float Length, float Width, float Across, int AcrossCount, float Along, int AlongCount);

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        float texel = Field.SunShadowTexel(40f, 16f / 9f, 10f, 4000f, 4096), wider = Field.SunShadowTexel(60f, 16f / 9f, 10f, 4000f, 4096);
        GD.Print($"sun shadow footprint: texel self-test {texel:F4} at fov 40 16:9 (want 1.749), {wider:F4} at fov 60");
        if (Math.Abs(texel - 1.749f) > 0.002f || !(wider > texel)) texelFail = $"SunShadowTexel {texel:F4} / {wider:F4} not Godot's fit";
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--measure-only") measureOnly = true;
            if (i + 1 >= args.Length) continue;
            if (args[i] == "--dir") dir = args[i + 1];
            if (args[i] == "--label") label = args[i + 1];
            if (args[i] == "--view") view = float.Parse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture);
            if (args[i] == "--pitch") pitch = float.Parse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture);
            if (args[i] == "--hold") hold = int.Parse(args[i + 1]);
            if (args[i] == "--shadow-level") shadowLevel = int.Parse(args[i + 1]);
            if (args[i] == "--shot") shot = args[i + 1];
            if (args[i] == "--keep-hdr") keepHdr = true;
            if (args[i] == "--blur") blurOverride = float.Parse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture);
        }
        GameOptions.Current.GraphicOption.ShadowLevel = shadowLevel;
        if (!keepHdr) GameOptions.Current.GraphicOption.DisplayHdr = false;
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
                if (blurOverride >= 0 && FindSun(f) is { } lit) lit.ShadowBlur = blurOverride;
                wait = Settle + Math.Max(hold, 0);
            }
            else if (frames > LoadFrames) { GD.Print("sun shadow footprint: FAIL the field did not load"); GetTree().Quit(2); }
            return;
        }
        if (--wait > 0) return;
        switch (phase)
        {
            case 0:
                player = FindPlayer(GetTree().CurrentScene);
                cam = GetViewport().GetCamera3D();
                sun = FindSun(GetTree().CurrentScene);
                if (player == null || cam == null || sun == null) { GD.Print("sun shadow footprint: FAIL no player, camera or shadowed sun"); GetTree().Quit(1); return; }
                if (!posed && player is Player pl && pl.Anim != null)
                {
                    // the idle sways: hold it at a fixed time so every run measures the same pose (the skeleton
                    // applies it on the next frames, before the tree pauses)
                    pl.Anim.Pause();
                    pl.Anim.Seek(0, true);
                    posed = true; wait = Swap;
                    return;
                }
                GD.Print($"sun shadow footprint: sun blur {sun.ShadowBlur:F3}, max distance {sun.DirectionalShadowMaxDistance}, camera fov {cam.Fov} near {cam.Near}");
                if (shot != null) GetViewport().GetTexture().GetImage().SavePng(shot);
                GetTree().Paused = true;
                ShadowOnly(player);
                sunBlur = blurOverride >= 0 ? blurOverride : sun.ShadowBlur;
                atlas = (int)ProjectSettings.GetSetting("rendering/lights_and_shadows/directional_shadow/size", 4096);
                if (GetTree().CurrentScene is Field { SunBoxOn: true }) atlas = Ms2.Formats.World.SunShadowBox.Atlas;
                RenderingServer.DirectionalShadowAtlasSetSize(RefAtlas, true);
                sun.ShadowBlur = 0;
                phase = 1; wait = Swap;
                return;
            case 1 or 3:
                shotA = GetViewport().GetTexture().GetImage();
                player.Visible = false;
                phase++; wait = Swap;
                return;
            case 2:
                reference = Measure(shotA, GetViewport().GetTexture().GetImage(), "ref");
                client = Read(ClientBlur(grid), "client", 0f);
                RenderingServer.DirectionalShadowAtlasSetSize(atlas, true);
                sun.ShadowBlur = sunBlur;
                player.Visible = true;
                phase = 3; wait = Swap;
                return;
            case 4:
                var own = Measure(shotA, GetViewport().GetTexture().GetImage(), "sun");
                phase = 5;
                GetTree().Quit(Verdict(own) ? 0 : 1);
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

    static float Bilinear(Image img, Vector2 p, Func<Color, float> f)
    {
        int w = img.GetWidth(), h = img.GetHeight();
        float x = p.X - 0.5f, y = p.Y - 0.5f;
        int x0 = (int)Mathf.Floor(x), y0 = (int)Mathf.Floor(y);
        if (x0 < 0 || y0 < 0 || x0 + 1 >= w || y0 + 1 >= h) return float.NaN;
        float fx = x - x0, fy = y - y0;
        float a = f(img.GetPixel(x0, y0)), b = f(img.GetPixel(x0 + 1, y0)), c = f(img.GetPixel(x0, y0 + 1)), d = f(img.GetPixel(x0 + 1, y0 + 1));
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
    }

    Footprint Measure(Image a, Image b, string what)
    {
        string name = label + "_" + what;
        a.SavePng(System.IO.Path.Combine(dir, name + "_a.png"));
        b.SavePng(System.IO.Path.Combine(dir, name + "_b.png"));
        var feet = player.GlobalPosition;
        // the ground under the feet
        var space = cam.GetWorld3D().DirectSpaceState;
        var q = PhysicsRayQueryParameters3D.Create(feet + Vector3.Up * 30f, feet + Vector3.Down * 200f);
        if (player is CollisionObject3D co) q.Exclude = new Godot.Collections.Array<Rid> { co.GetRid() };
        var hit = space.IntersectRay(q);
        float groundY = hit.Count > 0 ? hit["position"].AsVector3().Y : feet.Y;
        // the light's travel direction is the sun node's -Z; its ground part is where the shadow reaches
        var travel = -sun.GlobalTransform.Basis.Z;
        var along = new Vector3(travel.X, 0, travel.Z).Normalized();
        var across = along.Cross(Vector3.Up).Normalized();
        var scale = (Vector2)a.GetSize() / GetViewport().GetVisibleRect().Size;
        int nu = (int)((Back + Ahead) / Step) + 1, nv = (int)(2 * Side / Step) + 1;
        var s = new float[nu, nv];
        var origin = new Vector3(feet.X, groundY + 0.5f, feet.Z);
        for (int iu = 0; iu < nu; iu++)
            for (int iv = 0; iv < nv; iv++)
            {
                var p = origin + along * (-Back + iu * Step) + across * (-Side + iv * Step);
                if (cam.IsPositionBehind(p)) { s[iu, iv] = float.NaN; continue; }
                var px = cam.UnprojectPosition(p) * scale;
                float la = Bilinear(a, px, Lum), lb = Bilinear(b, px, Lum);
                s[iu, iv] = float.IsNaN(la) || lb < 0.02f ? float.NaN : Mathf.Clamp(1f - la / lb, 0f, 1f);
            }
        grid = s;
        return Read(s, what, groundY);
    }

    float[,] grid;

    /// <summary>The map blurred with the client's box: a square of <see cref="ClientHalf"/> in the light's plane, rolled by 45
    /// degrees, which lies on the ground longer by 1 / |sun.y| along the sun.</summary>
    float[,] ClientBlur(float[,] s)
    {
        const int Taps = 8;
        int nu = s.GetLength(0), nv = s.GetLength(1);
        float sunY = Math.Max(Math.Abs((-sun.GlobalTransform.Basis.Z).Y), 0.1f);
        var sum = new float[nu, nv];
        for (int t = 0; t < Taps * Taps; t++)
        {
            float x = ((t % Taps + 0.5f) / Taps * 2f - 1f) * ClientHalf, y = ((t / Taps + 0.5f) / Taps * 2f - 1f) * ClientHalf;
            float du = (x + y) * Mathf.Sqrt(0.5f) / sunY / Step, dv = (x - y) * Mathf.Sqrt(0.5f) / Step;
            int u0 = Mathf.FloorToInt(du), v0 = Mathf.FloorToInt(dv);
            float fu = du - u0, fv = dv - v0;
            float At(int u, int v) => u < 0 || v < 0 || u >= nu || v >= nv || float.IsNaN(s[u, v]) ? 0f : s[u, v];
            for (int u = 0; u < nu; u++)
                for (int v = 0; v < nv; v++)
                    sum[u, v] += Mathf.Lerp(Mathf.Lerp(At(u + u0, v + v0), At(u + u0, v + v0 + 1), fv),
                        Mathf.Lerp(At(u + u0 + 1, v + v0), At(u + u0 + 1, v + v0 + 1), fv), fu) / (Taps * Taps);
        }
        for (int u = 0; u < nu; u++) for (int v = 0; v < nv; v++) if (float.IsNaN(s[u, v])) sum[u, v] = float.NaN;
        return sum;
    }

    Footprint Read(float[,] s, string what, float groundY)
    {
        int nu = s.GetLength(0), nv = s.GetLength(1);
        string name = label + "_" + what;
        var travel = -sun.GlobalTransform.Basis.Z;
        var all = new List<float>();
        foreach (var v in s) if (!float.IsNaN(v)) all.Add(v);
        all.Sort();
        float umbra = all.Count > 0 ? all[(int)(all.Count * 0.995f)] : 0f;
        // half depth region and its extents (2nd to 98th percentile of the cells, so a stray cell does not set them)
        var us = new List<float>(); var vs = new List<float>();
        for (int iu = 0; iu < nu; iu++)
            for (int iv = 0; iv < nv; iv++)
                if (s[iu, iv] >= 0.5f * umbra) { us.Add(-Back + iu * Step); vs.Add(-Side + iv * Step); }
        us.Sort(); vs.Sort();
        float P(List<float> l, float f) => l.Count == 0 ? 0 : l[Math.Clamp((int)(l.Count * f), 0, l.Count - 1)];
        float length = P(us, 0.98f) - P(us, 0.02f) + Step, width = P(vs, 0.98f) - P(vs, 0.02f) + Step;
        float area = us.Count * Step * Step;
        // the 10-90% rise of each step edge, across the sun (profiles at fixed u) and along it (fixed v)
        var rampAcross = Ramps(s, nu, nv, true, umbra);
        var rampAlong = Ramps(s, nu, nv, false, umbra);
        float medAcross = Median(rampAcross), medAlong = Median(rampAlong);
        GD.Print($"sun shadow footprint: {what}: ground y {groundY:F1}, sun travel {travel}, umbra depth {umbra:F3}");
        GD.Print($"sun shadow footprint: {what}: half-depth region length {length:F1} along the sun, width {width:F1} across, width/length {width / Math.Max(length, 1e-3f):F3}, area {area:F0}");
        GD.Print($"sun shadow footprint: {what}: 10-90% edge across the sun median {medAcross:F2} over {rampAcross.Count} edges, along the sun median {medAlong:F2} over {rampAlong.Count} edges");
        SaveMap(s, nu, nv, umbra, name);
        return new Footprint(umbra, length, width, medAcross, rampAcross.Count, medAlong, rampAlong.Count);
    }

    /// <summary>The field sun's edges against those of the reference map under the client's filter.</summary>
    bool Verdict(Footprint own)
    {
        GD.Print($"sun shadow footprint: edge rise across {own.Across:F2} (client {client.Across:F2}), along {own.Along:F2} (client {client.Along:F2})");
        var fails = new List<string>();
        if (texelFail != null) fails.Add(texelFail);
        if (!measureOnly)
        {
            if (own.Umbra < MinUmbra) fails.Add($"umbra depth {own.Umbra:F3} < {MinUmbra}");
            if (own.AcrossCount < 4 || reference.AcrossCount < 4) fails.Add($"only {own.AcrossCount}/{reference.AcrossCount} step edges across the sun");
            else if (Math.Abs(own.Across / client.Across - 1f) > AcrossBand) fails.Add($"rise across the sun {own.Across:F2} not within {AcrossBand:P0} of {client.Across:F2}");
            if (own.AlongCount < 4 || reference.AlongCount < 4) fails.Add($"only {own.AlongCount}/{reference.AlongCount} step edges along the sun");
            else if (Math.Abs(own.Along / client.Along - 1f) > AlongBand) fails.Add($"rise along the sun {own.Along:F2} not within {AlongBand:P0} of {client.Along:F2}");
            float ratio = own.Width / Math.Max(own.Length, 1e-3f);
            if (ratio > MaxWidthOverLength) fails.Add($"width/length {ratio:F3} > {MaxWidthOverLength}");
        }
        GD.Print($"sun shadow footprint: {(measureOnly ? "measured, no verdict" : fails.Count == 0 ? "OK" : "FAIL " + string.Join("; ", fails))}");
        return fails.Count == 0;
    }

    /// <summary>The 10% to 90% rise of each step edge on the grid's profiles (across: rows of fixed u, else columns of fixed
    /// v), from either end; an edge counts only when the shadow side holds 90% or more for <see cref="PlateauRun"/>.</summary>
    static List<float> Ramps(float[,] s, int nu, int nv, bool across, float umbra)
    {
        var res = new List<float>();
        int lines = across ? nu : nv, n = across ? nv : nu;
        float lo = 0.1f * umbra, hi = 0.9f * umbra;
        int run = (int)(PlateauRun / Step);
        for (int l = 0; l < lines; l++)
        {
            float At(int i) => across ? s[l, i] : s[i, l];
            for (int dirn = 0; dirn < 2; dirn++)
            {
                int a = -1, b = -1;
                for (int k = 0; k < n; k++)
                {
                    int i = dirn == 0 ? k : n - 1 - k;
                    float v = At(i);
                    if (float.IsNaN(v)) { a = -1; continue; }
                    if (a < 0) { if (v >= lo) a = k; continue; }
                    if (v < lo) { a = -1; continue; }
                    if (v >= hi) { b = k; break; }
                }
                if (a < 0 || b < 0) continue;
                bool plateau = true;
                for (int k = b; k < b + run && plateau; k++)
                {
                    int i = dirn == 0 ? k : n - 1 - k;
                    if (i < 0 || i >= n || float.IsNaN(At(i)) || At(i) < hi) plateau = false;
                }
                if (!plateau || a == 0) continue;
                // sub-cell: interpolate the 10% and 90% crossings
                float Cross(int k, float t)
                {
                    int i0 = dirn == 0 ? k - 1 : n - k, i1 = dirn == 0 ? k : n - 1 - k;
                    float v0 = At(i0), v1 = At(i1);
                    return k - 1 + Mathf.Clamp((t - v0) / Math.Max(v1 - v0, 1e-5f), 0f, 1f);
                }
                res.Add((Cross(b, hi) - Cross(a, lo)) * Step);
            }
        }
        return res;
    }

    static float Median(List<float> l)
    {
        if (l.Count == 0) return float.NaN;
        var o = l.OrderBy(x => x).ToList();
        return o[o.Count / 2];
    }

    void SaveMap(float[,] s, int nu, int nv, float umbra, string name)
    {
        var img = Image.CreateEmpty(nv, nu, false, Image.Format.Rgb8);
        for (int iu = 0; iu < nu; iu++)
            for (int iv = 0; iv < nv; iv++)
            {
                float v = s[iu, iv];
                img.SetPixel(iv, iu, float.IsNaN(v) ? new Color(1, 0, 1) : new Color(1, 1, 1) * (1f - Mathf.Clamp(v / Math.Max(umbra, 1e-3f), 0, 1)));
            }
        img.SavePng(System.IO.Path.Combine(dir, name + "_map.png"));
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
