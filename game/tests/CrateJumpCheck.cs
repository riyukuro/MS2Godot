using System;
using System.Collections.Generic;
using System.Reflection;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui;
using Ms2Godot.Movement;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/crate_jump.tscn): the own pc jumping onto and around Tria's floating crate (el_move_woodbox_B04_
/// at (-1517, 5305, 3437), a field breakable that bobs 10 up and down over 1 s). A field breakable's NIF PhysX meshes never
/// reach the scene (PropService.cpp:455-458 makes the NIF prop only for a PhysXProp model; BreakableObjects.NifPhysX): its
/// one collider is CBreakableObject's ShapeDimensions box (MakeNxBoxController, breakableobject.cpp:656-705), moved with the
/// marker (:435-444). The field is built the way Field builds it, the markers attached and stepped every frame (MarkerStep)
/// and the box kept by world/FieldBreakables. 17 azimuths at two frame rates, 6 jumps each toward the crate.
/// Quits with 0 when no capsule sphere ever goes more than <see cref="MaxDepth"/> into the box and enough sequences stood on
/// the box top (<see cref="MinStood"/>), else 1. Needs MS2_DATA.
/// </summary>
public partial class CrateJumpCheck : Node3D
{
    const string CrateModel = "el_move_woodbox_B04_";
    static readonly Vector2 CrateAt = new(-1517, 5305);
    /// <summary>The deepest a capsule sphere may go into the box: the controller keeps a skin of 1 and the box moves up by
    /// 10 / 60 per 1/60 s frame before the pc's own move.</summary>
    internal const float MaxDepth = 3f;
    const int MinStood = 20;

