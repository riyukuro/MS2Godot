using System;
using System.Collections.Generic;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.Model;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2Godot.World;
using N = System.Numerics;

namespace Ms2Godot.Tests;

/// <summary>
/// Check (res://tests/furniture_bone.tscn) of the furniture bone a seated PC is put on (StateUseFurniture::vfunc_3,
/// stateusefurnituredata.cpp:230-241, <see cref="FieldCubes.FurnitureBone"/>) for actor-preset function cubes, whose
/// preset KfmAsset is an asset catalog id ("urn:llid:..."): on the house map (62000000_UGC) as Field builds it, with the
/// field's actor spawner bound (<see cref="FieldCubes.BindSpawner"/>), each cube placed on the floor is drawn (an actor
/// node), its <c>firstPCBone</c> is found, finite and orthonormal; turned 90, 180 and 270 degrees the actor node is the
/// one placed (the rotate turns the same entity) and the bone's offset from the cube and its rotation turn with it; placed on another cell the offset is the same. 50400040 (a game table, bone
/// Ride_A, about 79 off the cube) and 50400322 (the pink bean dancer, the scene root). Needs MS2_DATA and MS2_NIFXML (or
/// local.cfg). Quits with 0 when every check holds, else 1.
/// </summary>
public partial class FurnitureBoneCheck : Node3D
{
    const string MapName = "62000000_UGC";
    const float PosTol = 0.5f, RotTol = 0.001f;
    static readonly (int Item, float MinOffset)[] Cases = { (50400040, 50f), (50400322, -1f) };

    readonly List<string> fails = new();
    readonly List<(string Name, Action Act, Action Verify)> steps = new();
    FieldBuilder fb;
    CubeCellMap cells;
    FieldCubes cubes;
    int step = -1, wait;
    // a step that waits on time, not frames (a turn's 200 ms)
    ulong settleAt;

