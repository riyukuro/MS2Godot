using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/effect_skin_follow.tscn, game data) that EffectInstance draws a skinned effect mesh on its
/// bones' animation. The client rebuilds each skinned mesh's bone matrices from the bones' live world transforms every update
/// (NiSkinningMeshModifier.cpp:781-785, :853-912; NiCalculateBoneMatricesKernel.cpp:43-50), so a vertex follows the nodes it is
/// weighted to. The air taxi's departure (EFFECT_AIRTAXI_CASH and EFFECT_AIRTAXI_MESO: etc/helicopter/
/// eff_co_obj_helicopter_a01 and a02) has its body and both rotors as skinned meshes on three keyed nodes: Dummy01 carries the
/// body (a01 flies it off, a02 brings it down), Dummy02 spins the main rotor, Dummy03 the tail rotor. Over the sequence, as drawn:
/// - the body's vertices move (their centre goes far) and keep their shape (distances between them hold);
/// - each rotor's vertices turn about their centre between two times of one spin, and the rotor stays on the body (its centre
///   keeps its distance to the body's centre).
/// Drawn = the surface's vertex skinned through the mesh's Skeleton3D and Skin (pose of the bind's bone x bind, summed by the
/// surface's weights), or the mesh's own transform when it has no skin. Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits
/// with 0 when all hold, else 1.
/// </summary>
public partial class EffectSkinFollowCheck : Node3D
{
    const string Archive = "Resource/Model/Effect";
    static readonly string[] Nifs =
    {
        "etc/helicopter/eff_co_obj_helicopter_a01.nif",
        "etc/helicopter/eff_co_obj_helicopter_a02.nif",
    };

    public override void _Ready()
    {
        var fails = new List<string>();
        var packs = PackSet.Shared(Settings.DataDir);
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        var builder = new ModelBuilder(spec, packs) { TextureArchives = new[] { ModelBuilder.TextureArchive, Archive } };
        foreach (var nif in Nifs)
        {
            try { Check(nif); }
            catch (Exception e) { fails.Add($"{nif}: {e.GetType().Name} {e.Message}"); }
        }
        try { CheckPosed("pet/eff_pettrap_a01_keep_01.nif"); }
        catch (Exception e) { fails.Add($"pet trap: {e.GetType().Name} {e.Message}"); }
        foreach (var f in fails) GD.PrintErr("effect skin follow: FAIL " + f);
        GD.Print(fails.Count == 0 ? "effect skin follow: ok" : $"effect skin follow: {fails.Count} FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);

        void Check(string nif)
        {
            var file = NifFile.Load(spec, packs.Read(Archive, nif));
            var sc = EffectScene.Load(file);
            var bones = ModelData.Load(file, keepCulledSubtrees: true, keepMasterParticles: true).Bones;
            var skinned = sc.Meshes.Where(m => m.Mesh.Skinned).ToList();
            if (skinned.Count == 0) { fails.Add($"{nif}: no skinned mesh"); return; }
            var fx = new EffectInstance(sc, builder, (float)sc.Duration, 1);
            AddChild(fx);
            fx.FileSpace = Transform3D.Identity;
            var z = fx.GetChild<Node3D>(0);
            // each skinned mesh's drawn MeshInstance3D and its vertices grouped by the node their largest weight is on
            var parts = new Dictionary<string, List<(MeshInstance3D mi, int v)>>();
            foreach (var em in skinned)
            {
                var mi = Find(z, (em.Mesh.Name ?? "mesh").Replace(':', '_'));   // a node name has no ":" (Godot turns it into "_")
                if (mi == null) { fails.Add($"{nif}: no drawn {em.Mesh.Name}"); continue; }
                var m = em.Mesh;
                for (int v = 0; v < m.Positions.Length / 3; v++)
                {
                    int best = 0;
                    for (int j = 1; j < 4; j++) if (m.Weights[v * 4 + j] > m.Weights[v * 4 + best]) best = j;
                    string node = bones[m.Joints[v * 4 + best]].FileName;
                    if (!parts.TryGetValue(node, out var l)) parts[node] = l = new();
                    l.Add((mi, v));
                }
            }
            foreach (var need in new[] { "Dummy01", "Dummy02", "Dummy03" })
                if (!parts.ContainsKey(need)) fails.Add($"{nif}: no vertex weighted to {need}");
            if (!parts.ContainsKey("Dummy01") || !parts.ContainsKey("Dummy02") || !parts.ContainsKey("Dummy03")) { fx.QueueFree(); return; }

            double at = 0;
            Dictionary<string, Vector3[]> Sample(double t)
            {
                while (at < t - 1e-6) { double d = Math.Min(1.0 / 30, t - at); fx._Process(d); at += d; }
                var inv = z.GlobalTransform.AffineInverse();
                return parts.ToDictionary(p => p.Key, p => p.Value.Select(x => inv * Drawn(x.mi, x.v)).ToArray());
            }
            // Dummy02 turns once in 0.667 s and Dummy03 in 0.333 s (LOOP); Dummy01 keys the flight to 2.333 s (CLAMP)
            var a = Sample(0.04);
            var b = Sample(0.10);
            var c = Sample(2.3);
            var body0 = Centre(a["Dummy01"]);
            var body1 = Centre(c["Dummy01"]);
            float moved = (body1 - body0).Length();
            float shape = MaxDistanceChange(a["Dummy01"], c["Dummy01"]);
            GD.Print($"effect skin follow: {nif}: body centre {body0} -> {body1} (moved {moved:F1}), shape change {shape:F2}");
            if (moved < 100f) fails.Add($"{nif}: the body moved {moved:F1} by 2.3 s, want over 100");
            if (shape > 1f) fails.Add($"{nif}: the body's shape changed by {shape:F2}");
            foreach (var rotor in new[] { "Dummy02", "Dummy03" })
            {
                float turn = Turn(a[rotor], b[rotor]);
                float d0 = (Centre(a[rotor]) - body0).Length(), d1 = (Centre(c[rotor]) - body1).Length();
                GD.Print($"effect skin follow: {nif}: {rotor} turned {turn:F1} deg in 0.06 s; centre to body {d0:F1} -> {d1:F1}");
                if (turn < 10f) fails.Add($"{nif}: {rotor}'s vertices turned {turn:F1} deg from 0.04 to 0.10 s, want over 10");
                if (Mathf.Abs(d1 - d0) > 1f) fails.Add($"{nif}: {rotor} left the body ({d0:F1} -> {d1:F1})");
            }
            fx.QueueFree();
        }

        // a skin whose still bones put some vertices away from the held place (the pet trap's cage: Dummy02 10.2 off the
        // first bone's pose) is drawn on its bones: a vertex drawn through its own bones differs from it drawn through the
        // first bone's bind alone
        void CheckPosed(string nif)
        {
            var sc = EffectScene.Load(NifFile.Load(spec, packs.Read(Archive, nif)));
            var fx = new EffectInstance(sc, builder, (float)sc.Duration, 1);
            AddChild(fx);
            fx.FileSpace = Transform3D.Identity;
            fx._Process(1.0 / 30);
            var z = fx.GetChild<Node3D>(0);
            float worst = 0;
            int posed = 0;
            foreach (var em in sc.Meshes.Where(m => m.Mesh.Skinned && m.SkinPosed))
            {
                posed++;
                var mi = Find(z, (em.Mesh.Name ?? "mesh").Replace(':', '_'));
                if (mi?.Skin == null || mi.GetNodeOrNull<Skeleton3D>(mi.Skeleton) is not { } skel) { fails.Add($"{nif}: {em.Mesh.Name} is not drawn on its bones"); continue; }
                var arr = mi.Mesh.SurfaceGetArrays(0);
                var pos = (Vector3[])arr[(int)Mesh.ArrayType.Vertex];
                var first = skel.GlobalTransform * skel.GetBoneGlobalPose(mi.Skin.GetBindBone(0)) * mi.Skin.GetBindPose(0);
                for (int v = 0; v < pos.Length; v++) worst = Math.Max(worst, Drawn(mi, v).DistanceTo(first * pos[v]));
            }
            GD.Print($"effect skin follow: {nif}: {posed} posed skins, farthest vertex {worst:F1} from the first bone's pose");
            if (posed == 0) fails.Add($"{nif}: no posed skin");
            if (worst < 5f) fails.Add($"{nif}: drawn at the first bone's pose (farthest {worst:F1}), want its own bones");
            fx.QueueFree();
        }
    }

    static MeshInstance3D Find(Node root, string name)
    {
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            if (n is MeshInstance3D m && m.Name.ToString() == name) return m;
            for (int i = 0; i < n.GetChildCount(); i++) stack.Push(n.GetChild(i));
        }
        return null;
    }