    readonly NxController.FaceGrids faceGrids = new();
    readonly List<string> fails = new();
    Player pc;
    MethodInfo step;
    FieldBuilder fb;
    PackSet packs;
    IEnumerator<int> build;
    FieldMap map;
    BreakableObjects markers;
    World.FieldBreakables boxes;
    BreakableObjects.Marker crate;
    float dt = 1f / 144;
    double clockMs;
    ulong frame;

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
        map.Entities.RemoveAll(e => Math.Abs(e.Position.X - CrateAt.X) > 1500 || Math.Abs(e.Position.Y - CrateAt.Y) > 1500);
        FieldEntity entity = map.Entities.Find(e => e.ModelName == CrateModel && Math.Abs(e.Position.X - CrateAt.X) < 1 && Math.Abs(e.Position.Y - CrateAt.Y) < 1);
        if (entity == null) throw new Exception("no crate");
        markers = new BreakableObjects { Pick = _ => 0 };
        markers.AttachField(map.Entities);
        crate = markers.Find(entity.Raw?.Id);
        if (crate == null || !crate.HasBox || !crate.Moves) throw new Exception($"the crate has no moving box marker ({crate?.HasBox}, {crate?.Moves})");
        pc.Platforms = markers;
        fb = new FieldBuilder(packs, AssetIndex.For(packs), builder);
        build = fb.BuildSteps(map).GetEnumerator();
    }

    int wait;
    public override void _Process(double delta)
    {
        try
        {
            if (build != null)
            {
                for (int i = 0; i < 400 && build != null; i++) if (!build.MoveNext()) { build = null; }
                if (build != null) return;
                AddChild(fb.World);
                boxes = new World.FieldBreakables(markers, fb.BreakableMeshDraws, fb.BreakableFadeDraws, fb.Colliders);
                AddChild(boxes.Fader);
                wait = 3;
                return;
            }
            if (--wait > 0) return;
            Run();
        }
        catch (Exception e) { fails.Add($"{e.InnerException ?? e}"); }
        SetProcess(false);
        boxes?.Detach();
        GD.Print($"crate jump: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    /// <summary>A Godot point in the marker box's own space (MS2 axes, the box centre at the origin, turned back by the
    /// marker's rotation z, the box's only turn: MakeNxBoxController's rotZ, breakableobject.cpp:690).</summary>
    internal static Vector3 BoxLocal(BreakableObjects.Marker m, Vector3 g)
    {
        var c = m.BoxCenter;
        float x = g.X - (float)c.X, y = -g.Z - (float)c.Y, z = g.Y - (float)c.Z;
        float r = -Mathf.DegToRad((float)m.Rotation.Z), cs = MathF.Cos(r), sn = MathF.Sin(r);
        return new Vector3(x * cs - y * sn, x * sn + y * cs, z);
    }

    /// <summary>How far the sphere at the Godot point goes into the marker's box (negative: clear of it).</summary>
    internal static float BoxDepth(BreakableObjects.Marker m, Vector3 g, float radius)
    {
        var p = BoxLocal(m, g);
        var h = HalfSize(m);
        var q = new Vector3(Math.Abs(p.X) - h.X, Math.Abs(p.Y) - h.Y, Math.Abs(p.Z) - h.Z);
        var outside = new Vector3(Math.Max(q.X, 0), Math.Max(q.Y, 0), Math.Max(q.Z, 0)).Length();
        float inside = Math.Min(Math.Max(q.X, Math.Max(q.Y, q.Z)), 0);
        return radius - (outside + inside);
    }

    /// <summary>The deepest of the pc capsule's spheres (feet, middle, head) into the marker's box, the pc's feet at the Godot point.</summary>
    internal static float CapsuleDepth(BreakableObjects.Marker m, Vector3 feet)
    {
        float r = MoveConfig.Radius, half = MoveConfig.Height / 2;
        return Math.Max(BoxDepth(m, feet + new Vector3(0, r, 0), r),
                        Math.Max(BoxDepth(m, feet + new Vector3(0, half, 0), r), BoxDepth(m, feet + new Vector3(0, 2 * half - r, 0), r)));
    }

    internal static Vector3 HalfSize(BreakableObjects.Marker m) => new Vector3((float)m.Size.X, (float)m.Size.Y, (float)m.Size.Z) * 0.5f;

    float worst = float.MinValue;
    int deepFrames;
    bool stood;
    void Steps(float secs, Vector2 input, bool jump, string tag)
    {
        pc.Input2 = input;
        pc.JumpHeld = jump;
        float half = MoveConfig.Height / 2;
        var h = HalfSize(crate);
        for (float t = 0; t < secs; t += dt)
        {
            clockMs += dt * 1000;
            markers.UpdateOnce(++frame, (long)clockMs, unchecked((int)(long)clockMs));   // the markers first (MarkerStep), the box follows
            var before = pc.GlobalPosition;
            step.Invoke(pc, new object[] { (double)dt });
            pc.Anim.Advance(dt);
            var feet = pc.GlobalPosition;
            float d = CapsuleDepth(crate, feet);
            if (d > MaxDepth && deepFrames++ == 0)
                GD.Print($"crate jump: {d:F1} into the box at {BoxLocal(crate, before + new Vector3(0, half, 0))} -> {BoxLocal(crate, feet + new Vector3(0, half, 0))} ({tag}, {pc.State}) dt {dt}");
            worst = Math.Max(worst, d);
            var lf = BoxLocal(crate, feet);
            if (pc.Grounded && Math.Abs(lf.X) < h.X && Math.Abs(lf.Y) < h.Y && Math.Abs(lf.Z - h.Z) < 2) stood = true;
        }
    }

    void Run()
    {
        int sequences = 0, stoodOn = 0;
        float reach = 200;
        foreach (var d in new[] { 1f / 144, 1f / 60 })
        {
            dt = d;
            for (int a = 0; a < 360; a += 22)
            {
                double ang = a * Math.PI / 180;
                var c = crate.PosBase;
                float x = (float)(c.X + reach * Math.Cos(ang)), y = (float)(c.Y + reach * Math.Sin(ang));
                var dir = new Vector2((float)c.X - x, (float)c.Y - y).Normalized();
                var w = FieldBuilder.ToGodotPoint(new Vec3(dir.X, dir.Y, 0)).Normalized();
                var input = new Vector2(w.X, -w.Z);
                pc.EnterIdleOrFall(true);
                pc.GlobalPosition = FieldBuilder.ToGodotPoint(new Vec3(x, y, c.Z + 150));
                pc.ResetMotion();
                deepFrames = 0;
                stood = false;
                Steps(1.5f, Vector2.Zero, false, "settle");
                for (int k = 0; k < 6; k++) Steps(0.7f, input, true, $"jump {k}");
                Steps(2.2f, Vector2.Zero, false, "rest");
                sequences++;
                if (stood) stoodOn++;
                if (deepFrames > 0) fails.Add($"dt 1/{Mathf.RoundToInt(1 / d)} from azimuth {a}: {deepFrames} frames with the capsule more than {MaxDepth} into the crate box");
            }
        }
        GD.Print($"crate jump: {stoodOn} of {sequences} sequences stood on the crate box top, deepest {worst:F2} into it");
        if (stoodOn < MinStood) fails.Add($"only {stoodOn} of {sequences} sequences stood on the crate box top, at least {MinStood} must");
    }
}
