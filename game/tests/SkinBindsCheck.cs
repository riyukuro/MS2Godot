using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/skin_binds.tscn) that a character's skins bind only the bones their vertices are weighted to
/// (ModelBuilder.SkinOf, EquipApplier's item skins, <see cref="SkinJointMap"/>), and that this moves no vertex.
/// <list type="bullet">
/// <item>the worn player look (body and equipment): every skin has exactly one bind per distinct bone its drawn vertices have
/// a nonzero weight on (one bind when none), never a bind for every bone of the model;</item>
/// <item>the bare body held at idle_a 0.4 s: every vertex skinned through the drawn surface (its joints and the skin's binds)
/// lands bit for bit where the full skin puts it, a bind per model bone with the file's joints
/// (pose of the joint's bone x <see cref="ModelBuilder.BindOf"/>, summed by the surface's weight, which matches the file's to
/// its 16-bit step).</item>
/// </list>
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when it holds, else 1.
/// </summary>
public partial class SkinBindsCheck : Node3D
{
    public override async void _Ready()
    {
        var fails = new List<string>();
        try { await Run(fails); }
        catch (Exception e) { fails.Add(e.ToString()); }
        GD.Print($"skin binds: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails.Take(40)))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async System.Threading.Tasks.Task Run(List<string> fails)
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var (visual, _, md, bodyDir) = Look.PlayerLook.Build(builder, packs);
        AddChild(visual);
        await Settle();

        // the worn look: one bind per weighted bone
        int skins = 0, binds = 0, used = 0;
        var skel = visual.GetNode<Skeleton3D>("Model/" + ModelBuilder.SkeletonName);
        foreach (var mi in skel.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>())
        {
            if (mi.Skin == null || mi.Mesh is not ArrayMesh am) continue;
            var want = new HashSet<int>();
            for (int si = 0; si < am.GetSurfaceCount(); si++)
            {
                var arr = am.SurfaceGetArrays(si);
                if (arr[(int)Mesh.ArrayType.Bones].VariantType == Variant.Type.Nil) continue;
                var bones = arr[(int)Mesh.ArrayType.Bones].AsInt32Array();
                var weights = arr[(int)Mesh.ArrayType.Weights].AsFloat32Array();
                for (int i = 0; i < bones.Length && i < weights.Length; i++)
                    if (weights[i] != 0) want.Add(bones[i]);
            }
            int n = mi.Skin.GetBindCount();
            skins++; binds += n; used += Math.Max(1, want.Count);
            if (n != Math.Max(1, want.Count))
                fails.Add($"{mi.GetPath()}: {n} binds, its vertices are weighted to {want.Count} bones");
            else if (want.Count > 0 && want.Max() >= n)
                fails.Add($"{mi.GetPath()}: a joint {want.Max()} past its {n} binds");
            for (int j = 0; j < n; j++)
                if (mi.Skin.GetBindBone(j) < 0 || mi.Skin.GetBindBone(j) >= skel.GetBoneCount())
                    fails.Add($"{mi.GetPath()}: bind {j} has bone {mi.Skin.GetBindBone(j)} of {skel.GetBoneCount()}");
        }
        GD.Print($"skin binds: worn look {skins} skins, {binds} binds, {used} weighted bones, {skel.GetBoneCount()} skeleton bones");
        if (skins == 0) fails.Add("the worn look has no skinned mesh");
        visual.Free();

        // the bare body, posed: the drawn skinning equals the full skin's, vertex for vertex
        var v = builder.Build(md, "Bare");
        AddChild(v);
        var player = v.GetNode<AnimationPlayer>("Model/AnimationPlayer");
        player.GetAnimationLibrary("").AddAnimation("idle", ModelBuilder.BuildAnimation(builder.LoadKf($"{bodyDir}/idle_a.kf"), md));
        player.Play("idle");
        player.Seek(0.4, true);
        player.Pause();
        await Settle();
        var bare = v.GetNode<Skeleton3D>("Model/" + ModelBuilder.SkeletonName);
        int verts = 0, meshes = 0, moved = 0;
        double worst = 0;
        for (int c = 0; c < bare.GetChildCount(); c++)
        {
            if (bare.GetChild(c) is not MeshInstance3D mi || mi.Skin == null || mi.Mesh is not ArrayMesh am) continue;
            int k = (int)mi.GetMeta(ModelBuilder.MeshIndexMeta);
            var m = md.Meshes[k];
            if (m.Joints == null || m.Weights == null || am.GetSurfaceCount() != 1) continue;
            var arr = am.SurfaceGetArrays(0);
            var pos = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var bones = arr[(int)Mesh.ArrayType.Bones].AsInt32Array();
            var weights = arr[(int)Mesh.ArrayType.Weights].AsFloat32Array();
            if (pos.Length * 4 != m.Joints.Length || bones.Length != m.Joints.Length)
            {
                fails.Add($"{m.Name}: {pos.Length} drawn vertices, {bones.Length} joints, the file has {m.Joints.Length / 4}");
                continue;
            }
            var drawn = new Transform3D[mi.Skin.GetBindCount()];
            for (int j = 0; j < drawn.Length; j++) drawn[j] = bare.GetBoneGlobalPose(mi.Skin.GetBindBone(j)) * mi.Skin.GetBindPose(j);
            var full = new Transform3D[md.Bones.Count];
            for (int b = 0; b < full.Length; b++) full[b] = bare.GetBoneGlobalPose(b) * ModelBuilder.BindOf(md, m, b);
            meshes++;
            for (int i = 0; i < pos.Length; i++)
            {
                Vector3 a = Vector3.Zero, f = Vector3.Zero;
                for (int s = 0; s < 4; s++)
                {
                    int x = i * 4 + s;
                    // the surface keeps weights as 16-bit unorm, with or without the compact joints
                    if (Math.Abs(weights[x] - m.Weights[x]) > 1.0 / 65535 || (weights[x] == 0) != (m.Weights[x] == 0))
                    { fails.Add($"{m.Name} vertex {i}: weight {weights[x]}, the file has {m.Weights[x]}"); break; }
                    if (weights[x] == 0) continue;
                    a += drawn[bones[x]] * pos[i] * weights[x];
                    f += full[m.Joints[x]] * pos[i] * weights[x];
                }
                verts++;
                double d = a.DistanceTo(f);
                if (d > worst) worst = d;
                if (a != f && moved++ < 5) fails.Add($"{m.Name} vertex {i}: drawn at {a}, the full skin puts it at {f}");
            }
        }
        GD.Print($"skin binds: bare body posed {meshes} meshes, {verts} vertices, {moved} moved, worst {worst}");
        if (meshes == 0) fails.Add("the bare body has no skinned mesh to compare");
        if (bare.GetBoneGlobalPose(bare.FindBone("Bip01 Head")).Origin.DistanceTo(bare.GetBoneGlobalRest(bare.FindBone("Bip01 Head")).Origin) < 0.01f)
            fails.Add("idle_a at 0.4 s leaves the head bone at its rest: the posed case checks nothing");
        v.Free();
    }

    async System.Threading.Tasks.Task Settle()
    {
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }
}
