using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The exp orb's two effects (CExpEffectInfo::Create and Finish, getexp.cpp): commonResource rows EFFECT_GET_EXP and
/// EFFECT_GET_EXP_END that name an effect file (the live check proves they spawn), on both data sets.</summary>
[DataFixture]
public class ExpOrbEffectTests {
    [DataCase("MS2_GMS2_DATA")]
    [DataCase("MS2_DATA")]
    [GameData]
    public void TheOrbAndTheEndEffectsAreCommonResourceRows(string data) {
        using var packs = new PackSet(DataSets.Dir());
        var t = Ms2.Ui.GameTables.Shared(packs, "en");
        foreach (var key in new[] { "EFFECT_GET_EXP", "EFFECT_GET_EXP_END" }) {
            string path = t.CommonResource(key);
            TestContext.Out.WriteLine($"{data}: {key} = {path}");
            Assert.That(path, Is.Not.Empty, key);
        }
    }
}
