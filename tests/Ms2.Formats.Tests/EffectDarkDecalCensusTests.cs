using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// An effect mesh's dark and decal maps (ModelMesh.Maps "dark" and "decal0"). The client builds the texture colour from them
/// (NiStandardMaterial::HandlePreLightTextureApplication, NiStandardMaterial.cpp:5469-5560, called by
/// MS2StandardMaterial::GeneratePixelShadeTree, ms2standardmaterial.cpp:333): the dark map's colour times the base map's, then
/// the detail map, then the decal map's colour by its alpha. The ice sphere cast (GitHub issue #38) draws its ground ring
/// this way: a snowflake dark map darkens the blue base outside the crystal lines, and a gold noise ring decal goes over it.
/// </summary>
public class EffectDarkDecalCensusTests
{
    const string Archive = "Resource/Model/Effect";

    /// <summary>The ice sphere cast's ground ring planes keep their dark and decal maps on the second uv set.</summary>
    [Test]
    public void IceSphereCastRingKeepsItsDarkAndDecalMaps()
    {
        var (packs, spec) = NifEnv.Open();
        var entry = packs.List(Archive).Single(e => e.EndsWith("eff_wizard_icesphere_cast_01.nif", StringComparison.OrdinalIgnoreCase));
        var sc = EffectScene.Load(NifFile.Load(spec, packs.Read(Archive, entry)));
        // the two ring planes (the gold noise ring); the cylinder draws its own decal (caustic_a) over the same dark map
        var rings = sc.Meshes.Where(m => m.Mesh.Maps.TryGetValue("decal0", out var d) && d.File.EndsWith("cricl_01.dds", StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.That(rings, Has.Count.EqualTo(2));
        foreach (var em in rings)
        {
            var maps = em.Mesh.Maps;
            Assert.That(maps["dark"].File, Does.EndWith("wizard_mark_ice_01.dds").IgnoreCase, em.Mesh.Name);
            Assert.That((maps["dark"].UvSet, maps["decal0"].UvSet), Is.EqualTo((1, 1)), em.Mesh.Name);
            Assert.That(em.Mesh.Uvs1, Is.Not.Null, $"{em.Mesh.Name}: the second uv set the dark and decal maps read");
            Assert.That(em.Mesh.Textures["decal0"], Is.EqualTo(maps["decal0"].File));
            Assert.That(em.Uv.Any(u => u.Slot == "base"), em.Mesh.Name);
        }
    }

    /// <summary>The effect meshes and particle systems with a dark or a decal map, all effects and the skill cast effects
    /// (CH/Skill, "_cast" in the name), the _HO technique meshes (HoShader) apart. Only decal slot 0
    /// is counted.</summary>
    [TestCase("MS2_DATA")]
    [TestCase("MS2_GMS2_DATA")]
    public void DarkAndDecalMapCensus(string env)
    {
        var dir = Environment.GetEnvironmentVariable(env);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) Assert.Ignore($"{env} not set");
        using var packs = new PackSet(dir);
        var spec = new NifSpec(NifEnv.NifXml());
        var count = new SortedDictionary<string, int>(StringComparer.Ordinal);
        void Add(string k) => count[k] = count.GetValueOrDefault(k) + 1;
        var casts = new SortedSet<string>(StringComparer.Ordinal);
        int nifs = 0;
        foreach (var entry in packs.List(Archive).Where(e => e.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)).OrderBy(e => e, StringComparer.Ordinal))
        {
            EffectScene sc;
            try { sc = EffectScene.Load(NifFile.Load(spec, packs.Read(Archive, entry))); }
            catch (Exception) { continue; }
            nifs++;
            bool cast = entry.StartsWith("ch/skill/", StringComparison.OrdinalIgnoreCase) && entry.Contains("_cast", StringComparison.OrdinalIgnoreCase);
            bool any = false;
            foreach (var (kind, em) in sc.Meshes.Select(m => (m.Ho != null ? "ho mesh" : "mesh", m)).Concat(sc.Systems.Select(s => ("system", s.Material))))
            {
                if (em?.Mesh == null) continue;
                var maps = em.Mesh.Maps;
                bool dark = maps.ContainsKey("dark"), decal = maps.ContainsKey("decal0");
                if (!dark && !decal) continue;
                any = true;
                var what = dark && decal ? "dark+decal" : dark ? "dark" : "decal";
                Add($"all {kind} {what}");
                if (cast) Add($"cast {kind} {what}");
                if (kind == "mesh" && (dark && maps["dark"].UvSet == 1 || decal && maps["decal0"].UvSet == 1)) Add($"all mesh on uv set 1");
                if (em.Uv.Any(u => u.Slot is "dark" or "decal0")) Add($"all {kind} uv controller on dark/decal");
            }
            if (any) { Add("all nifs"); if (cast) { Add("cast nifs"); casts.Add(entry); } }
        }
        TestContext.Out.WriteLine($"{env}: {nifs} effect nifs read");
        foreach (var (k, v) in count) TestContext.Out.WriteLine($"{env}: {k}: {v}");
        foreach (var c in casts) TestContext.Out.WriteLine($"{env}: cast {c}");
        Assert.That(count.GetValueOrDefault("cast nifs"), Is.GreaterThanOrEqualTo(10), "the skill cast effects drawing a dark or decal map");
    }
}
