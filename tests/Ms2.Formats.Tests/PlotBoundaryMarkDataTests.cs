using System.Linq;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The data the own plot boundary marks take (Ms2.Ui.PlotBoundaryMarks): the two box distances of the cube map service's tick
/// (FUN_1410ca170, cubemapinformationservice_3.cpp:4996-5062), the timed show's length, and the mark's model, which the field
/// draws as an animated prop.
/// </summary>
[DataFixture]
public class PlotBoundaryMarkDataTests
{
    // PlotBoundaryMarks.Asset (FUN_1410cbb40's model, :4718-4719)
    const string Asset = "urn:gamebryo-scenegraph:Eff_Own_Ground_Mark_01";

    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void TheBoxDistancesAndTheMarkModelAreInTheData(string env)
    {
        using var packs = new PackSet(DataSets.Dir());
        var k = Ms2.Ui.FeatureElements.Constants(packs);
        int start = k.Int("UgcBoundaryStartDistance", -1), end = k.Int("UgcBoundaryEndDistance", -1);
        int duration = k.Int("DurationForBoundaryDisplay", -1);
        TestContext.Out.WriteLine($"{env}: start {start}, end {end}, duration {duration}");
        Assert.That((start, end, duration), Is.EqualTo((1, 7, 3000)), "the data's rows, not the compiled-in defaults");

        // FieldBuilder.ScenegraphModel finds the stem's file in the effect models
        string stem = Asset["urn:gamebryo-scenegraph:".Length..].ToLowerInvariant();
        string entry = packs.FindByFileName(FieldEntity.EffectArchive, stem + ".nif");
        Assert.That(entry, Is.Not.Null, $"{stem}.nif in {FieldEntity.EffectArchive}");
        var nif = NifFile.Load(new NifSpec(NifEnv.NifXml()), packs.Read(FieldEntity.EffectArchive, entry));
        var md = ModelData.Load(nif);
        var anim = KfAnimation.FromControllers(nif, loopWhenAnyLoops: true);
        Assert.That(anim, Is.Not.Null, "the mark animates itself");
        // FieldProps.TakesModel's test: a channel moves a node or a rigid mesh the model has
        Assert.That(anim.Channels.Keys.Any(n => md.BoneIndex(n) >= 0 || md.Meshes.Any(m => !m.Skinned && m.Name == n)), Is.True);
        Assert.That(anim.Duration, Is.EqualTo(1.7333f).Within(0.001f), "the client's 1.733 s loop");
    }
}