    /// <summary>Vertex v of mi's surface 0 where it draws (world space).</summary>
    static Vector3 Drawn(MeshInstance3D mi, int v)
    {
        var arr = mi.Mesh.SurfaceGetArrays(0);
        var p = ((Vector3[])arr[(int)Mesh.ArrayType.Vertex])[v];
        if (mi.Skin == null || mi.GetNodeOrNull<Skeleton3D>(mi.Skeleton) is not { } skel) return mi.GlobalTransform * p;
        var jb = (int[])arr[(int)Mesh.ArrayType.Bones];
        var wt = (float[])arr[(int)Mesh.ArrayType.Weights];
        var sum = Vector3.Zero;
        for (int j = 0; j < 4; j++)
        {
            float w = wt[v * 4 + j];
            if (w == 0) continue;
            int bind = jb[v * 4 + j];
            int bone = mi.Skin.GetBindBone(bind);
            if (bone < 0) bone = skel.FindBone(mi.Skin.GetBindName(bind));
            sum += w * (skel.GetBoneGlobalPose(bone) * mi.Skin.GetBindPose(bind) * p);
        }
        return skel.GlobalTransform * sum;
    }

    static Vector3 Centre(Vector3[] p)
    {
        var s = Vector3.Zero;
        foreach (var v in p) s += v;
        return s / p.Length;
    }

    /// <summary>The largest change of a distance between two vertices (a sample of pairs).</summary>
    static float MaxDistanceChange(Vector3[] a, Vector3[] b)
    {
        float worst = 0;
        int step = Math.Max(1, a.Length / 64);
        for (int i = 0; i < a.Length; i += step)
            for (int j = i + step; j < a.Length; j += step)
                worst = Math.Max(worst, Mathf.Abs(a[i].DistanceTo(a[j]) - b[i].DistanceTo(b[j])));
        return worst;
    }

    /// <summary>The largest angle (degrees) one vertex turned about its group's centre, over vertices away from the centre.</summary>
    static float Turn(Vector3[] a, Vector3[] b)
    {
        var ca = Centre(a); var cb = Centre(b);
        float far = a.Max(v => v.DistanceTo(ca));
        float best = 0;
        for (int i = 0; i < a.Length; i++)
        {
            var u = a[i] - ca; var w = b[i] - cb;
            if (u.Length() < far * 0.5f || w.Length() < far * 0.5f) continue;
            best = Math.Max(best, Mathf.RadToDeg(u.AngleTo(w)));
        }
        return best;
    }
}
