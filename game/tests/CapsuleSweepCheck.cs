using System;
using System.Collections.Generic;
using Godot;
using Ms2Godot.Movement;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/capsule_sweep.tscn) of the walking capsule's sweep, the engine's (<see cref="CapsuleSweep"/>) and
/// the C# one for an engine without it (<see cref="ManagedCapsuleSweep"/>). Needs no game data.
/// - touches worked out by hand: sides, edges and corners of boxes, triangles from the front and from behind, the fold between
///   two triangles, another capsule, a start that touches or lies a little inside, layers, the ignored body;
/// - what is rare: a touch at the very end of the way, no way at all, a place that is no number, a very long way, needle triangles,
///   scaled, disabled, just moved and just freed shapes, a body left out by an exception, thousands of shapes at one place;
/// - both sweeps give the same answer for random ways among turned boxes, capsules and meshes; only the border of an open
///   one-sided mesh may be missing in the C# one, for at most <see cref="MayMiss"/> of the touches;
/// - the engine's allocates nothing.
/// Quits with 0 when all hold, else 1. On an engine without the sweep class only the C# one is tried.
/// </summary>
public partial class CapsuleSweepCheck : Node3D
{
    const float R = 25, H = 105, HalfLine = H / 2 - R;
    const int Ways = 60000;
    const float MayMiss = 0.015f;
    readonly List<string> fails = new();
    CharacterBody3D walker;
    CollisionShape3D shape;
    ManagedCapsuleSweep managed;
    int hand;

