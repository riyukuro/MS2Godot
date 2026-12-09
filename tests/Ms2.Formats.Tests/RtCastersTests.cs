using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2Godot;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The ray traced sun shadow's pure parts (game/scripts/RtCasters.cs): the option gate, the character capsule and
/// the field's caster instance list, which must hold the copies the shadow map draws today (FieldBuilder.AddShadowCells).</summary>
[DataFixture]
public class RtCastersTests
{
    [Test]
    public void GateNeedsOptionRayQueryAndSunMap()
    {
        Assert.That(RtShadowGate.Active(false, true, true), Is.False, "option off: no ray traced object");
        Assert.That(RtShadowGate.Active(true, false, true), Is.False, "no ray query on the device");
        Assert.That(RtShadowGate.Active(true, true, false), Is.False, "a field whose sun casts no map");
        Assert.That(RtShadowGate.Active(true, true, true), Is.True);
    }

    [Test]
    public void CapsuleFitsAModelBox()
    {
        var (cx, cy, cz, r, h) = RtCapsule.Fit(-30, 0, -20, 30, 180, 20);
        Assert.That((cx, cy, cz), Is.EqualTo((0f, 90f, 0f)));
        Assert.That(r, Is.EqualTo(12.5f).Within(1e-4f), "a quarter of the mean horizontal extent (60 and 40)");
        Assert.That(h, Is.EqualTo(90f));
        // a flat wide box: the radius stops at half the height
        var flat = RtCapsule.Fit(-200, 10, -200, 200, 50, 200);
        Assert.That(flat.radius, Is.EqualTo(20f));
        Assert.That(flat.cy, Is.EqualTo(30f));
    }

    [Test]
    public void CapsuleMeshIsTheCapsuleSurface()
    {
        const float r = 15, h = 80;
        var (pos, idx) = RtCapsule.Mesh(r, h);
        Assert.That(idx.Length % 3, Is.Zero);
        Assert.That(idx, Has.All.InRange(0, pos.Length / 3 - 1));
        float lo = float.MaxValue, hi = float.MinValue;
        for (int i = 0; i < pos.Length; i += 3)
        {
            float x = pos[i], y = pos[i + 1], z = pos[i + 2];
            lo = MathF.Min(lo, y); hi = MathF.Max(hi, y);
            // every vertex lies at the radius from the axis segment
            float ay = Math.Clamp(y, -(h - r), h - r);
            float d = MathF.Sqrt(x * x + (y - ay) * (y - ay) + z * z);
            Assert.That(d, Is.EqualTo(r).Within(1e-3f), $"vertex {i / 3}");
        }
        Assert.That(lo, Is.EqualTo(-h).Within(1e-4f));
        Assert.That(hi, Is.EqualTo(h).Within(1e-4f));
        // every edge is shared by two triangles: a closed surface, no ray slips through a seam
        var edges = new Dictionary<(int, int), int>();
        for (int t = 0; t < idx.Length; t += 3)
            for (int k = 0; k < 3; k++)
            {
                int a = idx[t + k], b = idx[t + (k + 1) % 3];
                var key = a < b ? (a, b) : (b, a);
                edges[key] = edges.GetValueOrDefault(key) + 1;
            }
        Assert.That(edges.Values, Has.All.EqualTo(2));
    }

    [Test]
    public void AffineMatchesTheEntityPlacement()
    {
        var q = new Quat(0.9, 0.1, -0.3, 0.2).Normalized();
        var x = new Xform(new Vec3(100, -250, 30), q.ToMatrix(), 1.5);
        var local = RtAffine.Translation(3, 4, 5);
        var a = RtAffine.FromXform(x) * local;
        var p = x.Apply(new Vec3(1 + 3, -2 + 4, 7 + 5));
        var got = a.Apply(1, -2, 7);
        Assert.That(got.x, Is.EqualTo((float)p.X).Within(1e-3f));
        Assert.That(got.y, Is.EqualTo((float)p.Y).Within(1e-3f));
        Assert.That(got.z, Is.EqualTo((float)p.Z).Within(1e-3f));
        // the World node turn: MS2 (x, y, z) is Godot (x, z, -y)
        Assert.That(RtAffine.ZupToYup.Apply(1, 2, 3), Is.EqualTo((1f, 3f, -2f)));
    }

