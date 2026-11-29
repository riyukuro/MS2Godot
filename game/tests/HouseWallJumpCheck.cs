using System;
using System.Collections.Generic;
using System.Reflection;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2Godot.Movement;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/house_wall_jump.tscn): the own pc jumping at a Tria house wall. Tria's property house
/// (the one with the yellow house sign, tr_fi_struc_property_A01_ at (1800, -2400, 3450)) has one concave collision mesh. The pc
/// runs and jumps at its side from the porch slab and must never end inside the house's volume. The mesh is one-sided and its
/// walls lean by about 2 degrees: a move that grazes a wall stopped one skin short along the move (CharacterController.cpp:925-928),
/// which leaves skin x cos(angle) off the wall plane, too close for our sweeps, and the next sweep then began inside
/// the wall's front and passed it (NxController.MinGap). 17 azimuths (every 22 degrees) at two frame rates, 6 jumps each.
/// Quits with 0 when the capsule centre never gets inside and enough sequences reached the house (MinReached), else 1.
/// </summary>
public partial class HouseWallJumpCheck : Node3D
{
    readonly NxController.FaceGrids faceGrids = new();
    readonly List<string> fails = new();
    Player pc;
    MethodInfo step;
    int frames;
    FieldBuilder fb;
    Node3D world;
    float[][] tris;          // the house mesh's triangles in the entity's own space (Z up)
    Transform3D toLocal;     // Godot world -> the entity's own space
    Vector3 boundsMin, boundsMax;   // the house mesh's bounds in the entity's own space
    PackSet packs;
    IEnumerator<int> build;
    FieldMap map;
    float dt = 1f / 144;

    public override void _Ready()
    {
        packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        builder.TextureArchives = builder.TextureArchives.Prepend(ModelBuilder.ModelArchive).ToArray();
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
        map = FieldMap.Load(packs, new FlatLibrary(packs), "02000001_tw_tria");
        FieldEntity house = null;
        foreach (var e in map.Entities)
            if (e.ModelName == "tr_fi_struc_property_A01_" && Math.Abs(e.Position.X - 1800) < 1 && Math.Abs(e.Position.Y + 2400) < 1) house = e;
        if (house == null) throw new Exception("no house");
        map.Entities.RemoveAll(e => Math.Abs(e.Position.X - 1800) > 1500 || Math.Abs(e.Position.Y + 2400) > 1500);
        var (archive, entry) = AssetIndex.For(packs).Resolve(Ms2.Ui.FieldCollision.NifLlid(house));
        var nif = NifFile.Load(builder.Spec, packs.Read(archive, entry));
        var cms = PhysXCollision.Load(nif);
        var cm = cms[0];
        tris = new float[cm.Triangles.Length / 3][];
        for (int i = 0; i < tris.Length; i++)
        {
            tris[i] = new float[9];
            for (int k = 0; k < 3; k++)
                for (int c = 0; c < 3; c++) tris[i][k * 3 + c] = cm.Vertices[cm.Triangles[i * 3 + k] * 3 + c];
        }
        boundsMin = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        boundsMax = -boundsMin;
        foreach (var t in tris)
            for (int k = 0; k < 9; k += 3)
            {
                boundsMin = new Vector3(Math.Min(boundsMin.X, t[k]), Math.Min(boundsMin.Y, t[k + 1]), Math.Min(boundsMin.Z, t[k + 2]));
                boundsMax = new Vector3(Math.Max(boundsMax.X, t[k]), Math.Max(boundsMax.Y, t[k + 1]), Math.Max(boundsMax.Z, t[k + 2]));
            }
        toLocal = (ModelBuilder.ToGodot(house.Transform).AffineInverse()) * FieldBuilder.ZupToYup.AffineInverse();
        var toWorld = FieldBuilder.ZupToYup * ModelBuilder.ToGodot(house.Transform);
        GD.Print($"house wall jump: house to world {toWorld}");
        fb = new FieldBuilder(packs, AssetIndex.For(packs), builder);
        build = fb.BuildSteps(map).GetEnumerator();
    }

    /// <summary>Is the point inside the closed mesh: the parity of the triangles above it along +z.</summary>
    bool Inside(Vector3 godotPoint)
    {
        var p = toLocal * godotPoint;
        float px = p.X + 0.013f, py = p.Y + 0.0071f;
        int n = 0;
        foreach (var t in tris)
        {
            float d1 = Edge(t, 0, 3, px, py), d2 = Edge(t, 3, 6, px, py), d3 = Edge(t, 6, 0, px, py);
            if (!((d1 >= 0 && d2 >= 0 && d3 >= 0) || (d1 <= 0 && d2 <= 0 && d3 <= 0))) continue;
            float nx = (t[4] - t[1]) * (t[8] - t[2]) - (t[5] - t[2]) * (t[7] - t[1]);
            float ny = (t[5] - t[2]) * (t[6] - t[0]) - (t[3] - t[0]) * (t[8] - t[2]);
            float nz = (t[3] - t[0]) * (t[7] - t[1]) - (t[4] - t[1]) * (t[6] - t[0]);
            if (Math.Abs(nz) < 1e-9f) continue;
            float z = t[2] - (nx * (px - t[0]) + ny * (py - t[1])) / nz;
            if (z > p.Z) n++;
        }
        return (n & 1) == 1;
    }