    static bool Exists(int id) => true;

    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var flats = new FlatLibrary(packs);
        var map = FieldMap.Load(packs, flats, MapName);
        var assets = AssetIndex.For(packs);
        fb = new FieldBuilder(packs, assets, builder) { IndexCubes = true };
        foreach (var _ in fb.BuildSteps(map)) { }
        AddChild(fb.World);
        cells = Movement.CubeGrid.From(map).Cells;
        cells.InstallObjectOf = Net.LiveSession.InstallObjectOf;
        AddChild(cubes = new FieldCubes(fb, cells, flats, Net.LiveSession.ItemDataOf));
        var people = new Node3D { Name = "Characters" };
        AddChild(people);
        cubes.BindSpawner(new FieldNpcs(packs, assets, builder), people);
        foreach (var (item, min) in Cases) Steps(item, min);
    }

    void Steps(int item, float minOffset)
    {
        int at = CubeCell.Key(-5, -5, 1), other = CubeCell.Key(-10, -8, 1);
        N.Vector3 rel0 = default;
        N.Matrix4x4 rot0 = default;
        Node3D actor0 = null;
        steps.Add(($"{item} place", () => cells.Place(at, new CubeItemInfo { ItemId = item }, Exists, 0), () =>
        {
            actor0 = cubes.NodeAt(at);
            if (!Bone(item, at, out var rel, out var rot)) return;
            rel0 = rel;
            rot0 = rot;
            if (minOffset > 0) Expect(rel.Length() > minOffset, $"{item}: bone offset {rel} off the cube root, want over {minOffset}");
            ExpectActorPicked(item, -5, -5);
        }));
        foreach (float deg in new[] { 90f, 180f, 270f })
        {
            float d = deg;
            // the drawn actor turns to the answer over 200 ms (CubeTurns, CCubeMotionManager::AddRotate): read it after that
            steps.Add(($"{item} turn {d}", () => { cells.Rotate(at, d); settleAt = Time.GetTicksMsec() + 300; }, () =>
            {
                // FUN_1410c2840 turns the cube's own entity (CCubeMotionManager::AddRotate on its id): the actor is not made again
                var now = cubes.NodeAt(at);
                Expect(now != null && ReferenceEquals(now, actor0), $"{item} turned {d}: the same actor node (placed one {(actor0 != null && IsInstanceValid(actor0) ? "kept" : "freed")})");
                if (!Bone(item, at, out var rel, out var rot)) return;
                var turn = N.Matrix4x4.CreateRotationZ(d * MathF.PI / 180f);
                var want = N.Vector3.Transform(rel0, turn);
                Expect(N.Vector3.Distance(rel, want) < PosTol, $"{item} turned {d}: offset {rel}, want {want}");
                Expect(RotErr(rot, rot0 * turn) < RotTol, $"{item} turned {d}: rotation off by {RotErr(rot, rot0 * turn):F4}");
            }));
        }
        steps.Add(($"{item} move", () => { cells.RemoveCube(at, keep: false); cells.Place(other, new CubeItemInfo { ItemId = item }, Exists, 0); }, () =>
        {
            if (!Bone(item, other, out var rel, out var rot)) return;
            Expect(N.Vector3.Distance(rel, rel0) < PosTol, $"{item} on another cell: offset {rel}, want {rel0}");
            Expect(RotErr(rot, rot0) < RotTol, $"{item} on another cell: rotation off by {RotErr(rot, rot0):F4}");
        }));
        steps.Add(($"{item} remove", () => cells.RemoveCube(other, keep: false), () => { }));
    }

    /// <summary>The cube's furniture bone, as the seated PC asks for it: drawn, found, finite and orthonormal; its offset
    /// from the cube's placement.</summary>
    bool Bone(int item, int key, out N.Vector3 rel, out N.Matrix4x4 rot)
    {
        rel = default;
        rot = default;
        FunctionCubes.Cube cube = null;
        foreach (var c in cells.Functions.All) if (c.CellKey == key) { cube = c; break; }
        if (cube == null) { fails.Add($"{item}: no function cube at {key}"); return false; }
        string bone = cube.Data?.FirstAnimation?.Bone ?? "";
        Expect(cubes.NodeAt(key) != null, $"{item}: drawn (node)");
        var find = cubes.FurnitureBone(cube.Id, bone, out var pos, out rot);
        if (find != UseFurnitureState.BoneFind.Found) { fails.Add($"{item}: bone '{bone}' {find}"); return false; }
        rel = pos - cube.Position;
        bool finite = float.IsFinite(pos.X) && float.IsFinite(pos.Y) && float.IsFinite(pos.Z);
        var r0 = new N.Vector3(rot[0, 0], rot[0, 1], rot[0, 2]);
        var r1 = new N.Vector3(rot[1, 0], rot[1, 1], rot[1, 2]);
        var r2 = new N.Vector3(rot[2, 0], rot[2, 1], rot[2, 2]);
        float det = N.Vector3.Dot(N.Vector3.Cross(r0, r1), r2);
        bool ortho = MathF.Abs(r0.Length() - 1) < RotTol && MathF.Abs(r1.Length() - 1) < RotTol && MathF.Abs(r2.Length() - 1) < RotTol
                     && MathF.Abs(N.Vector3.Dot(r0, r1)) < RotTol && MathF.Abs(N.Vector3.Dot(r1, r2)) < RotTol && MathF.Abs(det - 1) < RotTol;
        Expect(finite && ortho, $"{item}: bone '{bone}' finite {finite}, orthonormal {ortho} (det {det:F4})");
        GD.Print($"furniture bone: {item} '{bone}' at cube {cube.Position}: offset {rel}, rows {r0} {r1} {r2}");
        return true;
    }

    /// <summary>The construction guide's click pick (<see cref="FieldCubes.PickCubes"/>) straight down through the cell finds
    /// the actor's model: a record above the floor cube's (whose translate is the floor's top, z 0) on that cell, of a
    /// non-character material. Rays through the cell's middle and 40 off it.</summary>
    void ExpectActorPicked(int item, int cx, int cy)
    {
        string seen = "";
        foreach (var (dx, dy) in new[] { (0f, 0f), (40f, 0f), (-40f, 0f), (0f, 40f), (0f, -40f) })
        {
            var from = new Vector3(cx * CubeCell.Size + dx, 2000f, -(cy * CubeCell.Size + dy));
            var hits = cubes.PickCubes(from, Vector3.Down);
            foreach (var h in hits)
            {
                seen += $" ({h.MeshOrigin.X:0},{h.MeshOrigin.Y:0},{h.MeshOrigin.Z:0} type {h.MaterialKind})";
                if (MathF.Abs(h.MeshOrigin.X - cx * CubeCell.Size) < 76f && MathF.Abs(h.MeshOrigin.Y - cy * CubeCell.Size) < 76f
                    && h.MeshOrigin.Z > 75f && h.MaterialKind == 0)
                {
                    Expect(true, $"{item}: the click pick finds the actor's mesh at ({h.MeshOrigin.X:0},{h.MeshOrigin.Y:0},{h.MeshOrigin.Z:0})");
                    return;
                }
            }
        }
        fails.Add($"{item}: the click pick down through cell ({cx},{cy}) finds no mesh of the actor; records{seen}");
    }

    static float RotErr(in N.Matrix4x4 a, in N.Matrix4x4 b)
    {
        float e = 0;
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++) e = MathF.Max(e, MathF.Abs(a[i, j] - b[i, j]));
        return e;
    }

    public override void _Process(double delta)
    {
        if (wait > 0) { wait--; return; }
        if (settleAt != 0)
        {
            if (Time.GetTicksMsec() < settleAt) return;
            settleAt = 0;
        }
        if (step >= 0 && step < steps.Count)
        {
            try { steps[step].Verify(); }
            catch (Exception e) { fails.Add($"{steps[step].Name}: {e.InnerException ?? e}"); }
        }
        step++;
        if (step >= steps.Count) { Finish(); return; }
        GD.Print($"furniture bone: step {steps[step].Name}");
        try { steps[step].Act(); }
        catch (Exception e) { fails.Add($"{steps[step].Name}: {e.InnerException ?? e}"); }
        wait = 3;
    }

    void Expect(bool ok, string what)
    {
        if (!ok) fails.Add(what);
        else GD.Print($"furniture bone:   ok {what}");
    }

    void Finish()
    {
        SetProcess(false);
        GD.Print($"furniture bone: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
