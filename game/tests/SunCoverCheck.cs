using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.World;
using N = System.Numerics;

namespace Ms2Godot.Tests;

/// <summary>
/// Field check (res://tests/sun_cover.tscn): every piece of the field a view shows lies inside the area the sun's shadow map covers
/// (<see cref="SunShadowBox"/>, <see cref="SeenGround"/>). It draws nothing. It opens field.tscn (args after `--`: --field XBLOCK
/// --spawn x,y,z), takes places to stand on (the spawn, the highest ones, and others spread over the field, --places n), and for each looks
/// in 8 directions from the nearest, the middle and the farthest zoom, the farthest of the widest zoom range and with the widest
/// lens option, at 16:9 and 21:9. Rays through the picture against the field's collision give points that are seen; they come from
/// another source than the grid the rule reads. Prints per zoom how many points lie outside of the original's square and of the
/// area the rule takes, how often that is larger than the square, how far the seen ground reaches, and the time the rule needs.
/// --cubes N places N x N cubes first, as a home's owner builds. Quits with 0, 1 when a seen point is outside, 2 when the field does not load.
/// </summary>
public partial class SunCoverCheck : Node
{
    const int LoadFrames = 60 * 300, RaysX = 32, RaysY = 18;
    int frames, places = 16, cubes;
    string label = "";

    static T Get<T>(Field f, string name) => (T)typeof(Field).GetField(name, System.Reflection.BindingFlags.NonPublic
        | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static).GetValue(f);
    static N.Vector3 V(Vector3 v) => new(v.X, v.Y, v.Z);
    static Vector3 V(N.Vector3 v) => new(v.X, v.Y, v.Z);