    string Loc(Vector3 g) { var p = toLocal * (g + new Vector3(0, 52, 0)); return $"({p.X:F1},{p.Y:F1},{p.Z:F1})"; }

    static float Edge(float[] t, int a, int b, float px, float py) =>
        (t[b] - t[a]) * (py - t[a + 1]) - (t[b + 1] - t[a + 1]) * (px - t[a]);

    int wait;
    public override void _Process(double delta)
    {
        try
        {
            if (build != null)
            {
                for (int i = 0; i < 400 && build != null; i++) if (!build.MoveNext()) { build = null; }
                if (build != null) return;
                world = fb.World;
                AddChild(world);
                wait = 3;
                return;
            }
            if (--wait > 0) return;
            Run();
        }
        catch (Exception e) { fails.Add($"{e.InnerException ?? e}"); }
        SetProcess(false);
        GD.Print($"house wall jump: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    int insideFrames;
    bool reachedHouse;
    /// <summary>The least number of the sequences that must come within ReachMargin of the house's bounds: a run that stops
    /// short of the house (a spawn that falls, a blocked porch) would pass without ever testing the wall.</summary>
    const int MinReached = 28;
    const float ReachMargin = 60;
    bool Near(Vector3 godotPoint)
    {
        var p = toLocal * godotPoint;
        return p.X > boundsMin.X - ReachMargin && p.X < boundsMax.X + ReachMargin && p.Y > boundsMin.Y - ReachMargin
            && p.Y < boundsMax.Y + ReachMargin && p.Z > boundsMin.Z - ReachMargin && p.Z < boundsMax.Z + ReachMargin;
    }
    void Steps(float secs, Vector2 input, bool jump, string tag)
    {
        pc.Input2 = input;
        pc.JumpHeld = jump;
        for (float t = 0; t < secs; t += dt)
        {
            var before = pc.GlobalPosition;
            step.Invoke(pc, new object[] { (double)dt });
            pc.Anim.Advance(dt);
            if (!reachedHouse && Near(pc.GlobalPosition + new Vector3(0, 52, 0))) reachedHouse = true;
            if (Inside(pc.GlobalPosition + new Vector3(0, 52, 0))) { insideFrames++; if (insideFrames == 1) GD.Print($"house wall jump: inside {Loc(before)} -> {Loc(pc.GlobalPosition)} ({tag}, {pc.State}) dt {dt}"); }
        }
    }

    void Run()
    {
        int sequences = 0, reached = 0;
        foreach (var d in new[] { 1f / 144, 1f / 60 })
        {
            dt = d;
            for (int a = 0; a < 360; a += 22)
            {
                double ang = a * Math.PI / 180;
                float x = (float)(1800 + 330 * Math.Cos(ang)), y = (float)(-2400 + 330 * Math.Sin(ang));
                var dir = new Vector2(1800 - x, -2400 - y).Normalized();
                // MS2 world direction -> input (camera yaw 0: forward = -z, right = +x)
                var w = FieldBuilder.ToGodotPoint(new Vec3(dir.X, dir.Y, 0)).Normalized();
                var input = new Vector2(w.X, -w.Z);
                pc.EnterIdleOrFall(true);
                pc.GlobalPosition = FieldBuilder.ToGodotPoint(new Vec3(x, y, 3470));
                pc.ResetMotion();
                insideFrames = 0;
                reachedHouse = false;
                Steps(0.3f, Vector2.Zero, false, "settle");
                for (int k = 0; k < 6; k++) Steps(0.7f, input, true, $"jump {k}");
                Steps(0.4f, Vector2.Zero, false, "rest");
                sequences++;
                if (reachedHouse) reached++;
                if (insideFrames > 0) fails.Add($"dt 1/{Mathf.RoundToInt(1 / d)} from azimuth {a}: {insideFrames} frames with the capsule centre inside the house");
            }
        }
        GD.Print($"house wall jump: {reached} of {sequences} sequences came within {ReachMargin} of the house");
        if (reached < MinReached) fails.Add($"only {reached} of {sequences} sequences came within {ReachMargin} of the house, at least {MinReached} must");
    }
}
