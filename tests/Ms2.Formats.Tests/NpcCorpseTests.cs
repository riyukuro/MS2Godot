using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// &lt;corpse&gt; (CNpcData m_corpse, npcdata.cpp:1700-1720): the hittable corpse's box size (width, depth, height), its added
/// offset, the name tag's offset, the rotation list and the corpse effect. CNpc::vfunc_125 (unit_14108e1e0_npcactorandvibrate.cpp:
/// 2136-2147) makes the corpse box of a row with hitAble from them; vfunc_50 (:2180-2197) turns it by the rotation entry of the
/// death sequence and places nothing when the list is empty. Over every row: each hittable corpse has a box with a width and a
/// height and a rotation entry, so every corpse box is placed. The depth is read as written: one KMS row has -250 (with added
/// 600, a box from -600 to -250 on its y), which the client makes as it is.
/// </summary>
[DataFixture]
public class NpcCorpseTests
{
    [Test, GameData]
    public void EveryHittableCorpseHasABoxWidthAHeightAndARotation()
    {
        using var packs = new PackSet(DataSets.Dir());
        var table = new NpcTable(packs);
        var hittable = table.Rows.Where(r => r.CorpseHitAble).ToList();
        TestContext.Out.WriteLine($"{DataSets.Name}: {table.Rows.Count()} npcs, {hittable.Count} hittable corpses, {hittable.Count(r => r.CollisionShape == "box")} with a box body, "
            + $"{table.Rows.Count(r => !string.IsNullOrEmpty(r.CorpseEffect))} corpse effects; "
            + string.Join(", ", hittable.Take(8).Select(r => $"{r.Id}[{r.CorpseWidth}x{r.CorpseDepth}x{r.CorpseHeight} +{r.CorpseAdded} tag {r.CorpseOffsetNametag} rot {string.Join("/", r.CorpseRotation)}]")));
        Assert.That(hittable, Is.Not.Empty, "the data has hittable corpses");
        foreach (var r in hittable)
        {
            Assert.That(r.CorpseWidth > 0 && r.CorpseHeight > 0 && r.CorpseDepth + r.CorpseAdded > 0, $"{r.Id}: corpse box {r.CorpseWidth}x{r.CorpseDepth}x{r.CorpseHeight} +{r.CorpseAdded}");
            Assert.That(r.CorpseRotation, Is.Not.Empty, $"{r.Id}: no corpse rotation");
        }
    }
}