    static ModelMesh Tri() => new() { Positions = new float[] { 0, 0, 0, 10, 0, 0, 0, 10, 0 }, Indices = new[] { 0, 1, 2 } };

    [Test] [GameData("kms")] public void KmsTriaInstanceList() => TriaInstanceList("MS2_DATA");
    [Test] [GameData("gms2")] public void Gms2TriaInstanceList() => TriaInstanceList("MS2_GMS2_DATA");

    /// <summary>Tria (02000001): every model group of the field's entities adds one copy per IsCastingShadow entity, each at
    /// its placement; meshes the shadow map leaves out add none, and a mesh shared by two groups is one structure.</summary>
    static void TriaInstanceList(string variable)
    {
        using var packs = new PackSet(DataSets.DirOf(variable));
        var map = FieldMap.Load(packs, new FlatLibrary(packs), "02000001_tw_tria");
        var groups = map.Entities.Where(e => !string.IsNullOrEmpty(e.ModelName)).GroupBy(e => e.ModelName).ToList();
        int casting = map.Entities.Where(e => !string.IsNullOrEmpty(e.ModelName)).Count(e => e.CastsShadow);
        Assert.That(casting, Is.GreaterThan(0), "Tria has shadow casting entities");
        Assert.That(map.Entities.Count(e => !e.CastsShadow), Is.GreaterThan(0), "and others");

        var set = new RtCasterSet();
        var shared = Tri();
        var local = RtAffine.Translation(0, 0, 2);
        int added = 0;
        foreach (var g in groups) added += set.Add(shared, g.ToList(), local);
        Assert.That(added, Is.EqualTo(casting));
        Assert.That(set.Instances, Has.Count.EqualTo(casting));
        Assert.That(set.Meshes, Has.Count.EqualTo(1), "one mesh, one structure");
        Assert.That(set.Triangles, Is.EqualTo(casting));

        int i = 0;
        foreach (var g in groups)
            foreach (var e in g.Where(e => e.CastsShadow))
            {
                var want = e.Transform.Apply(new Vec3(10, 0, 2));
                var got = set.Instances[i++].Transform.Apply(10, 0, 0);
                Assert.That(got.x, Is.EqualTo((float)want.X).Within(1e-2f), e.Name);
                Assert.That(got.y, Is.EqualTo((float)want.Y).Within(1e-2f), e.Name);
                Assert.That(got.z, Is.EqualTo((float)want.Z).Within(1e-2f), e.Name);
            }

        // the meshes the shadow map does not draw
        var g0 = groups.First(g => g.Any(e => e.CastsShadow)).ToList();
        var none = new RtCasterSet();
        Assert.That(none.Add(new ModelMesh { Positions = shared.Positions, Indices = shared.Indices, NoShadow = true }, g0, local), Is.Zero, "NoShadow");
        Assert.That(none.Add(new ModelMesh { Positions = shared.Positions, Indices = shared.Indices, AlphaFlags = 1 }, g0, local), Is.Zero, "blended");
        Assert.That(none.Add(new ModelMesh { Positions = shared.Positions, Indices = shared.Indices, Billboard = 0 }, g0, local), Is.Zero, "billboard");
        Assert.That(none.Add(new ModelMesh { Positions = shared.Positions, Indices = shared.Indices, Shimmer = true }, g0, local), Is.Zero, "shimmer");
        Assert.That(none.Meshes, Is.Empty);
        Assert.That(none.Add(Tri(), g0, local), Is.EqualTo(g0.Count(e => e.CastsShadow)));
        Assert.That(none.Add(Tri(), g0, local), Is.EqualTo(g0.Count(e => e.CastsShadow)));
        Assert.That(none.Meshes, Has.Count.EqualTo(2), "two meshes, two structures");
    }
}
