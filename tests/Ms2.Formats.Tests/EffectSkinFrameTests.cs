using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// A skinned effect mesh is drawn at its node's world times its skin frame (EffectMesh.SkinFrame: the skin's Skeleton
/// Transform), as hardware skinning draws it (NiSkinningMeshModifier.cpp:891-908).
/// </summary>
[DataFixture]
public class EffectSkinFrameTests
{
    const string EffectArchive = "Resource/Model/Effect";
    const string PistonIdle = "dynamicobject/eff_skillobj_lu_pistontrapa_idle_a.nif";

    /// <summary>Node i's transform relative to the scene's parent (the effect's point), from the file's locals.</summary>
    static Xform NodeWorld(EffectScene sc, int i) => i < 0 ? Xform.Identity : NodeWorld(sc, sc.Nodes[i].Parent).Compose(sc.Nodes[i].Local);

    /// <summary>The mesh's vertices as the effect draws them, relative to the effect's point.</summary>
    static Vec3[] Drawn(EffectScene sc, EffectMesh em)
    {
        var w = NodeWorld(sc, em.Node);
        if (em.SkinFrame is { } f) w = w.Compose(f);
        var p = em.Mesh.Positions;
        var o = new Vec3[p.Length / 3];
        for (int i = 0; i < o.Length; i++) o[i] = w.Apply(new Vec3(p[i * 3], p[i * 3 + 1], p[i * 3 + 2]));
        return o;
    }

