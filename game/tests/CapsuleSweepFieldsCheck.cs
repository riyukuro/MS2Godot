using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2Godot.Movement;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/capsule_sweep_fields.tscn) of the walking capsule on the game's own fields.
/// - both sweeps, the engine's (<see cref="CapsuleSweep"/>) and the C# one (<see cref="ManagedCapsuleSweep"/>), give the same answer for
///   <see cref="Ways"/> random ways round the ground of each field; the C# one may miss the border of an open one-sided mesh;
/// - nobody walks or falls through anything: from random places two bodies run about, turn and jump and push each other, at 20, 60, 144
///   and 240 frames a second with one frame of 400 ms. A move has gone through something when a one-sided ray from the body's middle
///   before it to the one after it meets a front, straight and also by way of the corner (along first, then down).
/// Fields: MS2_SWEEP_FIELDS (ids, commas between) or the ones below that the data has; MS2_SWEEP_SEED and MS2_SWEEP_STARTS (places a
/// field and rate) for other or more walks. Needs MS2_DATA and MS2_NIFXML (or local.cfg).
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class CapsuleSweepFieldsCheck : Node3D
{
    static readonly int[] Fields = { 2000001, 2000066, 2000100, 2000290, 2000299, 2000419, 2000429, 52000108 };
    static readonly double[] Rates = { 20, 60, 144, 240 };
    const int Ways = 5000;
    static readonly int Starts = Env("MS2_SWEEP_STARTS", 16);
    const double Seconds = 4, Hitch = 0.4;
    const float Height = 105;
    /// <summary>Of the touches the C# sweep may miss (<see cref="CapsuleSweepCheck"/> has why).</summary>
    const float MayMiss = 0.015f;

    readonly List<string> fails = new();
    readonly NxController.FaceGrids grids = new();
    PackSet packs;
    ModelBuilder builder;
    FlatLibrary flats;
    List<int> ids;
    int at, wait, ways, touches, border, steps, carried;
    Node3D world;
    FieldMap map;
    readonly Player[] pcs = new Player[2];
    readonly Action<double>[] step = new Action<double>[2];
    ManagedCapsuleSweep managed;
    static int Env(string name, int none) => int.TryParse(System.Environment.GetEnvironmentVariable(name), out int v) ? v : none;
    readonly System.Random rng = new(Env("MS2_SWEEP_SEED", 1686));
    float F(float lo, float hi) => lo + (float)rng.NextDouble() * (hi - lo);

    public override void _Ready()
    {
        packs = PackSet.Shared(Settings.DataDir);
        builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        flats = new FlatLibrary(packs);
        var asked = System.Environment.GetEnvironmentVariable("MS2_SWEEP_FIELDS");
        ids = (string.IsNullOrEmpty(asked) ? Fields : asked.Split(',').Select(int.Parse)).Where(id => FieldData.XBlockOf(packs, id) != null).ToList();
        for (int i = 0; i < 2; i++)
        {
            var visual = new Node3D();
            var anim = new AnimationPlayer();
            visual.AddChild(anim);
            var pc = pcs[i] = Player.Create(visual, anim, grids);
            AddChild(pc);
            pc.SetProcess(false);
            pc.SetPhysicsProcess(false);
            pc.ScriptDriven = true;
            pc.CheckClimb = false;
            pc.BoundsMin = Vector3.One * -1e6f;
            pc.BoundsMax = Vector3.One * 1e6f;
            step[i] = typeof(Player).GetMethod("Step", BindingFlags.Instance | BindingFlags.NonPublic).CreateDelegate<Action<double>>(pc);
        }
        managed = new ManagedCapsuleSweep(pcs[0].GetRid(), pcs[0].GetChildren().OfType<CollisionShape3D>().First(), grids);
        Settings.GroundSnap = Settings.CeilingBump = false;
    }

    public override void _Process(double delta)
    {
        try
        {
            if (world == null)
            {
                if (at == ids.Count) { Finish(); return; }
                map = FieldMap.Load(packs, flats, FieldData.XBlockOf(packs, ids[at]));
                var fb = new FieldBuilder(packs, AssetIndex.For(packs), builder);
                foreach (var _ in fb.BuildSteps(map)) { }
                AddChild(world = fb.World);
                wait = 3;
                return;
            }
            if (--wait > 0) return;
            OneField(ids[at]);
        }
        catch (Exception e) { fails.Add($"{ids[at]}: {e.InnerException ?? e}"); }
        if (world != null) { RemoveChild(world); world.QueueFree(); world = null; }
        at++;
    }

    void Finish()
    {
        SetProcess(false);
        foreach (var f in fails.Take(20)) GD.PrintErr("capsule sweep on fields: " + f);
        if (ids.Count == 0 || touches < ways / 10 || steps == 0) fails.Add("too little was tried");
        GD.Print($"capsule sweep on fields: {ids.Count} fields, {ways} ways, {touches} touch, {border} on a border the C# sweep does not see; {steps} steps of walkers, {carried} that needed the corner; {fails.Count} FAIL");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    void OneField(int id)
    {
        var ground = Grounds();
        if (ground.Count == 0) { fails.Add($"{id}: no ground found"); return; }
        if (CapsuleSweep.There) Compare(id, ground);
        foreach (double fps in Rates)
            for (int i = 0; i < Starts; i++) { var start = ground[rng.Next(ground.Count)]; Run(id, start, ground.Where(g => g != start).MinBy(g => g.DistanceSquaredTo(start)), fps); }
    }

    /// <summary>Places a body can stand at: under random entities, on what a ray from above them meets first, with room for the body.</summary>
    List<Vector3> Grounds()
    {
        var space = GetWorld3D().DirectSpaceState;
        var q = new PhysicsRayQueryParameters3D { CollisionMask = pcs[0].CollisionMask, HitBackFaces = false };
        var room = new PhysicsShapeQueryParameters3D { Shape = new CapsuleShape3D { Radius = 27, Height = Height + 4 }, CollisionMask = pcs[0].CollisionMask };
        var found = new List<Vector3>();
        for (int i = 0; i < 20000 && found.Count < 400; i++)
        {
            var p = FieldBuilder.ToGodotPoint(map.Entities[rng.Next(map.Entities.Count)].Position) + new Vector3(F(-150, 150), F(50, 400), F(-150, 150));
            q.From = p;
            q.To = p + Vector3.Down * 600;
            using var hit = space.IntersectRay(q);
            if (hit.Count == 0 || ((Vector3)hit["normal"]).Y < .8f) continue;
            var feet = (Vector3)hit["position"] + Vector3.Up * 12;
            room.Transform = new Transform3D(Basis.Identity, feet + Vector3.Up * (Height / 2));
            using var inside = (Godot.Collections.Array)space.IntersectShape(room, 1);
            if (inside.Count == 0 && !Shut(feet)) found.Add(feet);
        }
        return found;
    }

    /// <summary>Inside a hollow of one-sided faces, where no query sees them: four rays from outside to the place meet a front.</summary>
    bool Shut(Vector3 feet)
    {
        var middle = feet + Vector3.Up * (Height / 2);
        foreach (var side in new[] { Vector3.Right, Vector3.Left, Vector3.Back, Vector3.Forward, Vector3.Up })
            if (Meets(middle + side * 27, middle) != null) return true;
        return false;
    }

    void Compare(int id, List<Vector3> ground)
    {
        var body = pcs[0];
        for (int i = 0; i < Ways; i++)
        {
            var from = ground[rng.Next(ground.Count)] + new Vector3(F(-60, 60), F(-10, 80), F(-60, 60));
            var dir = (i % 3) switch
            {
                0 => i % 2 == 0 ? Vector3.Down : Vector3.Up,
                1 => new Vector3(F(-1, 1), 0, F(-1, 1)).Normalized(),
                _ => new Vector3(F(-1, 1), F(-1, 1), F(-1, 1)).Normalized(),
            };
            float length = i % 5 == 0 ? F(200, 2000) : F(1, 60);
            bool one = CapsuleSweep.Run(body.GetRid(), default, from, dir, length, out var s), two = managed.Run(body.CollisionMask, default, from, dir, length, out var t);
            ways++;
            if (one) touches++;
            if (one == two && (!one || Math.Abs(s.Distance - t.Distance) < 2e-3 && s.Normal.DistanceTo(t.Normal) < 2e-3f)) continue;
            if (one && s.Mesh && !s.TwoSided && !s.Flat && (!two || t.Distance > s.Distance)) { border++; continue; }
            fails.Add($"{id}: from {from} dir {dir} by {length}: engine {(one ? $"{s.Distance} {s.Normal} {s.Flags}" : "none")}, C# {(two ? $"{t.Distance} {t.Normal} {t.Flags}" : "none")}");
        }
        if (at == ids.Count - 1 && border > touches * MayMiss) fails.Add($"the C# sweep misses {border} of {touches} touches");
    }

    void Run(int id, Vector3 start, Vector3 other, double fps)
    {
        for (int i = 0; i < 2; i++)
        {
            var pc = pcs[i];
            pc.Input2 = Vector2.Zero;
            pc.JumpHeld = false;
            pc.CameraYaw = 0;
            pc.EnterIdleOrFall(true);
            pc.GlobalPosition = i == 0 ? start : other;
            pc.ResetMotion();
        }
        for (int i = 0; i < 2; i++) { trail[i].Clear(); trail[i].Add(pcs[i].GlobalPosition); }
        double next = 0, hitchAt = 1 + rng.NextDouble();
        for (double now = 0; now < Seconds;)
        {
            double dt = 1 / fps;
            if (now >= hitchAt) { dt = Hitch; hitchAt = double.MaxValue; }
            if (now >= next)
            {
                next = now + F(.2f, .9f);
                for (int i = 0; i < 2; i++)
                {
                    float a = rng.Next(8) * Mathf.Pi / 4;
                    pcs[i].Input2 = rng.Next(6) == 0 ? Vector2.Zero : new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    pcs[i].JumpHeld = rng.Next(3) == 0;
                    // every other time the second runs at the first
                    if (i == 1 && rng.Next(2) == 0 && pcs[0].GlobalPosition.DistanceTo(pcs[1].GlobalPosition) > 1)
                    {
                        var to = pcs[0].GlobalPosition - pcs[1].GlobalPosition;
                        pcs[i].Input2 = new Vector2(to.X, -to.Z).Normalized();
                    }
                }
            }
            for (int i = 0; i < 2; i++)
            {
                var before = pcs[i].GlobalPosition;
                step[i](dt);
                steps++;
                var after = pcs[i].GlobalPosition;
                trail[i].Add(after);
                if (!after.IsFinite()) { fails.Add($"{id} at {fps}: a place that is no number after {before}"); return; }
                if (Through(before, after) is { } wall && WasBefore(trail[i], wall.At, wall.Normal))
                {
                    fails.Add($"{id} at {fps}: body {i} from {before} to {after} in {dt * 1000:0} ms ({pcs[i].State}) through {wall}");
                    return;
                }
            }
            now += dt;
        }
    }

    readonly List<Vector3>[] trail = { new(), new() };

    /// <summary>The body stood free before the face, a radius off it, before it came through. One that came out from behind a one-sided face, or
    /// started there, stands in it until it leaves, and goes back through it as in the original.</summary>
    static bool WasBefore(List<Vector3> way, Vector3 at, Vector3 normal)
    {
        for (int k = way.Count - 2; k >= 0; k--)
        {
            float off = (way[k] + Vector3.Up * (Height / 2) - at).Dot(normal);
            if (off < 0) return false;
            if (off - Mathf.Abs(normal.Y) * (Height / 2 - MoveConfig.Radius) > MoveConfig.Radius - .05f) return true;
        }
        return false;
    }

    readonly PhysicsRayQueryParameters3D ray = new() { HitBackFaces = false };

    (Vector3 At, Vector3 Normal)? Through(Vector3 before, Vector3 after)
    {
        Vector3 a = before + Vector3.Up * (Height / 2), b = after + Vector3.Up * (Height / 2);
        if (Meets(a, b) == null) return null;
        // along at the higher of the two, then down: the way of a step up or over an edge
        float top = Mathf.Max(a.Y, b.Y);
        Vector3 up = new(a.X, top, a.Z), corner = new(b.X, top, b.Z);
        carried++;
        return Meets(a, up) ?? Meets(up, corner) ?? Meets(corner, b);
    }

    (Vector3 At, Vector3 Normal)? Meets(Vector3 a, Vector3 b)
    {
        if (a.DistanceTo(b) < 1e-3f) return null;
        ray.CollisionMask = pcs[0].CollisionMask;
        ray.From = a;
        ray.To = b;
        using var hit = GetWorld3D().DirectSpaceState.IntersectRay(ray);
        if (hit.Count == 0 || GodotObject.InstanceFromId((ulong)hit["collider_id"]) is CharacterBody3D) return null;
        return ((Vector3)hit["position"], (Vector3)hit["normal"]);
    }
}
