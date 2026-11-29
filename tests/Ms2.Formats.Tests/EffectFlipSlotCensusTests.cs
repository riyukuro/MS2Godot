using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// An effect's flipbook controllers each replace the texture of one map of their texturing property: the fixed map at
/// "Texture Slot", or the shader map at "Texture Slot" minus 1024; a property without that map is left as it is
/// (NiFlipController::UpdateValue, NiFlipController.cpp:167-210). EffectScene keeps the map key (FlipAnim.Slot,
/// EffectScene.FlipSlot), and the texture transform controllers on a particle system's maps are kept on its material
/// (EffectMesh.Uv) as a mesh's.
/// </summary>
public class EffectFlipSlotCensusTests
{
    const string Archive = "Resource/Model/Effect";

    /// <summary>The assassin spread star cast's Plane13 flips its decal map, not its base map.</summary>
    [Test]
    public void SpreadStarCastPlaneFlipsItsDecalMap()
    {
        var (packs, spec) = NifEnv.Open();
        var entry = packs.List(Archive).Single(e => e.EndsWith("eff_assassin_spreadstar_cast_01_a.nif", StringComparison.OrdinalIgnoreCase));
        var sc = EffectScene.Load(NifFile.Load(spec, packs.Read(Archive, entry)));
        var plane = sc.Meshes.Single(m => m.Mesh.Name == "Plane13");
        Assert.That(plane.Flips.Select(f => f.Slot), Is.EqualTo(new[] { "decal0" }));
        Assert.That(plane.Mesh.Maps.ContainsKey("decal0"));
        Assert.That(plane.Flips[0].Sources, Has.Length.GreaterThan(1));
        Assert.That(plane.Flips[0].Sources, Has.None.EqualTo(plane.Mesh.Maps["base"].File), "the base map is not one of the frames");
    }

    /// <summary>Every flip controller's "Texture Slot" in the effect files (all, and the skill cast effects: CH/Skill,
    /// "_cast" in the name), and per mesh / particle system material the map key it animates: one the effect shaders draw
    /// (the standard mesh and quad shaders: base, glow, detail, dark, decal0; an _HO technique: base, detail, normal, glow
    /// with the glow form, gloss with the dissolve form), one they do not draw (listed by key), or none (the property has no map at that slot). Also the
    /// particle systems with a texture transform controller, by map key.</summary>
    [TestCase("MS2_DATA")]
    [TestCase("MS2_GMS2_DATA")]
    public void FlipSlotCensus(string env)
    {
        var dir = Environment.GetEnvironmentVariable(env);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) Assert.Ignore($"{env} not set");
        using var packs = new PackSet(dir);
        var spec = new NifSpec(NifEnv.NifXml());
        var count = new SortedDictionary<string, int>(StringComparer.Ordinal);
        void Add(bool cast, string k)
        {
            count["all " + k] = count.GetValueOrDefault("all " + k) + 1;
            if (cast) count["cast " + k] = count.GetValueOrDefault("cast " + k) + 1;
        }
        int nifs = 0;
        var notDrawn = new List<string>();
        foreach (var entry in packs.List(Archive).Where(e => e.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)).OrderBy(e => e, StringComparer.Ordinal))
        {
            NifFile n; EffectScene sc;
            try { n = NifFile.Load(spec, packs.Read(Archive, entry)); sc = EffectScene.Load(n); }
            catch (Exception) { continue; }
            nifs++;
            bool cast = entry.StartsWith("ch/skill/", StringComparison.OrdinalIgnoreCase) && entry.Contains("_cast", StringComparison.OrdinalIgnoreCase);
            foreach (var b in n.Blocks)
                if (b.Type == "NiFlipController") Add(cast, $"controller slot {b.IntOr("Texture Slot", 0)}");
            foreach (var s in sc.UnmappedFlipSlots) Add(cast, $"flip no map at slot {s}");
            foreach (var (kind, em) in sc.Meshes.Select(m => ("mesh", m)).Concat(sc.Systems.Where(s => s.Material?.Mesh != null).Select(s => ("system", s.Material))))
            {
                var k = (em.Ho != null ? "ho " : "") + kind;
                foreach (var f in em.Flips)
                {
                    bool drawn = Drawn(em, f.Slot);
                    Add(cast, $"flip {k} {f.Slot} {(drawn ? "drawn" : "not drawn")}");
                    if (!drawn) notDrawn.Add($"{entry} {em.Mesh.Name} {k} {f.Slot}{(em.Ho != null ? " " + em.Ho.Name : "")}");
                }
                if (kind == "system")
                    foreach (var slot in em.Uv.Select(u => u.Slot).Distinct()) Add(cast, $"uv {k} {slot}");
            }
        }
        TestContext.Out.WriteLine($"{env}: {nifs} effect nifs read");
        foreach (var (k, v) in count) TestContext.Out.WriteLine($"{env}: {k}: {v}");
        foreach (var x in notDrawn) TestContext.Out.WriteLine($"{env}: flip on a map not drawn: {x}");
        Assert.That(count.GetValueOrDefault("cast flip mesh decal0 drawn"), Is.GreaterThan(0), "the cast effects' decal flipbooks");
        Assert.That(count.Keys.Where(k => k.StartsWith("all uv system ", StringComparison.Ordinal)), Is.Not.Empty, "the particle systems' uv controllers");
    }

    /// <summary>The effect shaders draw the map (EffectInstance: MeshCode / PartCode, HoCode), given its texture loads.</summary>
    static bool Drawn(EffectMesh em, string slot)
    {
        if (slot == "base" || slot.StartsWith("shader", StringComparison.Ordinal) && !em.Mesh.Maps.ContainsKey("base") && em.Mesh.Maps[slot].ShaderIndex == 0) return true;
        if (em.Ho != null) return slot == "detail" || slot == "normal" && !em.Ho.Dissolve || slot == "gloss" && em.Ho.Dissolve || slot == "glow" && em.Ho.Glow;
        return slot is "glow" or "detail" or "dark" or "decal0";
    }
}
