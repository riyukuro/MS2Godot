using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2Godot.Movement;

namespace Ms2Godot.Tests;

/// <summary>
/// Census check (res://tests/wall_jump_census.tscn): the own pc running and jumping at every field entity whose collision is a
/// triangle mesh with leaning walls, on whole fields. A mesh is one-sided (a triangle is hit from its PhysX front,
/// (v1 - v0) x (v2 - v0), only), so a pc that gets past a wall front from outside is inside the prop. Per entity the pc is
/// dropped beside the mesh bounds at MS2_CENSUS_AZIMUTHS azimuths (default 6), lands, then runs at the mesh centre and jumps
/// 5 times. A run leaks when one frame's move of the capsule centre crosses a triangle against its front (walking through a
/// wall front); a run reaches the entity when the centre ends within 60 of the mesh bounds' box.
/// The field's breakables are attached as Field attaches them (markers stepped every frame, their boxes kept by
/// world/FieldBreakables): their NIF meshes are not in the scene, their one collider is the marker's box
/// (MakeNxBoxController, breakableobject.cpp:656-705). Each box gets the same runs; a box run leaks when a capsule sphere
/// goes more than CrateJumpCheck.MaxDepth into the box where it stands that frame. A frame whose move starts with the
/// capsule already in the box (the marker moved into the pc before its move) is counted apart and not judged: the client's
/// sweep passes a box it starts inside (SweepCapsuleBox's d == 0, CharacterController.cpp:366-374; NxController.IgnoreBody),
/// and the ride carries the pc only from the second frame on the same marker (PCBase::vfunc_68 kEntId == m_unk_ae0,
/// pcbase.cpp:1806), so a fast marker's first frame under a landing pc, or one coming down on a pc touching it from below,
/// puts the pc into its box in the client too.
/// Env: MS2_CENSUS_FIELDS (comma separated xblocks, default Tria), MS2_CENSUS_STRIDE (every n-th entity, default 1),
/// MS2_CENSUS_ALL=1 (every mesh entity, not only the leaning ones). Needs MS2_DATA and MS2_NIFXML (or local.cfg).
/// Prints per field "entities / runs / reached / leaks". Quits with 0 when nothing leaks, else 1.
/// </summary>
public partial class WallJumpCensusCheck : Node3D
{
    const float Dt = 1f / 60;
    readonly NxController.FaceGrids faceGrids = new();
    readonly List<string> fails = new();
    PackSet packs;
    ModelBuilder builder;
    AssetIndex index;
    Player pc;
    MethodInfo step;
    string[] fields;
    int fieldIndex, wait;
    Node3D world;
    FieldMap map;
    Ms2.Ui.BreakableObjects markers;
    World.FieldBreakables boxes;
    double clockMs;
    ulong frame;
    int stride = 1, azimuths = 6;
    bool all;
    double[] traceAt;       // MS2_CENSUS_TRACE=x,y: print the centre's path at the entity there
    readonly Dictionary<string, float[][]> meshes = new();     // model -> triangles (9 floats), null: none leaning

    public override void _Ready()
    {
        packs = PackSet.Shared(Settings.DataDir);
        builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        builder.TextureArchives = builder.TextureArchives.Prepend(ModelBuilder.ModelArchive).ToArray();
        index = AssetIndex.For(packs);
        var (visual, anim, md, bodyDir) = Ms2Godot.Look.PlayerLook.Build(builder, packs);
        pc = Player.Create(visual, anim, faceGrids);
        pc.Anims = ActionAnims.Load(packs, builder, md, anim, bodyDir);
        AddChild(pc);
        pc.SetProcess(false);
        pc.SetPhysicsProcess(false);
        pc.ScriptDriven = true;
        pc.BoundsMin = new Vector3(-1e6f, -1e6f, -1e6f);
        pc.BoundsMax = new Vector3(1e6f, 1e6f, 1e6f);
        step = typeof(Player).GetMethod("Step", BindingFlags.Instance | BindingFlags.NonPublic);
        var env = System.Environment.GetEnvironmentVariable("MS2_CENSUS_FIELDS");
        fields = string.IsNullOrEmpty(env) ? new[] { "02000001_tw_tria" } : env.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (int.TryParse(System.Environment.GetEnvironmentVariable("MS2_CENSUS_STRIDE"), out var s) && s > 0) stride = s;
        if (int.TryParse(System.Environment.GetEnvironmentVariable("MS2_CENSUS_AZIMUTHS"), out var a) && a > 0) azimuths = a;
        var tr = System.Environment.GetEnvironmentVariable("MS2_CENSUS_TRACE");
        if (!string.IsNullOrEmpty(tr)) traceAt = tr.Split(',').Select(double.Parse).ToArray();
        all = System.Environment.GetEnvironmentVariable("MS2_CENSUS_ALL") == "1";
    }

