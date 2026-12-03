using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// A node's name in a nif is any string or none (NiObjectNET name; GetObjectByName only compares names, NiNode.cpp:732-750),
/// but Skeleton3D.AddBone refuses an empty name and one with ':' or '/', and the bones after it then shift down by one.
/// <see cref="ModelBone.SkeletonName"/> is the name a skeleton takes; <see cref="ModelBone.Name"/> stays the file's.
/// </summary>
[DataFixture]
public class BoneNameTests
{
    static readonly string[] Archives = { "Resource/Model/Map", "Resource/Model/Item", "Resource/Model/Character", "Resource/Model/Npc", "Resource/Model/Path", "Resource/Model/Tool", "Resource/Model/Effect" };

    static ModelBone Bone(string name, int block) => new() { Name = name, FileName = name, Block = block };

    [Test]
    public void RefusedNamesGetOnesTheSkeletonTakes()
    {
        var bones = new List<ModelBone> { Bone("Bip01", 3), Bone("", 4), Bone("EYA:0", 5), Bone("a/b", 6), Bone("EYA_0", 7), Bone("", 8), Bone(null, 9) };
        SkeletonNames.Assign(bones);
        Assert.That(bones.Select(b => b.SkeletonName), Is.EqualTo(new[] { "Bip01", "blk4", "EYA_0#5", "a_b", "EYA_0", "blk8", "blk9" }));
        Assert.That(bones.Select(b => b.Name), Is.EqualTo(new[] { "Bip01", "", "EYA:0", "a/b", "EYA_0", "", null }), "the file's names stay");
        Assert.That(bones.Select(b => b.SkeletonName), Is.Unique);
        Assert.That(bones.Select(b => b.SkeletonName), Is.All.Matches<string>(SkeletonNames.Accepted));
    }

    [Test]
    public void SafeIsTheNameAssignGives()
    {
        Assert.That(SkeletonNames.Safe("EYA:0"), Is.EqualTo("EYA_0"));
        Assert.That(SkeletonNames.Safe("a/b:c"), Is.EqualTo("a_b_c"));
        Assert.That(SkeletonNames.Safe("Bip01 Head"), Is.EqualTo("Bip01 Head"));
        Assert.That(SkeletonNames.Safe(""), Is.EqualTo(""));
        Assert.That(SkeletonNames.Safe(null), Is.Null);
        var bones = new List<ModelBone> { Bone("EYA:0", 5) };
        SkeletonNames.Assign(bones);
        Assert.That(bones[0].SkeletonName, Is.EqualTo(SkeletonNames.Safe("EYA:0")));
    }

    [Test]
    public void AcceptedNamesAreLeftAlone()
    {
        var bones = new List<ModelBone> { Bone("Bip01 L Hand", 1), Bone("Dummy_01#7", 2) };
        SkeletonNames.Assign(bones);
        Assert.That(bones[0].SkeletonName, Is.SameAs(bones[0].Name));
        Assert.That(bones[1].SkeletonName, Is.SameAs(bones[1].Name));
    }

    /// <summary>
    /// Every model nif in the model archives: each bone's skeleton name is one the engine takes, no two bones share one, and a
    /// name the engine takes is the file's name. The models with a refused name in the shipped data (restore and GMS2 alike)
    /// are listed below: each listed model the data has must give those names; a model a later data set adds with such a name
    /// is printed, not failed (the rules above already hold for it).
    /// </summary>
    [Test, GameData]
    public void EveryModelsBonesHaveSkeletonNames()
    {
        using var packs = new PackSet(DataSets.Dir());
        var spec = new NifSpec(NifEnv.NifXml());
        var renamed = new SortedSet<string>(StringComparer.Ordinal);
        var loaded = new HashSet<string>(StringComparer.Ordinal);
        int models = 0, bones = 0, empty = 0, badChar = 0, repeated = 0;
        foreach (var archive in Archives)
            foreach (var entry in packs.List(archive).Where(e => e.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)))
            {
                ModelData md;
                try { md = ModelData.Load(NifFile.Load(spec, packs.Read(archive, entry))); } catch (Exception) { continue; }
                models++;
                loaded.Add($"{archive}/{entry}");
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var b in md.Bones)
                {
                    bones++;
                    if (!SkeletonNames.Accepted(b.SkeletonName)) Assert.Fail($"{archive}/{entry}: bone '{b.Name}' keeps a refused name '{b.SkeletonName}'");
                    if (!seen.Add(b.SkeletonName)) { repeated++; Assert.Fail($"{archive}/{entry}: two bones are called '{b.SkeletonName}'"); }
                    if (SkeletonNames.Accepted(b.Name)) { Assert.That(b.SkeletonName, Is.EqualTo(b.Name), $"{archive}/{entry}"); continue; }
                    if (string.IsNullOrEmpty(b.Name)) empty++; else badChar++;
                    renamed.Add($"{archive}/{entry} #{b.Block} '{b.Name}' -> '{b.SkeletonName}'");
                }
            }
        TestContext.Out.WriteLine($"{DataSets.Var}: {models} models, {bones} bones; refused names: {empty} empty, {badChar} with ':' or '/'; {repeated} repeated");
        foreach (var r in renamed) TestContext.Out.WriteLine("  " + r);
        Assert.That(models, Is.GreaterThan(0), "no model loaded");
        var known = new[]
        {
            "Resource/Model/Effect/ch/fly/flytypei_mirinda_idle_a.nif #346 'EYA:0' -> 'EYA_0'",
            "Resource/Model/Effect/ch/fly/flytypei_mirinda_run_a.nif #435 'EYA:0' -> 'EYA_0'",
            "Resource/Model/Map/henesys/indoor/he_in_prop_sheepparasol_b01.nif #10 '' -> 'blk10'",
            "Resource/Model/Map/orient/field/or_fi_cubric_bamboohouse_a01_f.nif #9 '' -> 'blk9'",
            "Resource/Model/Map/orient/field/or_fi_cubric_bamboohouse_a01_m.nif #10 '' -> 'blk10'",
            "Resource/Model/Map/orient/field/or_fi_cubric_bamboohouse_a01_t.nif #9 '' -> 'blk9'",
            "Resource/Model/Map/orient/field/or_fi_cubric_bamboohouse_a02_m.nif #9 '' -> 'blk9'",
            "Resource/Model/Map/orient/field/or_fi_cubric_bamboohouse_a02_t.nif #9 '' -> 'blk9'",
            "Resource/Model/Map/royalcity/indoor/ry_in_prop_chair_b01.nif #10 '' -> 'blk10'",
            "Resource/Model/Npc/23/23000097/23000097_b_carparadeblackbean.nif #515 'EYA:0' -> 'EYA_0'",
        };
        var expected = known.Where(r => loaded.Contains(r[..r.IndexOf(" #", StringComparison.Ordinal)])).ToList();
        foreach (var r in renamed.Except(known)) TestContext.Out.WriteLine("  not in the shipped list: " + r);
        Assert.That(renamed, Is.SupersetOf(expected), "a listed model no longer gives its names");
    }
}