    public override void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == "--places") places = args[i + 1].ToInt();
            else if (args[i] == "--cubes") cubes = args[i + 1].ToInt();
            else if (args[i] == "--field") label = args[i + 1];
        GameOptions.Current.GraphicOption.ShadowLevel = 3;
        CallDeferred(MethodName.Move);
    }

    void Move()
    {
        var root = GetTree().Root;
        GetParent().RemoveChild(this);
        root.AddChild(this);
        GetTree().ChangeSceneToFile("res://field.tscn");
    }

    public override void _PhysicsProcess(double delta)
    {
        if (frames < 0) return;
        if (GetTree().CurrentScene is not Field f || !Field.LoadComplete || f.CameraTarget == null)
        {
            if (++frames > LoadFrames) { GD.Print("sun cover: FAIL the field did not load"); frames = -1; GetTree().Quit(2); }
            return;
        }
        if (cubes > 0) { PlaceCubes(f); cubes = 0; settle = 5; }
        if (settle-- > 0) return;   // the cubes' bodies come into the space
        frames = -1;
        GetTree().Quit(Run(f) ? 0 : 1);
    }

    int settle;

    /// <summary>A home's owner built: a plateau of cubes over a square of so many cells, a step higher every three cells, from the
    /// target on. Each must be in the grid as soon as it is placed.</summary>
    void PlaceCubes(Field f)
    {
        var seen = Get<SeenGround>(f, "seenGround");
        var cells = Get<Player>(f, "player").Cubes.Cells;
        var t = f.CameraTarget.Value;
        var c = Ms2.Ui.CubeCell.Of(new(t.X, -t.Z, t.Y));
        int before = seen.Count, changes = seen.Changes;
        var load = new List<Ms2.Net.Packets.ResponseCubePlace>();
        for (int x = 0; x < cubes; x++)
            for (int y = 0; y < cubes; y++)
                load.Add(new(0, 0, 0, Ms2.Ui.CubeCell.Key(c.X - x, c.Y - y, c.Z + (x + y) / 3), Item: new Ms2.Net.Packets.CubeItemInfo { ItemId = (x + y) % 2 == 0 ? 50100101 : 50200701, Count = 1 }));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        int added = cells.Load(new Ms2.Net.Packets.LoadCubes(0, load.ToArray()), _ => true);
        GD.Print($"sun cover: {label} {added} cubes placed ({f.PlacedCubes?.Count} drawn) in {watch.Elapsed.TotalMilliseconds:F0} ms, cells {before} to {seen.Count}, changes {seen.Changes - changes}");
    }

    sealed class Sum { public int Views, Larger, Fitted, Wide, OutSmall, Rays, OutOld, Out, Deep, Atlas; public readonly int[] Of = new int[2], Took = new int[2], Must = new int[2]; public readonly double[] Texels = new double[2]; public float Need, Seen, Far, SeenFar; public string Worst = ""; }

    bool Run(Field f)
    {
        var sun = Get<DirectionalLight3D>(f, "sunLight");
        var seen = Get<SeenGround>(f, "seenGround");
        var cam = Get<FieldCamera>(f, "cam");
        var camera = GetViewport().GetCamera3D();
        if (sun == null || !sun.ShadowEnabled) { GD.Print($"sun cover: {label} has no sun shadow"); return true; }
        var space = camera.GetWorld3D().DirectSpaceState;
        N.Vector3 lx = V(sun.GlobalBasis.X.Normalized()), ly = V(sun.GlobalBasis.Y.Normalized());
        var cast = RayQuery.CastRay(Movement.MoveConfig.DownRayGroups);
        var spots = Spots(f, space, cast);
        float farthest = cam.Distance + TargetCameraZoom.DefaultExtraDistance;
        var zooms = new (string Name, float Distance, float Wide, float Fov)[]
        {
            ("near", TargetCameraZoom.Nearest, 1f, camera.Fov), ("middle", (TargetCameraZoom.Nearest + farthest) / 2, 1f, camera.Fov),
            ("far", farthest, 1f, camera.Fov), ("lens", farthest, 1f, Ms2.Formats.Options.CameraOptions.ApplyExtraFov(camera.Fov, 100)),
            ("widest", cam.Distance * 2.5f + TargetCameraZoom.DefaultExtraDistance, 2.5f, camera.Fov),
        };
        var place = new TargetCameraZoom { Setting = cam };
        place.Reset();
        int strange = 0, all = 0;
        double micros = 0; int calls = 0;
        GD.Print($"sun cover: {label} cells {seen.Count} places {spots.Count} fov {camera.Fov} distance {cam.Distance} vangle {cam.VAngleDeg} light {sun.GlobalBasis.Z}");
        seen.See(new ViewPyramid(default, N.Vector3.UnitX, N.Vector3.UnitY, -N.Vector3.UnitZ, 1, 1, 1), lx, ly);
        bool ok = true;
        foreach (var z in zooms)
            foreach (float aspect in new[] { 16f / 9f, 21f / 9f })
            {
                var s = new Sum();
                foreach (var spot in spots)
                    for (int turn = 0; turn < 8; turn++)
                    {
                        place.ZoomOutScale = z.Wide;
                        place.Place(V(spot), z.Distance, turn * MathF.PI / 4 + 0.2f, out var eye, out var look, out _);
                        var view = ViewPyramid.LookAt(eye, look, z.Fov, aspect, SunShadowBox.Deepest(4000f, N.Vector3.Distance(eye, V(spot))));
                        long t = System.Diagnostics.Stopwatch.GetTimestamp();
                        var area = SunShadowBox.Needed(seen.See(view, lx, ly), new(N.Vector3.Dot(V(spot), lx), N.Vector3.Dot(V(spot), ly)));
                        micros += System.Diagnostics.Stopwatch.GetElapsedTime(t).TotalMicroseconds; calls++;
                        var centre = SunShadowBox.Center(V(spot), view.Forward);
                        var old = new N.Vector2(N.Vector3.Dot(centre, lx), N.Vector3.Dot(centre, ly));
                        int atlas = SunShadowBox.SizeFor(area, false);
                        // a view the square is too small for has the map fitted to it, which holds all up to its range
                        bool fitted = atlas == SunShadowBox.Fitted;
                        if (fitted) { s.Fitted++; atlas = 4096; }
                        float half = SunShadowBox.HalfOf(atlas);
                        var at = SunShadowBox.Place(old, area, half);
                        s.Views++;
                        s.Atlas = Math.Max(s.Atlas, atlas);
                        if (atlas > SunShadowBox.Atlas) s.Larger++;
                        // a small card keeps the client's square here, with its wide border
                        bool wide = !fitted && !SunShadowBox.Holds(SunShadowBox.Place(old, area, SunShadowBox.ClientHalf), area, SunShadowBox.ClientHalf);
                        var onSmall = SunShadowBox.Place(old, area, SunShadowBox.ClientHalf);
                        if (wide) s.Wide++;
                        s.Seen = Math.Max(s.Seen, Math.Max(area.Size.X, area.Size.Y)); s.SeenFar = Math.Max(s.SeenFar, area.Farthest);
                        var rays = SeenArea.None;
                        for (int i = 0; i < RaysX * RaysY; i++)
                        {
                            float px = ((i % RaysX + 0.5f) / RaysX * 2 - 1) * view.TanX, py = ((i / RaysX + 0.5f) / RaysY * 2 - 1) * view.TanY;
                            var d = view.Forward + view.Right * px + view.Up * py;
                            if (cast.Nearest(space, V(eye), V(eye + d * 30000f), default, Movement.MoveConfig.DownRayGroups, seenOnly: true, drawn: f.Cubes) is not { } hit) continue;
                            all++;
                            var h = V(hit.Position);
                            if (!seen.Holds(h, 1f)) { strange++; Note(hit); continue; }
                            float depth = N.Vector3.Dot(h - eye, view.Forward);
                            s.Far = Math.Max(s.Far, depth);
                            s.Rays++;
                            if (depth > (fitted ? 4000f : view.Far)) { s.Deep++; continue; }
                            var p = new N.Vector2(N.Vector3.Dot(h, lx), N.Vector3.Dot(h, ly));
                            rays.Add(p);
                            var o = N.Vector2.Abs(p - old); var q = N.Vector2.Abs(p - at);
                            float lit = SunShadowBox.Fade + SunShadowBox.FilterHalf;
                            if (Math.Max(o.X, o.Y) > SunShadowBox.ClientHalf - lit) s.OutOld++;
                            if (wide) { var w = N.Vector2.Abs(p - onSmall); if (Math.Max(w.X, w.Y) > SunShadowBox.ClientHalf - lit) s.OutSmall++; }
                            if (!fitted && Math.Max(q.X, q.Y) > half - lit) { if (s.Out++ == 0) s.Worst = $" first at {spot} turn {turn} point {hit.Position} depth {depth:F1} of {view.Far:F0}, {Math.Max(q.X, q.Y) - half + lit:F1} past, box {seen.BoxAt(h)}, area {area.Min} {area.Max} at {p}"; }
                        }
                        bool high = spots.IndexOf(spot) is > 0 and var n && n <= places / 2;
                        int needed = SunShadowBox.SizeFor(rays, false);
                        int row = high ? 0 : 1;
                        s.Of[row]++; s.Texels[row] += (double)atlas * atlas / (2048.0 * 2048);
                        if (atlas > SunShadowBox.Atlas) s.Took[row]++;
                        if (needed > SunShadowBox.Atlas) s.Must[row]++;
                        if (rays.Any) s.Need = Math.Max(s.Need, Math.Max(rays.Size.X, rays.Size.Y));
                    }
                GD.Print($"sun cover: {label} {z.Name} {(aspect > 2 ? "21:9" : "16:9")} views {s.Views} points {s.Rays} outside_square {s.OutOld} outside {s.Out} beyond_range {s.Deep} "
                    + $"larger {s.Larger} fitted {s.Fitted} small_card wide_border {s.Wide} outside {s.OutSmall} map {s.Atlas} width_rays {s.Need:F0} width_cells {s.Seen:F0} far_rays {s.Far:F0} far_cells {s.SeenFar:F0}{s.Worst}");
                GD.Print($"sun cover: {label} {z.Name} larger map, highest places: {s.Took[0]} of {s.Of[0]} (rays {s.Must[0]}), texels x{s.Texels[0] / Math.Max(s.Of[0], 1):F2}; "
                    + $"others: {s.Took[1]} of {s.Of[1]} (rays {s.Must[1]}), texels x{s.Texels[1] / Math.Max(s.Of[1], 1):F2}");
                ok &= s.Out == 0;
            }
        GD.Print($"sun cover: {label} {(ok ? "ok" : "FAIL")} rays {all} not_in_grid {strange} rule {micros / calls:F1} us");
        foreach (var (what, n) in unknown.OrderByDescending(u => u.Value.Count).Take(6)) GD.Print($"sun cover: {label} not in grid: {n.Count} x {what}, one at {n.At}");
        return ok;
    }

    readonly Dictionary<string, (int Count, Vector3 At)> unknown = new();

    /// <summary>A hit where nothing drawn is: by its collider and how upright it is.</summary>
    void Note(RayQuery.Hit hit)
    {
        string what = (InstanceFromId(hit.ColliderId) is Node n ? n.Name + " in " + n.GetParent()?.Name : "?") + $" shape {hit.Shape} up {hit.Normal.Y:F1}";
        unknown[what] = unknown.TryGetValue(what, out var had) ? (had.Count + 1, had.At) : (1, hit.Position);
    }

    /// <summary>Places to stand on: the spawn, the highest of the field, others spread over it.</summary>
    List<Vector3> Spots(Field f, PhysicsDirectSpaceState3D space, RayQuery cast)
    {
        var spots = new List<Vector3> { f.CameraTarget.Value };
        var random = new Random(7);
        var found = new List<Vector3>();
        var bounds = Get<SeenGround>(f, "seenGround").Bounds;
        for (int i = 0; i < 3000; i++)
        {
            var from = new Vector3(Mathf.Lerp(bounds.Min.X, bounds.Max.X, random.NextSingle()), bounds.Max.Y + 100f, Mathf.Lerp(bounds.Min.Z, bounds.Max.Z, random.NextSingle()));
            if (cast.Nearest(space, from, from + Vector3.Down * 30000f, default, Movement.MoveConfig.DownRayGroups, seenOnly: true, drawn: f.Cubes) is { } hit && hit.Normal.Y > 0.9f)
                found.Add(hit.Position);
        }
        foreach (var p in found.OrderByDescending(p => p.Y))
            if (spots.Count < 1 + places / 2 && spots.All(o => o.DistanceTo(p) > 900f)) spots.Add(p);
        foreach (var p in found)
            if (spots.Count < 1 + places && spots.All(o => o.DistanceTo(p) > 900f)) spots.Add(p);
        return spots;
    }
}
