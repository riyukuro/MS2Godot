using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2Godot;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The ray traced sun shadow's pure parts (game/scripts/RtCasters.cs): the option gate and the field's static caster
/// instance list, which with the shadow map's moving casters must hold exactly the copies the map draws without the option
/// (FieldBuilder.AddShadowCells).</summary>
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

    /// <summary>The device is asked once; once the pass failed to start on it, later fields read it as unusable and build the
    /// full shadow map rows (the error is pushed once, by the failed pass).</summary>
    [Test]
    public void AFailedPassSendsLaterFieldsToTheMap()
    {
        var device = new RtDevice();
        int asked = 0;
        bool Query() { asked++; return true; }
        Assert.That(device.Usable(Query), Is.True);
        Assert.That(device.Usable(Query), Is.True);
        Assert.That(asked, Is.EqualTo(1), "the device is asked once");
        device.PassFailed();
        Assert.That(device.Usable(Query), Is.False, "after a failed start, later fields keep the full map");
        Assert.That(new RtDevice().Usable(() => false), Is.False, "no ray query");
    }

    static ModelMesh Cut() => new()
    {
        Positions = new float[] { 0, 0, 0, 10, 0, 0, 0, 10, 0 }, Indices = new[] { 0, 1, 2 }, Uvs = new float[6],
        AlphaFlags = 0x200 | (4 << 10), Textures = { ["base"] = "leaf" },
    };

    /// <summary>A cutout is traced against its base map's alpha times the material alpha; one whose field_lit opacity comes
    /// from elsewhere (vertex alpha, an animated alpha, the glass material's specular) stays with
    /// the shadow map; on a solid mesh the same properties do not matter.</summary>
    [Test]
    public void CutoutsWithAnotherOpacityStayWithTheMap()
    {
        Assert.That(RtCasterSet.Cutout(Cut()), Is.True);
        Assert.That(RtCasterSet.Takes(Cut()), Is.True, "a plain cutout is traced");
        var vc = Cut();
        vc.Colors = new float[12];
        vc.VertexColorFlags = 2 << 4;
        Assert.That(vc.VertexColorsAmbDiff, Is.True);
        Assert.That(RtCasterSet.Takes(vc), Is.False, "vertex alpha (vc_opacity)");
        var anim = Cut();
        anim.AlphaAnim = new AlphaAnim();
        Assert.That(RtCasterSet.Takes(anim), Is.False, "an animated material alpha");
        var glass = Cut();
        glass.Material = "MS2GlassMaterial";
        Assert.That(RtCasterSet.Takes(glass), Is.False, "the glass material's specular alpha");
        // a solid mesh ignores its alpha: the same properties keep it traced
        var solid = Tri();
        solid.Colors = new float[12];
        solid.VertexColorFlags = 2 << 4;
        solid.Material = "MS2GlassMaterial";
        Assert.That(RtCasterSet.Takes(solid), Is.True, "not a cutout");
    }

    /// <summary>An alpha tested mesh the trace cannot test (no base map, or no uvs) is no cutout, but field_lit still runs its
    /// alpha test on the material and vertex alpha and can drop pixels: it stays with the shadow map, never traced solid.</summary>
    [Test]
    public void AlphaTestedMeshesThatAreNoCutoutStayWithTheMap()
    {
        var noBase = Cut();
        noBase.Textures.Remove("base");
        Assert.That(noBase.AlphaTests, Is.True);
        Assert.That(RtCasterSet.Cutout(noBase), Is.False);
        Assert.That(RtCasterSet.Takes(noBase), Is.False, "alpha tested, no base map");
        var noUvs = Cut();
        noUvs.Uvs = null;
        Assert.That(RtCasterSet.Cutout(noUvs), Is.False);
        Assert.That(RtCasterSet.Takes(noUvs), Is.False, "alpha tested, no uvs");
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

        // the split: a copy is traced or goes to the map, never both and never neither; non-casting copies go nowhere
        int castsG0 = g0.Count(e => e.CastsShadow);
        var mixed = g0.Where(e => e.CastsShadow).Take(1).Concat(g0.Where(e => !e.CastsShadow).Take(1)).Concat(g0.Where(e => e.CastsShadow).Skip(1)).ToList();
        var moving = mixed.First(e => e.CastsShadow);
        var split = new RtCasterSet();
        var toMap = new List<FieldEntity>();
        int traced = split.Add(Tri(), mixed, local, e => ReferenceEquals(e, moving), toMap);
        Assert.That(toMap, Is.EqualTo(new[] { moving }), "a copy a runtime state hides or moves goes to the map");
        Assert.That(traced, Is.EqualTo(castsG0 - 1));
        Assert.That(split.Instances, Has.Count.EqualTo(castsG0 - 1));
        toMap.Clear();
        Assert.That(split.Add(new ModelMesh { Positions = shared.Positions, Indices = shared.Indices, Skinned = true }, mixed, local, null, toMap), Is.Zero, "a skinned mesh is not traced");
        Assert.That(toMap, Is.EqualTo(mixed.Where(e => e.CastsShadow).ToList()), "all its casting copies go to the map");
        Assert.That(toMap, Has.None.Matches<FieldEntity>(e => !e.CastsShadow), "and no copy that casts no shadow");
    }
}