    public override void _Ready()
    {
        walker = new CharacterBody3D { CollisionMask = 1, CollisionLayer = 0 };
        shape = new CollisionShape3D { Shape = new CapsuleShape3D { Radius = R, Height = H }, Position = new Vector3(0, H / 2, 0) };
        walker.AddChild(shape);
        AddChild(walker);
        managed = new ManagedCapsuleSweep(walker.GetRid(), shape, new NxController.FaceGrids());
        Hand();
        Rare();
        Random();
        Allocations();
        foreach (var f in fails.Count > 20 ? fails.GetRange(0, 20) : fails) GD.PrintErr("capsule sweep: " + f);
        GD.Print($"capsule sweep: {hand} hand-worked, engine sweep {(CapsuleSweep.There ? "there" : "not there")}, {fails.Count} FAIL");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    bool Engine(Vector3 from, Vector3 dir, float length, out CapsuleSweep.Touch t, Rid ignore = default) =>
        CapsuleSweep.Run(walker.GetRid(), ignore, from, dir, length, out t);

    bool Managed(Vector3 from, Vector3 dir, float length, out CapsuleSweep.Touch t, Rid ignore = default) =>
        managed.Run(walker.CollisionMask, ignore, from, dir, length, out t);

    // ---- by hand ----

    StaticBody3D Body(Shape3D s, Vector3 at, Basis? turn = null, uint layer = 1)
    {
        var b = new StaticBody3D { CollisionLayer = layer, CollisionMask = 0, Transform = new Transform3D(turn ?? Basis.Identity, at) };
        b.AddChild(new CollisionShape3D { Shape = s });
        AddChild(b);
        return b;
    }

    static ConcavePolygonShape3D Tris(bool twoSided, params Vector3[] corners) => new() { Data = corners, BackfaceCollision = twoSided };

    /// <summary>One sweep against what it must answer; a distance under 0 means no touch.</summary>
    void Is(string what, Vector3 from, Vector3 dir, float length, float distance, Vector3 normal = default, bool? flat = null, Vector3? face = null, Rid ignore = default)
    {
        // the C# sweep first: the engine's takes up waiting shapes, which must not help the other
        for (int way = 1; way >= (CapsuleSweep.There ? 0 : 1); way--)
        {
            hand++;
            bool hit = way == 0 ? Engine(from, dir, length, out var t, ignore) : Managed(from, dir, length, out t, ignore);
            bool ok = hit == distance >= 0;
            if (ok && hit)
                ok = Math.Abs(t.Distance - distance) < 2e-3 && t.Normal.DistanceTo(normal) < 1e-3f && (flat == null || flat == t.Flat)
                     && (face == null || t.FaceNormal.DistanceTo(face.Value) < 1e-3f);
            if (!ok) fails.Add($"{what} ({(way == 0 ? "engine" : "C#")}): {(hit ? $"{t.Distance} normal {t.Normal} flat {t.Flat} face {t.FaceNormal}" : "no touch")}, expected {distance} {normal} {flat} {face}");
        }
    }

    void Hand()
    {
        var x = Vector3.Right; var down = Vector3.Down; var up = Vector3.Up;
        // a cube 100 wide, its middle at the origin of its place
        var at = new Vector3(0, 0, 0);
        var cube = Body(new BoxShape3D { Size = Vector3.One * 100 }, at);
        Is("box top", at + up * 90, down, 100, 40, up, true);
        Is("box top, too far", at + up * 90, down, 39.9f, -1);
        Is("box side", at + new Vector3(-100, -50, 0), x, 60, 25, -x, true);
        // past the top edge by 15 beside it: the round bottom's middle 25 over the foot, sqrt(25*25 - 15*15) = 20 above the edge
        Is("box edge", at + new Vector3(-65, 80, 0), down, 60, 80 + 25 - 20 - 50, new Vector3(-.6f, .8f, 0), false);
        // a corner: 12 and 9 beside it, 15 off, 20 above
        Is("box corner", at + new Vector3(-62, 80, 59), down, 60, 35, new Vector3(-.48f, .8f, .36f), false);
        Is("box, going along its side", at + new Vector3(-75, -50, -90), Vector3.Back, 200, -1);
        Is("box, touching and going in", at + new Vector3(-75, -50, 0), x, 10, 0, -x);
        Is("box, a hair inside and going in", at + new Vector3(-74.995f, -50, 0), x, 10, 0, -x);
        Is("box, a hair inside and going out", at + new Vector3(-74.995f, -50, 0), -x, 10, -1);
        Is("box, ignored body", at + up * 90, down, 100, -1, ignore: cube.GetRid());
        Is("box from under", at + new Vector3(0, -50 - H - 7, 0), up, 20, 7, down, true);

        at = new Vector3(1000, 0, 0);
        Body(new BoxShape3D { Size = Vector3.One * 100 }, at, layer: 2);
        Is("box of another group", at + up * 90, down, 100, -1);
        at = new Vector3(2000, 0, 0);
        // turned by 45 degrees: its edge stands at 70.7107
        Body(new BoxShape3D { Size = Vector3.One * 100 }, at, new Basis(up, Mathf.Pi / 4));
        Is("turned box's edge", at + new Vector3(-150, -50, 0), x, 100, 150 - 70.71068f - 25, -x, false);
        // the side's plane is 50 off the middle: x = -20 beside z = 50.7107 - 0: the middle touches at (|x| + z) / sqrt 2 = 75
        Is("turned box's side", at + new Vector3(-150, -50, 40), x, 100, 150 - (75 * 1.4142136f - 40), new Vector3(-.7071068f, 0, .7071068f), true);

        // one-sided and two-sided triangles, front up (Godot winds a front clockwise)
        at = new Vector3(3000, 0, 0);
        Vector3 a = new(-200, 0, -200), b = new(200, 0, -200), c = new(200, 0, 200), d = new(-200, 0, 200);
        Body(Tris(false, a, b, c, a, c, d), at);
        Is("mesh from the front", at + up * 30, down, 50, 30, up, true, up);
        Is("mesh from behind", at + down * (H + 10), up, 50, -1);
        at = new Vector3(4000, 0, 0);
        Body(Tris(true, a, b, c, a, c, d), at);
        Is("two-sided mesh from behind", at + down * (H + 10), up, 50, 10, down, true, down);
        // a fold: flat to x = 0, then down at 45 degrees; the round bottom comes down on the fold itself, the flat face looks at it more
        at = new Vector3(5000, 0, 0);
        Vector3 e = new(0, 0, -200), f = new(0, 0, 200), g = new(200, -200, -200), h = new(200, -200, 200);
        Body(Tris(false, e, g, h, e, h, f, a, e, f, a, f, d), at);
        Is("mesh fold", at + up * 30, down, 50, 30, up, true, up);
        Is("mesh slope", at + new Vector3(100, 0, 0), down, 200, 125 - 25 * 1.4142136f, new Vector3(.7071068f, .7071068f, 0), true, new Vector3(.7071068f, .7071068f, 0));

        // another character
        at = new Vector3(6000, 0, 0);
        Body(new CapsuleShape3D { Radius = 30, Height = 120 }, at + up * 60);
        Is("capsule, side on", at + new Vector3(-100, 0, 0), x, 80, 45, -x, false);
        Is("capsule, from above", at + up * 150, down, 80, 30, up, false);
        // 33 beside its middle, 55 between the middles: 44 above
        Is("capsule, on its round top", at + new Vector3(33, 150, 0), down, 80, 150 + 25 - 90 - 44, new Vector3(.6f, .8f, 0), false);
    }

    // ---- what is rare ----

    void Rare()
    {
        var x = Vector3.Right; var down = Vector3.Down; var up = Vector3.Up;
        var at = new Vector3(7000, 0, 0);
        var cube = Body(new BoxShape3D { Size = Vector3.One * 100 }, at);
        Is("the touch is the end of the way", at + up * 90, down, 40, -1);
        Is("the touch is just before the end", at + up * 90, down, 40.01f, 40, up, true);
        Is("no way, touching", at + new Vector3(-75, -50, 0), x, 0, -1);
        Is("no way, a hair inside", at + new Vector3(-74.995f, -50, 0), x, 0, 0, -x);
        Is("no direction", at + up * 90, Vector3.Zero, 40, -1);
        Is("no number for a place", new Vector3(float.NaN, 90, 0), down, 100, -1);
        Is("no number for a direction", at + up * 90, new Vector3(0, float.NaN, 0), 100, -1);
        Is("no number for a length", at + up * 90, down, float.NaN, -1);
        Is("a very long way", at + up * 100000, down, 200000, 99950, up, true);
        Is("a way without end", at + up * 90, down, float.PositiveInfinity, -1);

        var shapeOf = cube.GetChild<CollisionShape3D>(0);
        shapeOf.Disabled = true;
        Is("disabled in this step", at + up * 90, down, 100, -1);
        shapeOf.Disabled = false;
        Is("enabled again in this step", at + up * 90, down, 100, 40, up, true);
        cube.Position = at + up * 10;
        cube.ForceUpdateTransform();
        Is("moved in this step", at + up * 90, down, 100, 30, up, true);
        shapeOf.Scale = new Vector3(2, .5f, 1);
        shapeOf.ForceUpdateTransform();
        Is("scaled, its side", at + new Vector3(-200, -40, 0), x, 100, 75, -x, true);
        Is("scaled, its top", at + new Vector3(90, 90, 0), down, 100, 55, up, true);
        if (CapsuleSweep.There)
        {
            walker.AddCollisionExceptionWith(cube);
            if (Engine(at + up * 90, down, 100, out _)) fails.Add("a body with an exception is met");
            walker.RemoveCollisionExceptionWith(cube);
        }
        cube.Free();
        Is("freed in this step", at + up * 90, down, 100, -1);

        // a needle a thousandth wide lying across the way, and three corners on one line, which are no triangle
        at = new Vector3(8000, 0, 0);
        Body(Tris(true, new(-100, 0, 0), new(100, 0, 0), new(100, 0, .001f)), at);
        Is("needle", at + up * 30, down, 50, 30, up);
        at = new Vector3(9000, 0, 0);
        Body(Tris(true, new(-100, 0, 0), new(100, 0, 0), new(0, 0, 0)), at);
        Is("three corners on a line", at + up * 30, down, 50, -1);

        // 5,929 small boxes under the capsule, one of them higher than the rest: none may be left out
        at = new Vector3(10000, 0, 0);
        var crowd = new StaticBody3D { CollisionLayer = 1, CollisionMask = 0, Position = at };
        var small = new BoxShape3D { Size = Vector3.One * .5f };
        for (int i = 0; i < 77 * 77; i++) crowd.AddChild(new CollisionShape3D { Shape = small, Position = new Vector3((i % 77 - 38) * .6f, 0, (i / 77 - 38) * .6f) });
        AddChild(crowd);
        for (int i = 0; i < 10; i++)
        {
            var one = crowd.GetChild<CollisionShape3D>(38 * 77 + 38 + (i - 5) * 77 * 7);     // on the line x = 0, 4.2 apart
            var place = one.Position;
            one.Position = place + up * 20;
            one.ForceUpdateTransform();
            float z = Mathf.Max(Mathf.Abs(place.Z) - .25f, 0), drop = 60 + 25 - Mathf.Sqrt(R * R - z * z) - 20.25f;
            for (int way = 1; way >= (CapsuleSweep.There ? 0 : 1); way--)
            {
                hand++;
                bool hit = way == 0 ? Engine(at + up * 60, down, 100, out var t) : Managed(at + up * 60, down, 100, out t);
                if (!hit || Math.Abs(t.Distance - drop) > 2e-3) fails.Add($"one of 5,929 boxes ({(way == 0 ? "engine" : "C#")}, {i}): {(hit ? t.Distance : -1)}, expected {drop}");
            }
            one.Position = place;
            one.ForceUpdateTransform();
        }
        crowd.Free();
    }

    // ---- both against each other ----

    void Random()
    {
        if (!CapsuleSweep.There) return;
        var rng = new System.Random(1686);
        float F(float lo, float hi) => lo + (float)rng.NextDouble() * (hi - lo);
        Basis Turn(int kind) => kind == 0 ? Basis.Identity : kind == 1 ? new Basis(Vector3.Up, F(-3, 3))
            : new Basis(new Vector3(F(-1, 1), F(-1, 1), F(-1, 1)).Normalized(), F(-3, 3));
        var zero = new Vector3(20000, 0, 0);
        for (int i = 0; i < 60; i++)
        {
            var at = zero + new Vector3(F(-500, 500), F(-200, 200), F(-500, 500));
            if (i % 6 == 5) Body(new CapsuleShape3D { Radius = 25, Height = 105 }, at, Turn(i / 6 % 3));
            else if (i % 2 == 0) Body(new BoxShape3D { Size = new Vector3(F(20, 200), F(20, 200), F(20, 200)) }, at, Turn(i / 2 % 3));
            else
            {
                // a bumpy field of triangles, one-sided or two-sided
                const int n = 5;
                var p = new Vector3[n + 1, n + 1];
                for (int u = 0; u <= n; u++) for (int v = 0; v <= n; v++) p[u, v] = new Vector3(u * 40 - 100, F(0, i % 4 == 1 ? 40 : 0), v * 40 - 100);
                var tris = new List<Vector3>();
                for (int u = 0; u < n; u++) for (int v = 0; v < n; v++)
                    tris.AddRange(new[] { p[u, v], p[u + 1, v], p[u + 1, v + 1], p[u, v], p[u + 1, v + 1], p[u, v + 1] });
                Body(Tris(i % 3 == 0, tris.ToArray()), at, Turn(i / 2 % 3));
            }
        }
        int hits = 0, other = 0, faces = 0, missed = 0;
        float far = 0, tilt = 0;
        for (int i = 0; i < Ways; i++)
        {
            var from = zero + new Vector3(F(-600, 600), F(-350, 300), F(-600, 600));
            var dir = (i % 3) switch
            {
                0 => i % 2 == 0 ? Vector3.Down : Vector3.Up,
                1 => new Vector3(F(-1, 1), 0, F(-1, 1)).Normalized(),
                _ => new Vector3(F(-1, 1), F(-1, 1), F(-1, 1)).Normalized(),
            };
            float length = i % 4 == 0 ? F(100, 400) : F(1, 40);
            bool one = Engine(from, dir, length, out var s), two = Managed(from, dir, length, out var t);
            if (one) hits++;
            if (one == two && (!one || Mathf.Abs(s.Distance - t.Distance) < 1e-3f && s.Normal.DistanceTo(t.Normal) < 1e-3f && s.Flat == t.Flat && s.Mesh == t.Mesh))
            {
                if (!one) continue;
                far = Mathf.Max(far, (float)Math.Abs(s.Distance - t.Distance));
                tilt = Mathf.Max(tilt, s.Normal.DistanceTo(t.Normal));
                if (s.FaceNormal.DistanceTo(t.FaceNormal) > 1e-3f) { faces++; fails.Add($"way {i} from {from - zero} dir {dir}: face {s.FaceNormal} in the engine, {t.FaceNormal} in C#"); }
                continue;
            }
            if (one && s.Mesh && !s.TwoSided && !s.Flat && (!two || t.Distance > s.Distance)) { missed++; continue; }
            other++;
            fails.Add($"way {i} from {from - zero} dir {dir} by {length}: engine {(one ? $"{s.Distance} {s.Normal} {s.Flags}" : "none")}, C# {(two ? $"{t.Distance} {t.Normal} {t.Flags}" : "none")}");
        }
        GD.Print($"capsule sweep: {Ways} random ways, {hits} touch, {missed} on a border the C# sweep does not see, {other} differ, {faces} by the face only; widest {far} units, normal {tilt}");
        if (missed > hits * MayMiss) fails.Add($"the C# sweep misses {missed} of {hits} touches");
        if (hits < Ways / 10) fails.Add($"only {hits} random ways touch");
    }

    // ---- allocations ----

    void Allocations()
    {
        for (int way = CapsuleSweep.There ? 0 : 1; way < 2; way++)
        {
            long before = 0;
            for (int i = 0; i < 600; i++)
            {
                if (i == 100) before = GC.GetAllocatedBytesForCurrentThread();
                if (way == 0) Engine(new Vector3(3000, 30, 0), Vector3.Down, 50, out _); else Managed(new Vector3(3000, 30, 0), Vector3.Down, 50, out _);
            }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            GD.Print($"capsule sweep: {(way == 0 ? "engine" : "C#")} {bytes / 500.0} bytes a sweep");
            if (way == 0 && bytes > 0) fails.Add($"the engine's sweep allocates {bytes / 500.0} bytes a time");
        }
    }
}
