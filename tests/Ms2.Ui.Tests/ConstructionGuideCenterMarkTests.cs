using Ms2.Formats.Pack;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The local construction guide's centerMark (CConstructionGuideObject ctor and FUN_1410a2440, cubecraft_1.cpp:507-508,
/// :618-635): the CommonResource nif and its ground drop.</summary>
[DataFixture]
public class ConstructionGuideCenterMarkTests
{
    [Test]
    public void TheMarkSitsOnTheGroundHitBelowTheLiftNode()
    {
        // guide at z 1000: lift node at 900, ray from 800 hits the ground 50 below it (z 750); the mark's lift-local z
        float z = CubeCraftState.ConstructionGuide.CenterMarkZ(50f);
        Assert.That(z, Is.EqualTo(-150f));
        Assert.That(1000f + CubeCraftState.ConstructionGuide.LiftNodeZ + z,
            Is.EqualTo(1000f - CubeCraftState.ConstructionGuide.CenterMarkRayDrop - 50f));
    }

    [Test, GameData]
    public void TheCenterMarkIsAModelInThePacks()
    {
        using var packs = new PackSet(DataSets.Dir());
        string path = GameTables.Shared(packs, "en").CommonResource(CubeCraftState.ConstructionGuide.CenterMarkKey);
        TestContext.Out.WriteLine($"centerMark = '{path}'");
        Assert.That(path, Is.Not.Empty);
        var at = ItemData.ModelPackEntry(path);
        Assert.That(at, Is.EqualTo(("Resource/Model/Effect", "BG/Test/Eff_Center_Mark_02.nif")), path);
        Assert.That(packs.Exists(at.Value.Pack, at.Value.Entry.ToLowerInvariant()), Is.True, path);
    }
}
