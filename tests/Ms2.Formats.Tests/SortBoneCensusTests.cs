using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>Census of the blended skins with bone bounds (ModelMesh.BoneBounds), whose alpha sort sphere is merged from their
/// bones: how many bounds are on a bone the skin has no bind for (SkinJointMap.Used), and how many bones a sphere takes.</summary>
[DataFixture]
public class SortBoneCensusTests
{
    [Test, GameData]
    public void BoundsOnBonesWithoutABind([Values("Effect", "Npc", "Map", "Item", "Character", "Tool")] string name)
    {
        using var packs = new PackSet(DataSets.Dir());
        var spec = new NifSpec(NifEnv.NifXml());
        string archive = "Resource/Model/" + name;
        int files = 0, skins = 0, bounds = 0, unbound = 0, unboundRadius = 0, most = 0, mostUnbound = 0, twice = 0, extraSkins = 0;
        var examples = new List<string>();
        foreach (var entry in packs.List(archive).Where(e => e.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)))
        {
            IEnumerable<ModelMesh> meshes;
            try
            {
                var f = NifFile.Load(spec, packs.Read(archive, entry));
                meshes = name == "Effect" ? EffectScene.Load(f).Meshes.Select(m => m.Mesh) : ModelData.Load(f).Meshes;
            }
            catch (Exception e) when (e is NotSupportedException or ArgumentOutOfRangeException) { continue; }
            files++;
            foreach (var m in meshes)
            {
                if (m.Blend == BlendForm.Opaque || m.NoSort || m.Shimmer || m.BoneBounds is not { Count: > 0 } bb || m.SkinJoints is not { } map) continue;
                skins++; bounds += bb.Count; most = Math.Max(most, bb.Count);
                var used = map.Used.ToHashSet();
                int none = bb.Count(b => !used.Contains(b.Bone));
                if (bb.Select(b => b.Bone).Distinct().Count() != bb.Count) twice++;
                if (none == 0) continue;
                extraSkins++; unbound += none; mostUnbound = Math.Max(mostUnbound, none);
                unboundRadius += bb.Count(b => !used.Contains(b.Bone) && b.Bound[3] != 0);
                if (examples.Count < 4) examples.Add($"{entry} [{m.Name}] {none} of {bb.Count}");
            }
        }
        TestContext.Out.WriteLine($"{DataSets.Var} {name}: {files} files, {skins} blended skins with {bounds} bone bounds (most {most}); without a bind: {unbound} in {extraSkins} skins (most {mostUnbound}), {unboundRadius} of them with a radius; a bone twice: {twice}; {string.Join("; ", examples)}");
        Assert.That(files, Is.Positive);
        // the renderer makes the sphere from the bones the skin is drawn with: one without a bind would leave the draw unsorted
        Assert.That(unbound, Is.Zero);
    }
}
