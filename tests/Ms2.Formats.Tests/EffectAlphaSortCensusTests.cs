using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// Census of what an effect draws with alpha, for the alpha sort key (MS2RenderViewRenderListProcessor::PreRenderProcessList
/// @0x1414DDCE0): the meshes by form (rigid, skinned, master clones), their blend, SORTING_OFF and shimmer tags and model
/// bounds, and the quad systems with their bound updaters (ParticleSystemDef.HasBoundUpdater, BoundSkip).
/// </summary>
[DataFixture]
public class EffectAlphaSortCensusTests
{
    const string Archive = "Resource/Model/Effect";

    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void AlphaDrawCensus(string env)
    {
        var dir = DataSets.Dir();
        using var packs = new PackSet(dir);
        var spec = new NifSpec(NifEnv.NifXml());
        var count = new SortedDictionary<string, int>(StringComparer.Ordinal);
        void Add(string k) => count[k] = count.GetValueOrDefault(k) + 1;
        int nifs = 0;
        var examples = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        void Example(string k, string entry) { if (!examples.TryGetValue(k, out var l)) examples[k] = l = new(); if (l.Count < 3 && !l.Contains(entry)) l.Add(entry); }
        foreach (var entry in packs.List(Archive).Where(e => e.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)).OrderBy(e => e, StringComparer.Ordinal))
        {
            EffectScene sc;
            try { sc = EffectScene.Load(NifFile.Load(spec, packs.Read(Archive, entry))); }
            catch (Exception) { continue; }
            nifs++;
            // as EffectInstance builds a mesh: on a skeleton when a bone of its skin moves (Dyn) or is posed, else at its node
            bool Dyn(int i) => i >= 0 && (sc.Nodes[i].Anim != null || sc.Nodes[i].Billboard || Dyn(sc.Nodes[i].Parent));
            bool Turned(int i) => i >= 0 && (sc.Nodes[i].Anim?.S is { } s && sc.Nodes[i].AnimCtl is { } c && Enumerable.Range(0, 65).Any(k => s(c.Start + (c.Stop - c.Start) * k / 64) < 0) || Turned(sc.Nodes[i].Parent));
            foreach (var em in sc.Meshes)
            {
                var m = em.Mesh;
                string form = em.Master ? "clone" : em.SkinNodes != null ? (em.SkinPosed ? "skin posed" : "skin") : m.Skinned ? "skin nojoint" : "rigid";
                string tag = m.Blend == BlendForm.Opaque ? "opaque" : m.NoSort ? "nosort" : m.Shimmer ? "shimmer" : "keyed";
                Add($"mesh {form} {tag}");
                if (tag == "keyed" && !em.Master)
                {
                    bool follows = em.SkinNodes != null && (em.SkinPosed || Dyn(em.SkinRoot) || em.SkinNodes.Any(Dyn));
                    string way = follows ? em.BoundNodes != null ? "bones" : "a skeleton without bone bounds" : em.BoundNodes != null ? "a still skin" : em.SkinFrame != null ? "a skin frame" : "its node";
                    Add($"drawn on {way}");
                    Example($"drawn on {way}", entry);
                    if (Turned(em.Node) || em.BoundNodes?.Any(Turned) == true) { Add("scale keys below 0 on " + way); Example("scale keys below 0 on " + way, entry); }
                }
                if (tag == "keyed" && em.Master && em.SkinFrame != null) { Add("clone with a skin frame"); Example("clone with a skin frame", entry); }
                if (tag == "keyed" && m.Bound == null) Add($"mesh {form} keyed without bound");
                if (tag == "keyed" && m.BoneBounds is { Count: > 0 }) Add($"mesh {form} keyed with bone bounds");
                if (tag == "keyed" && em.BoundNodes != null) { Add($"mesh {form} keyed with bone bound nodes"); Example($"{form} keyed on bone bounds", entry); }
                if (tag == "keyed" && em.SkinNodes != null && !em.Master && em.BoundNodes == null) Add("mesh skin keyed without bone bound nodes");
            }
            foreach (var d in sc.Systems)
            {
                var m = d.Material?.Mesh;
                string kind = d.MeshParticles ? "mesh system" : "quad system";
                string tag = d.Blend == BlendForm.Opaque ? "opaque" : m?.NoSort == true ? "nosort" : m?.Shimmer == true ? "shimmer" : "keyed";
                Add($"{kind} {tag} {(d.WorldSpace ? "world" : "local")}");
                Add($"{kind} updater {(d.HasBoundUpdater ? "skip " + d.BoundSkip : "none")}");
                if (d.BoundSkip == -1 && d.MaxParticlesInFile > 2000) Add($"{kind} auto skip with max over 2000");
                if (d.Bound == null) Add($"{kind} without stored bound");
                if (d.Emitters.Count == 0) Add($"{kind} without emitters");
                if (d.HasBoundUpdater && d.BoundSkip != 0) Add($"{kind} updater skip not 0");
                if (!d.MeshParticles && tag is "keyed" or "nosort") Example($"quad {tag} {(d.WorldSpace ? "world" : "local")}{(d.HasBoundUpdater ? "" : " stored bound")}", entry);
            }
        }
        TestContext.Out.WriteLine($"{env}: {nifs} effect nifs read");
        foreach (var (k, v) in count) TestContext.Out.WriteLine($"{env}: {k}: {v}");
        foreach (var (k, v) in examples) TestContext.Out.WriteLine($"{env}: e.g. {k}: {string.Join(", ", v)}");
        Assert.That(nifs, Is.GreaterThan(1000));
        // every keyed skin finds its bones' nodes, so it takes the bone bounds' merge (EffectInstance.Key); every bound
        // updater recomputes each frame (Update Skip 0: NiPSBoundUpdater's skip is then 1), as EffectInstance.QuadBound does
        Assert.That(count.GetValueOrDefault("mesh skin keyed without bone bound nodes"), Is.Zero);
        // and a mesh with a skin frame has them too: the frame needs no part in the bound EffectInstance.GiveMesh gives
        Assert.That(count.GetValueOrDefault("drawn on a skin frame") + count.GetValueOrDefault("clone with a skin frame")
                    + count.GetValueOrDefault("drawn on a skeleton without bone bounds"), Is.Zero);
        Assert.That(count.GetValueOrDefault("quad system updater skip not 0") + count.GetValueOrDefault("mesh system updater skip not 0"), Is.Zero);
    }
}