    static PackSet Packs(string env)
    {
        var dir = DataSets.DirOf(env);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) Assert.Ignore($"{env} not set");
        return new PackSet(dir);
    }

    /// <summary>
    /// The lava field's ground grabber trap (skill 70000003's motionEffect, Eff_SkillObj_lu_PistonTrapA_Idle.xml: this nif at
    /// the region skill's point): one skinned mesh (Object01, node at -37.564,-37.581,-0.011, Skeleton Transform
    /// +37.564,+37.581,+0.011) holding four grabbers. Drawn, they sit in an axis-aligned 2x2 square centred on the point,
    /// each grabber's centre 37.5 from it on x and y (the four Point nodes' places), as the client shows them on their cube.
    /// </summary>
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void PistonTrapGrabbersSitOnTheirPoint(string env)
    {
        using var packs = Packs(env);
        var spec = new NifSpec(NifEnv.NifXml());
        var sc = EffectScene.Load(NifFile.Load(spec, packs.Read(EffectArchive, PistonIdle)));
        var em = sc.Meshes.Single(m => m.Mesh.Name == "Object01");
        Assert.That(em.Mesh.Skinned, Is.True);
        var v = Drawn(sc, em);
        // each quadrant holds one grabber; its middle (box centre on x and y) sits at +-37.5
        foreach (var (sx, sy) in new[] { (1, 1), (1, -1), (-1, 1), (-1, -1) })
        {
            var q = v.Where(p => Math.Sign(p.X) == sx && Math.Sign(p.Y) == sy).ToList();
            Assert.That(q, Is.Not.Empty, $"quadrant {sx},{sy}");
            double cx = (q.Min(p => p.X) + q.Max(p => p.X)) / 2, cy = (q.Min(p => p.Y) + q.Max(p => p.Y)) / 2;
            Assert.That(cx, Is.EqualTo(sx * 37.5).Within(1.0), $"quadrant {sx},{sy} x");
            Assert.That(cy, Is.EqualTo(sy * 37.5).Within(1.0), $"quadrant {sx},{sy} y");
        }
        double mx = (v.Min(p => p.X) + v.Max(p => p.X)) / 2, my = (v.Min(p => p.Y) + v.Max(p => p.Y)) / 2;
        Assert.That(mx, Is.EqualTo(0).Within(0.5));
        Assert.That(my, Is.EqualTo(0).Within(0.5));
    }

    /// <summary>
    /// The scene root's own transform moves a skinned mesh once: the skin's middle part is the inverse of the skeleton root's
    /// (the scene root's) world times the bone's world (GetWorldToSkinTransform, NiSkinningMeshModifier.inl:58-64;
    /// NiCalculateBoneMatricesKernel.cpp:49), so the root's transform cancels there and reaches the vertex only through the
    /// mesh node's world. The grabber nif with its root moved by 100,50,7 draws every vertex 100,50,7 from where it draws
    /// with the file's root.
    /// </summary>
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void SceneRootTransformMovesASkinOnce(string env)
    {
        using var packs = Packs(env);
        var spec = new NifSpec(NifEnv.NifXml());
        var bytes = packs.Read(EffectArchive, PistonIdle);
        var a = EffectScene.Load(NifFile.Load(spec, bytes));
        var nif = NifFile.Load(spec, bytes);
        var t = nif.Blocks[nif.Roots[0]].Struct("Translation");
        float x = t.Float("x"), y = t.Float("y"), z = t.Float("z");
        t["x"] = x + 100f; t["y"] = y + 50f; t["z"] = z + 7f;
        var b = EffectScene.Load(nif);
        var va = Drawn(a, a.Meshes.Single(m => m.Mesh.Name == "Object01"));
        var vb = Drawn(b, b.Meshes.Single(m => m.Mesh.Name == "Object01"));
        Assert.That(vb.Length, Is.EqualTo(va.Length));
        for (int i = 0; i < va.Length; i++)
        {
            Assert.That(vb[i].X - va[i].X, Is.EqualTo(100).Within(0.01), $"vertex {i} x");
            Assert.That(vb[i].Y - va[i].Y, Is.EqualTo(50).Within(0.01), $"vertex {i} y");
            Assert.That(vb[i].Z - va[i].Z, Is.EqualTo(7).Within(0.01), $"vertex {i} z");
        }
    }

    /// <summary>
    /// Every effect nif with a skinned mesh: those whose skin frame moves a vertex by more than 0.5 (the placement the frame
    /// changes), printed with the largest move.
    /// </summary>
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void EverySkinnedEffectMesh(string env)
    {
        using var packs = Packs(env);
        var spec = new NifSpec(NifEnv.NifXml());
        int nifs = 0, skinnedNifs = 0, cancels = 0;
        var moved = new List<string>();
        foreach (var entry in packs.List(EffectArchive).Where(e => e.EndsWith(".nif", StringComparison.Ordinal)).OrderBy(e => e, StringComparer.Ordinal))
        {
            nifs++;
            NifFile nif;
            try { nif = NifFile.Load(spec, packs.Read(EffectArchive, entry)); } catch (Exception) { continue; }
            if (!nif.Blocks.Any(b => b.Type == "NiSkinningMeshModifier")) continue;
            EffectScene sc;
            try { sc = EffectScene.Load(nif); } catch (Exception) { continue; }
            var skinned = sc.Meshes.Where(m => m.Mesh.Skinned).ToList();
            if (skinned.Count == 0) continue;
            skinnedNifs++;
            double most = 0, off = 0;
            foreach (var em in skinned)
            {
                var f = em.SkinFrame ?? Xform.Identity;
                // the exporter's usual skin: Skeleton Transform = the mesh node's world inverse, so the node's world times the
                // frame is identity and the mesh draws in the effect's frame as held (as the model path draws a skin)
                var c = NodeWorld(sc, em.Node).Compose(f);
                foreach (var q in new[] { new Vec3(0, 0, 0), new Vec3(100, 0, 0), new Vec3(0, 100, 0), new Vec3(0, 0, 100) })
                {
                    var r = c.Apply(q);
                    off = Math.Max(off, Math.Sqrt((r.X - q.X) * (r.X - q.X) + (r.Y - q.Y) * (r.Y - q.Y) + (r.Z - q.Z) * (r.Z - q.Z)));
                }
                var p = em.Mesh.Positions;
                for (int i = 0; i + 2 < p.Length; i += 3)
                {
                    var a = new Vec3(p[i], p[i + 1], p[i + 2]);
                    var b = f.Apply(a);
                    double dx = b.X - a.X, dy = b.Y - a.Y, dz = b.Z - a.Z;
                    most = Math.Max(most, Math.Sqrt(dx * dx + dy * dy + dz * dz));
                }
            }
            if (most > 0.5) { moved.Add($"{entry} {most:F2} {(off < 0.05 ? "node-cancels" : $"off {off:F2}")}"); if (off < 0.05) cancels++; }
        }
        TestContext.Out.WriteLine($"{env}: {nifs} effect nifs, {skinnedNifs} with a skinned mesh, {moved.Count} moved by the skin frame, {cancels} of them with node world times frame = identity:");
        foreach (var m in moved) TestContext.Out.WriteLine("  " + m);
        Assert.That(moved.Any(m => m.StartsWith(PistonIdle + " ", StringComparison.Ordinal)), Is.True);
    }
}
