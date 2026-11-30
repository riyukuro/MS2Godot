using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// A skinned effect mesh keeps its skin's bones as scene nodes (EffectMesh.SkinNodes, SkinBinds, SkinRoot), so the effect
/// draws each vertex on its bones' live world transforms, as the client rebuilds the bone matrices every update
/// (NiSkinningMeshModifier.cpp:781-785, :853-912; NiCalculateBoneMatricesKernel.cpp:43-50).
/// </summary>
[DataFixture]
public class EffectSkinBonesTests
{
    const string Archive = "Resource/Model/Effect";

    static PackSet Packs(string env)
    {
        var dir = DataSets.DirOf(env);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) Assert.Ignore($"{env} not set");
        return new PackSet(dir);
    }

    /// <summary>Node i's transform relative to the effect's point at effect time t: each node's file local, or its transform
    /// controller's keys at the controller's time where it has one.</summary>
    static Xform World(EffectScene sc, int i, double t)
    {
        if (i < 0) return Xform.Identity;
        var n = sc.Nodes[i];
        var l = n.Local;
        if (n.Anim != null)
        {
            double lt = n.AnimCtl != null ? n.AnimCtl.Local(t) : t;
            l = new Xform(n.Anim.T != null ? n.Anim.T(lt) : l.T, n.Anim.R != null ? n.Anim.R(lt).Normalized().ToMatrix() : l.R,
                n.Anim.S != null ? n.Anim.S(lt) : l.S);
        }
        return World(sc, n.Parent, t).Compose(l);
    }

    static Vec3 Skinned(EffectScene sc, EffectMesh em, int v, double t)
    {
        var m = em.Mesh;
        var p = new Vec3(m.Positions[v * 3], m.Positions[v * 3 + 1], m.Positions[v * 3 + 2]);
        var used = m.SkinJoints.Used;
        var rootInv = World(sc, em.SkinRoot, t).Inverse();
        var sum = new Vec3(0, 0, 0);
        for (int j = 0; j < 4; j++)
        {
            double w = m.Weights[v * 4 + j];
            if (w == 0) continue;
            int k = Array.IndexOf(used, m.Joints[v * 4 + j]);
            sum += rootInv.Compose(World(sc, em.SkinNodes[k], t)).Compose(em.SkinBinds[k]).Apply(p) * w;
        }
        var f = World(sc, em.Node, t);
        if (em.SkinFrame is { } sf) f = f.Compose(sf);
        return f.Apply(sum);
    }

    static double Dist(Vec3 a, Vec3 b) { var d = a - b; return Math.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z); }

    /// <summary>
    /// The air taxi (EFFECT_AIRTAXI_CASH and _MESO: etc/helicopter/eff_co_obj_helicopter_a01 and a02): its three skinned
    /// meshes (AirTaxi_Helicopter) are weighted to Dummy01 (the body's flight, CLAMP to 2.333 s), Dummy02 (the main rotor, a
    /// turn per 0.667 s) and Dummy03 (the tail rotor, a turn per 0.333 s), each keyed by its NiTransformController, with the
    /// scene root as the skeleton root. At the file's pose each bone puts its vertices where the file holds them (the skin
    /// frame alone); over the sequence the body's vertices go far and the rotors' vertices turn.
    /// </summary>
    [GameData]
    [DataCase("MS2_DATA", "etc/helicopter/eff_co_obj_helicopter_a01.nif")]
    [DataCase("MS2_DATA", "etc/helicopter/eff_co_obj_helicopter_a02.nif")]
    [DataCase("MS2_GMS2_DATA", "etc/helicopter/eff_co_obj_helicopter_a01.nif")]
    [DataCase("MS2_GMS2_DATA", "etc/helicopter/eff_co_obj_helicopter_a02.nif")]
    public void AirTaxiSkinsFollowTheirKeyedBones(string env, string nif)
    {
        using var packs = Packs(env);
        var spec = new NifSpec(NifEnv.NifXml());
        var sc = EffectScene.Load(NifFile.Load(spec, packs.Read(Archive, nif)));
        var skinned = sc.Meshes.Where(m => m.Mesh.Skinned).ToList();
        Assert.That(skinned, Has.Count.EqualTo(3));
        var bodyAt = new Dictionary<string, (Vec3 a, Vec3 b, Vec3 c)>();
        var farOf = new Dictionary<string, double>();
        foreach (var em in skinned)
        {
            Assert.That(em.SkinNodes, Is.Not.Null, em.Mesh.Name);
            Assert.That(em.SkinBinds, Has.Length.EqualTo(em.SkinNodes.Length), em.Mesh.Name);
            Assert.That(em.SkinRoot, Is.GreaterThanOrEqualTo(0));
            Assert.That(sc.Nodes[em.SkinRoot].Parent, Is.EqualTo(-1), "the skeleton root is the scene root");
            foreach (var k in em.SkinNodes)
                Assert.That(sc.Nodes[k].Anim, Is.Not.Null, $"{em.Mesh.Name}: bone {sc.Nodes[k].Name} keeps its transform controller");
            // the bones its vertices are weighted to (SkinJointMap.Used), of the skin's three
            Assert.That(em.SkinNodes.Select(k => sc.Nodes[k].Name), Is.SubsetOf(new[] { "Dummy01", "Dummy02", "Dummy03" }), em.Mesh.Name);
            // at the file's pose the bones cancel: root^-1 x bone x bind is the identity
            var rootInv0 = File(sc, em.SkinRoot).Inverse();
            for (int k = 0; k < em.SkinNodes.Length; k++)
            {
                var id = rootInv0.Compose(File(sc, em.SkinNodes[k])).Compose(em.SkinBinds[k]);
                Assert.That(Dist(id.Apply(new Vec3(100, -50, 30)), new Vec3(100, -50, 30)), Is.LessThan(0.01), $"{em.Mesh.Name} bone {k} at the file pose");
            }
            // each vertex's group: the node of its largest weight; per group the vertex farthest from that node (a blade's tip)
            var m = em.Mesh;
            for (int v = 0; v < m.Positions.Length / 3; v++)
            {
                int best = 0;
                for (int j = 1; j < 4; j++) if (m.Weights[v * 4 + j] > m.Weights[v * 4 + best]) best = j;
                int bone = em.SkinNodes[Array.IndexOf(m.SkinJoints.Used, m.Joints[v * 4 + best])];
                string node = sc.Nodes[bone].Name;
                var a = Skinned(sc, em, v, 0.04);
                double far = Dist(a, World(sc, bone, 0.04).T);
                if (farOf.TryGetValue(node, out var f) && f >= far) continue;
                farOf[node] = far;
                bodyAt[node] = (a, Skinned(sc, em, v, 0.10), Skinned(sc, em, v, 2.3));
            }
        }
        Assert.That(bodyAt.Keys, Is.EquivalentTo(new[] { "Dummy01", "Dummy02", "Dummy03" }));
        var body = bodyAt["Dummy01"];
        Assert.That(Dist(body.a, body.c), Is.GreaterThan(100), "a body vertex goes far by 2.3 s");
        // a rotor vertex moves against the body between 0.04 and 0.10 s (part of one turn)
        foreach (var r in new[] { "Dummy02", "Dummy03" })
        {
            var x = bodyAt[r];
            Assert.That(Dist(x.a - body.a, x.b - body.b), Is.GreaterThan(10), $"{r}'s tip turns against the body");
        }
    }

    static Xform File(EffectScene sc, int i) => i < 0 ? Xform.Identity : File(sc, sc.Nodes[i].Parent).Compose(sc.Nodes[i].Local);
}