    public override void _Process(double delta)
    {
        try
        {
            if (world == null)
            {
                if (fieldIndex == fields.Length) { Finish(); return; }
                map = FieldMap.Load(packs, new FlatLibrary(packs), fields[fieldIndex]);
                var fb = new FieldBuilder(packs, AssetIndex.For(packs), builder);
                foreach (var _ in fb.BuildSteps(map)) { }
                world = fb.World;
                AddChild(world);
                markers = new Ms2.Ui.BreakableObjects { Pick = _ => 0 };
                markers.AttachField(map.Entities);
                boxes = new World.FieldBreakables(markers, fb.BreakableMeshDraws, fb.BreakableFadeDraws, fb.Colliders);
                AddChild(boxes.Fader);
                pc.Platforms = markers;
                wait = 3;
                return;
            }
            if (--wait > 0) return;
            Census(fields[fieldIndex]);
        }
        catch (Exception e) { fails.Add($"{fields[Math.Min(fieldIndex, fields.Length - 1)]}: {e.InnerException ?? e}"); }
        if (boxes != null) { boxes.Detach(); RemoveChild(boxes.Fader); boxes.Fader.QueueFree(); boxes = null; }
        pc.Platforms = markers = null;
        if (world != null) { RemoveChild(world); world.QueueFree(); world = null; }
        fieldIndex++;
    }

