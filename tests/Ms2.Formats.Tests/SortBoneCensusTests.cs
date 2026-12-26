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
    public void BoundsOnBonesWithoutABind([Values("Effect", "Npc")] string name)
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

    /// <summary>
    /// Where a bound's radius could turn negative: NiBound::Update scales it by the node's own scale (NiTransform::m_fScale), and a
    /// mirror held in the rotation leaves it positive. The renderer has only the product and takes the sign of its determinant, which is
    /// the same as long as no rotation mirrors: none does (nor in Map, Item, Character and Tool, read once). Effects key scales below 0.
    /// </summary>
    [Test, GameData]
    public void MirroredBounds([Values("Effect", "Npc")] string name)
    {
        using var packs = new PackSet(DataSets.Dir());
        var spec = new NifSpec(NifEnv.NifXml());
        string archive = "Resource/Model/" + name;
        int files = 0, frames = 0, scale = 0, turn = 0, keys = 0;
        var examples = new List<string>();
        foreach (var entry in packs.List(archive).Where(e => e.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)))
        {
            void See(Xform x, string what)
            {
                frames++;
                var r = x.R;
                double det = r[0] * (r[4] * r[8] - r[5] * r[7]) - r[1] * (r[3] * r[8] - r[5] * r[6]) + r[2] * (r[3] * r[7] - r[4] * r[6]);
                if (x.S < 0) scale++;
                if (det < 0) turn++;
                if ((x.S < 0 || det < 0) && examples.Count < 8) examples.Add($"{entry} {what} s {x.S:0.###} det {det:0.###}");
            }
            try
            {
                var f = NifFile.Load(spec, packs.Read(archive, entry));
                if (name == "Effect")
                {
                    var sc = EffectScene.Load(f);
                    foreach (var n in sc.Nodes)
                    {
                        See(n.Local, "node " + n.Name);
                        if (n.Anim?.S is { } ks && n.AnimCtl is { } ctl && Enumerable.Range(0, 65).Any(i => ks(ctl.Start + (ctl.Stop - ctl.Start) * i / 64) < 0)) { keys++; if (examples.Count < 8) examples.Add($"{entry} node {n.Name} keyed below 0"); }
                    }
                    foreach (var m in sc.Meshes) if (m.SkinFrame is { } sf) See(sf, "skin frame");
                }
                else
                {
                    var md = ModelData.Load(f);
                    foreach (var b in md.Bones) See(b.World, "bone " + b.Name);
                    foreach (var m in md.Meshes) { See(m.Local, "mesh " + m.Name); See(m.BoundToRoot, "bound " + m.Name); See(m.BoneBoundsToRoot, "bone bounds " + m.Name); }
                }
            }
            catch (Exception e) when (e is NotSupportedException or ArgumentOutOfRangeException) { continue; }
            files++;
        }
        TestContext.Out.WriteLine($"{DataSets.Var} {name}: {files} files, {frames} frames; scale below 0: {scale}, mirrored rotation: {turn}, scale keys below 0 on {keys} nodes; {string.Join("; ", examples)}");
        Assert.That(files, Is.Positive);
        Assert.That(turn, Is.Zero);
    }
}
