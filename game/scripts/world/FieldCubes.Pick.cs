using System;
using System.Collections.Generic;
using Godot;
using Ms2.Ui;

namespace Ms2Godot.World;

/// <summary>
/// The cube meshes under the cursor for the construction guide's click move (<see cref="CubeCraftState.ClickMoveGuide"/>):
/// CameraMgr FUN_140af0850(x, y, true, true, false, 0) in UGCKeyMode1::vfunc_1 / UGCKeyMode2::vfunc_1
/// (uiugccubepalettedialog.cpp:1985 and :2083), a Gamebryo NiPick from the camera through the cursor whose records come
/// nearest first. Each drawn map cube instance and each shown placed cube mesh is one record: the bound sphere, then its
/// triangles either side, as world/FieldFade picks its props. Runs on the button's release only; the per-mesh triangles and
/// bound are copied out once and kept.
/// STILL-OPEN: the client's pick takes every mesh under the root (pcs, npcs, map props, effects); only cube meshes are
/// records here, so <see cref="CubeCraftState.GuidePickHit.WorldObject"/> is always false (no pc or npc mesh is picked).
/// STILL-OPEN: the material kind FUN_140ef4dd0 reads (MS2StandardMaterial m_540) is not carried by our meshes: always 0.
/// STILL-OPEN: a KFM function cube's actor (FieldCubes.Animated) is not picked.
/// STILL-OPEN: the pick's front-only flag (the second true) is not read; both sides of a triangle hit.
/// </summary>
public sealed partial class FieldCubes
{
    readonly Dictionary<Mesh, (Vector3[] Faces, Vector3 Centre, float Radius)> pickMeshes = new();
    readonly List<(float T, System.Numerics.Vector3 Origin)> pickRecords = new();
    CubeCraftState.GuidePickHit[] pickHits = Array.Empty<CubeCraftState.GuidePickHit>();

    /// <summary>The cube meshes the ray (Godot global, from the camera along <paramref name="dir"/>) passes through, nearest
    /// first, as pick records with each mesh's world translate in MS2 axes. The span is valid until the next call.</summary>
    public ReadOnlySpan<CubeCraftState.GuidePickHit> PickCubes(Vector3 from, Vector3 dir)
    {
        pickRecords.Clear();
        var toWorld = fb.World.GlobalTransform.AffineInverse();
        if (fb.Visuals != null && IsInstanceValid(fb.Visuals))
        {
            var visuals = toWorld * fb.Visuals.GlobalTransform;
            var inv = fb.Visuals.GlobalTransform.AffineInverse();
            var o = inv * from;
            var d = inv.Basis * dir;
            foreach (var (key, c) in fb.MapCubes)
            {
                if (folded.Contains(key)) continue;
                foreach (var (mm, at, _) in c.Draws)
                {
                    var xf = InstanceRows.Transform(mm, at);
                    if (xf.Basis.Determinant() == 0) continue;   // a trigger or the layer hides the instance
                    Record(mm.Mesh, xf, visuals, o, d);
                }
            }
        }
        var cubes = toWorld * parent.GlobalTransform;
        var pinv = parent.GlobalTransform.AffineInverse();
        var po = pinv * from;
        var pd = pinv.Basis * dir;
        foreach (var p in placed.Values)
        {
            if (p.Node == null || !p.Shown || p.Away || p.Node.GetParent() != parent) continue;
            var node = p.Node.Transform;
            for (int i = 0, n = p.Node.GetChildCount(); i < n; i++)
                if (p.Node.GetChild(i) is MultiMeshInstance3D { Layers: not GlowPass.Bit, Multimesh: { } mm })
                    Record(mm.Mesh, node * InstanceRows.Transform(mm, 0), cubes, po, pd);
        }
        pickRecords.Sort(static (a, b) => a.T.CompareTo(b.T));
        if (pickHits.Length < pickRecords.Count) pickHits = new CubeCraftState.GuidePickHit[Math.Max(pickRecords.Count, pickHits.Length * 2)];
        for (int i = 0; i < pickRecords.Count; i++) pickHits[i] = new CubeCraftState.GuidePickHit(pickRecords[i].Origin);
        return pickHits.AsSpan(0, pickRecords.Count);
    }

    // one mesh at xf (in a frame whose transform to the World node, the MS2 frame, is toWorld) against the ray o + t d in that
    // frame: the nearest triangle's t, with the mesh's translate
    void Record(Mesh mesh, Transform3D xf, Transform3D toWorld, Vector3 o, Vector3 d)
    {
        if (mesh == null) return;
        if (!pickMeshes.TryGetValue(mesh, out var m))
        {
            var box = mesh.GetAabb();
            pickMeshes[mesh] = m = (null, box.GetCenter(), box.Size.Length() * 0.5f);
        }
        var s = xf.Basis.Scale;
        if (!RayNearSphere(o, d, xf * m.Centre, m.Radius * Math.Max(s.X, Math.Max(s.Y, s.Z)))) return;
        // the faces (a vertex copy) only for a mesh the ray comes near
        if (m.Faces == null)
        {
            m.Faces = mesh.GetFaces();
            pickMeshes[mesh] = m;
        }
        var inv = xf.AffineInverse();
        var lo = inv * o;
        var ld = inv.Basis * d;
        float best = float.MaxValue;
        var f = m.Faces;
        for (int i = 0; i + 2 < f.Length; i += 3)
            if (RayTriangle(lo, ld, f[i], f[i + 1], f[i + 2], out float t) && t < best) best = t;
        if (best == float.MaxValue) return;
        var w = (toWorld * xf).Origin;
        pickRecords.Add((best, new System.Numerics.Vector3(w.X, w.Y, w.Z)));
    }

    // the ray from o along d (any length) comes within r of c ahead of o, or starts inside
    static bool RayNearSphere(Vector3 o, Vector3 d, Vector3 c, float r)
    {
        var oc = c - o;
        float dd = d.LengthSquared();
        if (dd == 0) return false;
        float t = Math.Max(0f, oc.Dot(d) / dd);
        return (o + d * t - c).LengthSquared() <= r * r;
    }

    // Moller-Trumbore, either side, ahead of the origin: t along d
    static bool RayTriangle(Vector3 o, Vector3 v, Vector3 p0, Vector3 p1, Vector3 p2, out float t)
    {
        t = 0;
        var e1 = p1 - p0; var e2 = p2 - p0;
        var p = v.Cross(e2);
        float det = e1.Dot(p);
        if (Math.Abs(det) < 1e-12f) return false;
        float inv = 1f / det;
        var s = o - p0;
        float u = s.Dot(p) * inv;
        if (u < 0 || u > 1) return false;
        var q = s.Cross(e1);
        float w = v.Dot(q) * inv;
        if (w < 0 || u + w > 1) return false;
        t = e2.Dot(q) * inv;
        return t >= 0;
    }

    /// <summary>For the log: the pick records the last <see cref="PickCubes"/> found.</summary>
    public int PickedCount => pickRecords.Count;
}