    void Finish()
    {
        SetProcess(false);
        GD.Print($"wall jump census: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    /// <summary>The model's mesh triangles in its own space when some wall leans (0.002 &lt; |normal.z| &lt; 0.5) or <c>all</c>.
    /// Only meshes the field puts in the scene: a field breakable's NIF PhysX meshes never reach it (PropService.cpp:452-458
    /// makes the NIF prop only for a PhysXProp model; FieldBuilder leaves them out by BreakableObjects.NifPhysX), so a run at
    /// one would count crossings of triangles that are not there.</summary>
    float[][] Mesh(FieldEntity e)
    {
        var llid = Ms2.Ui.FieldCollision.NifLlid(e);
        if (llid == null || e.Bool("DisableCollision") || !Ms2.Ui.BreakableObjects.NifPhysX(e)) return null;
        if (meshes.TryGetValue(llid, out var m)) return m;
        var list = new List<float[]>();
        bool lean = false;
        try
        {
            var (a, en) = index.Resolve(llid);
            if (a != null)
            {
                var nif = NifFile.Load(builder.Spec, packs.Read(a, en));
                foreach (var cm in PhysXCollision.Load(nif))
                {
                    if (cm.Convex) continue;
                    for (int i = 0; i + 2 < cm.Triangles.Length; i += 3)
                    {
                        var t = new float[9];
                        for (int k = 0; k < 3; k++)
                            for (int c = 0; c < 3; c++) t[k * 3 + c] = cm.Vertices[cm.Triangles[i + k] * 3 + c];
                        var n = Normal(t);
                        if (n.len > 1e-9f && Math.Abs(n.z / n.len) is > 0.002f and < 0.5f) lean = true;
                        list.Add(t);
                    }
                }
            }
        }
        catch (Exception) { list.Clear(); }
        m = list.Count > 0 && (lean || all) ? list.ToArray() : null;
        meshes[llid] = m;
        return m;
    }

    static (float x, float y, float z, float len) Normal(float[] t)
    {
        float ax = t[3] - t[0], ay = t[4] - t[1], az = t[5] - t[2], bx = t[6] - t[0], by = t[7] - t[1], bz = t[8] - t[2];
        float nx = ay * bz - az * by, ny = az * bx - ax * bz, nz = ax * by - ay * bx;
        return (nx, ny, nz, MathF.Sqrt(nx * nx + ny * ny + nz * nz));
    }

    /// <summary>Does the segment a-b (the mesh's own space) cross the triangle against its PhysX front.</summary>
    static bool CrossesFront(float[] t, Vector3 a, Vector3 b)
    {
        var (nx, ny, nz, len) = Normal(t);
        if (len < 1e-9f) return false;
        var d = b - a;
        float dn = d.X * nx + d.Y * ny + d.Z * nz;
        if (dn >= 0) return false;                                   // moving along the front's side: not a front crossing
        float da = (t[0] - a.X) * nx + (t[1] - a.Y) * ny + (t[2] - a.Z) * nz;
        float u = da / dn;
        if (u < 0 || u > 1) return false;
        float px = a.X + d.X * u, py = a.Y + d.Y * u, pz = a.Z + d.Z * u;
        // inside the triangle: the point is on the left of every edge in the normal's sense
        for (int k = 0; k < 3; k++)
        {
            int i = k * 3, j = (k + 1) % 3 * 3;
            float ex = t[j] - t[i], ey = t[j + 1] - t[i + 1], ez = t[j + 2] - t[i + 2];
            float qx = px - t[i], qy = py - t[i + 1], qz = pz - t[i + 2];
            float cx = ey * qz - ez * qy, cy = ez * qx - ex * qz, cz = ex * qy - ey * qx;
            if (cx * nx + cy * ny + cz * nz < 0) return false;
        }
        return true;
    }

    void Census(string xblock)
    {
        int ents = 0, runs = 0, reached = 0, leaks = 0, idx = 0;
        foreach (var e in map.Entities)
        {
            var tris = Mesh(e);
            if (tris == null) continue;
            if (idx++ % stride != 0) continue;
            float minx = float.MaxValue, miny = float.MaxValue, minz = float.MaxValue, maxx = float.MinValue, maxy = float.MinValue, maxz = float.MinValue;
            foreach (var t in tris)
                for (int k = 0; k < 3; k++)
                {
                    minx = Math.Min(minx, t[k * 3]); maxx = Math.Max(maxx, t[k * 3]);
                    miny = Math.Min(miny, t[k * 3 + 1]); maxy = Math.Max(maxy, t[k * 3 + 1]);
                    minz = Math.Min(minz, t[k * 3 + 2]); maxz = Math.Max(maxz, t[k * 3 + 2]);
                }
            if (maxx - minx > 3000 || maxy - miny > 3000) continue;      // terrain-sized
            ents++;
            bool trace = traceAt != null && Math.Abs(e.Position.X - traceAt[0]) < 1 && Math.Abs(e.Position.Y - traceAt[1]) < 1;
            var toWorld = FieldBuilder.ZupToYup * ModelBuilder.ToGodot(e.Transform);
            var toLocal = toWorld.AffineInverse();
            var mirrored = toWorld.Basis.Determinant() < 0;
            var centre = new Vector3((minx + maxx) / 2, (miny + maxy) / 2, (minz + maxz) / 2);
            float reach = MathF.Sqrt((maxx - minx) * (maxx - minx) + (maxy - miny) * (maxy - miny)) / 2 + 140;
            bool leaked = false, reachedE = false;
            string leakAt = null;
            for (int a = 0; a < azimuths && !leaked; a++)
            {
                double ang = (a * 360.0 / azimuths + 17) * Math.PI / 180;
                var start = new Vector3(centre.X + (float)Math.Cos(ang) * reach, centre.Y + (float)Math.Sin(ang) * reach, maxz + 20);
                var from = toWorld * start;
                pc.Input2 = Vector2.Zero;
                pc.EnterIdleOrFall(true);
                pc.GlobalPosition = from;
                pc.ResetMotion();
                for (int i = 0; i < 120 && !(pc.Grounded && i > 5); i++) Step();
                if (!pc.Grounded) continue;                          // dropped where there is no ground
                runs++;
                var toward = (toWorld * centre - pc.GlobalPosition) with { Y = 0 };
                if (toward.LengthSquared() < 1e-6f) continue;
                toward = toward.Normalized();
                pc.Input2 = new Vector2(toward.X, -toward.Z);
                pc.JumpHeld = true;
                var prev = toLocal * (pc.GlobalPosition + new Vector3(0, 52, 0));
                for (int f = 0; f < 5 * 42 && !leaked; f++)
                {
                    Step();
                    var cur = toLocal * (pc.GlobalPosition + new Vector3(0, 52, 0));
                    foreach (var t in tris)
                        if (mirrored ? CrossesFront(t, cur, prev) : CrossesFront(t, prev, cur)) { leaked = true; leakAt = $"frame {f}, {prev} -> {cur}, bounds ({minx:F0},{miny:F0},{minz:F0})-({maxx:F0},{maxy:F0},{maxz:F0}), {pc.State}"; break; }
                    if (cur.X > minx - 60 && cur.X < maxx + 60 && cur.Y > miny - 60 && cur.Y < maxy + 60 && cur.Z > minz - 60 && cur.Z < maxz + 60) reachedE = true;
                    if (trace && a == 0) GD.Print($"trace {f} ({cur.X:F1},{cur.Y:F1},{cur.Z:F1}) {pc.State} grounded {pc.Grounded}");
                    prev = cur;
                }
                if (leaked) { leaks++; fails.Add($"{xblock} {e.ModelName} at ({e.Position.X:F0}, {e.Position.Y:F0}, {e.Position.Z:F0}) azimuth {a}: the capsule centre crossed a wall front ({leakAt})"); }
            }
            if (reachedE) reached++;
        }
        GD.Print($"wall jump census {xblock}: {ents} entities, {runs} runs, {reached} entities reached, {leaks} leaks");
        BoxCensus(xblock);
    }

    /// <summary>The same runs at every breakable box up.</summary>
    void BoxCensus(string xblock)
    {
        int count = 0, runs = 0, reached = 0, leaks = 0, idx = 0, movedInto = 0;
        foreach (var m in markers.Sorted)
        {
            if (!m.HasBox || m.Size.X <= 0 || m.Size.Y <= 0 || m.Size.Z <= 0) continue;
            if (idx++ % stride != 0) continue;
            count++;
            var h = CrateJumpCheck.HalfSize(m);
            var c0 = m.BoxCenter;
            bool trace = traceAt != null && Math.Abs(m.PosBase.X - traceAt[0]) < 1 && Math.Abs(m.PosBase.Y - traceAt[1]) < 1;
            float reach = MathF.Sqrt(h.X * h.X + h.Y * h.Y) + 140;
            bool leaked = false, reachedE = false;
            for (int a = 0; a < azimuths && !leaked; a++)
            {
                double ang = (a * 360.0 / azimuths + 17) * Math.PI / 180;
                var from = FieldBuilder.ToGodotPoint(new Vec3(c0.X + Math.Cos(ang) * reach, c0.Y + Math.Sin(ang) * reach, c0.Z + h.Z + 20));
                pc.Input2 = Vector2.Zero;
                pc.EnterIdleOrFall(true);
                pc.GlobalPosition = from;
                pc.ResetMotion();
                for (int i = 0; i < 120 && !(pc.Grounded && i > 5); i++) Step();
                if (!pc.Grounded) continue;
                runs++;
                var c = m.BoxCenter;
                var toward = (FieldBuilder.ToGodotPoint(new Vec3(c.X, c.Y, c.Z)) - pc.GlobalPosition) with { Y = 0 };
                if (toward.LengthSquared() < 1e-6f) continue;
                toward = toward.Normalized();
                pc.Input2 = new Vector2(toward.X, -toward.Z);
                pc.JumpHeld = true;
                for (int f = 0; f < 5 * 42 && !leaked; f++)
                {
                    var before = CrateJumpCheck.BoxLocal(m, pc.GlobalPosition + new Vector3(0, 52, 0));
                    StepMarkers();
                    bool startsInside = CrateJumpCheck.CapsuleDepth(m, pc.GlobalPosition) > 0;
                    StepPc();
                    float d = CrateJumpCheck.CapsuleDepth(m, pc.GlobalPosition);
                    var cur = CrateJumpCheck.BoxLocal(m, pc.GlobalPosition + new Vector3(0, 52, 0));
                    if (startsInside) { if (d > CrateJumpCheck.MaxDepth) movedInto++; }
                    else if (d > CrateJumpCheck.MaxDepth)
                    {
                        leaked = true; leaks++;
                        fails.Add($"{xblock} box {m.Entity?.ModelName} {m.Name} at ({m.PosBase.X:F0}, {m.PosBase.Y:F0}, {m.PosBase.Z:F0}) azimuth {a}: the capsule went {d:F1} into the box (frame {f}, {before} -> {cur}, half size {h}, {pc.State})");
                    }
                    if (Math.Abs(cur.X) < h.X + 60 && Math.Abs(cur.Y) < h.Y + 60 && Math.Abs(cur.Z) < h.Z + 60) reachedE = true;
                    if (trace && a == 0) GD.Print($"box trace {f} ({cur.X:F1},{cur.Y:F1},{cur.Z:F1}) {pc.State} grounded {pc.Grounded} depth {d:F2}");
                }
            }
            if (reachedE) reached++;
        }
        GD.Print($"wall jump census {xblock}: {count} breakable boxes, {runs} runs, {reached} boxes reached, {leaks} leaks, {movedInto} frames a box moved into the pc");
    }

    void Step()
    {
        StepMarkers();
        StepPc();
    }

    void StepMarkers()
    {
        clockMs += Dt * 1000;
        markers?.UpdateOnce(++frame, (long)clockMs, unchecked((int)(long)clockMs));   // the markers first (MarkerStep), the boxes follow
    }

    void StepPc()
    {
        step.Invoke(pc, new object[] { (double)Dt });
        pc.Anim.Advance(Dt);
    }
}
