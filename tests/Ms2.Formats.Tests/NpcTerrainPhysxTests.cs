using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// terrain_physx: property tag 0x13 (npcdata.cpp:1367). CNpc::NxTerrainPhsyx (unit_14108e1e0_npcactorandvibrate.cpp:2293), run
/// at the end of CNpc::BuildCollision (:1688), makes a terrain-group box of the row's collision size for an npc with the tag and
/// a "box" collision shape; any other npc gets none. <see cref="NpcRow.HasTerrainBox"/> is that test over every row.
/// </summary>
[DataFixture]
public class NpcTerrainPhysxTests
{
    [Test, GameData]
    public void EveryRowWithTheTagAndABoxShapeHasATerrainBoxAndNoOtherRowDoes()
    {
        using var packs = new PackSet(DataSets.Dir());
        var table = new NpcTable(packs);
        var tagged = table.Rows.Where(r => r.PropertyTags.Any(t => t.Equals("terrain_physx", StringComparison.OrdinalIgnoreCase))).ToList();
        var boxed = table.Rows.Where(r => r.HasTerrainBox).Select(r => r.Id).ToList();
        var wanted = tagged.Where(r => r.CollisionShape == "box").Select(r => r.Id).ToList();
        TestContext.Out.WriteLine($"{DataSets.Name}: {table.Rows.Count()} npcs, terrain_physx on {string.Join(",", tagged.Select(r => $"{r.Id}[{r.CollisionShape} {r.CollisionWidth}x{r.CollisionDepth}x{r.CollisionHeight}]"))}");
        Assert.That(boxed, Is.EquivalentTo(wanted));
        Assert.That(tagged, Is.Not.Empty, "the data has npcs with the tag");
        foreach (var r in tagged.Where(r => r.CollisionShape == "box"))
            Assert.That(r.CollisionWidth > 0 && r.CollisionDepth > 0 && r.CollisionHeight > 0, $"{r.Id} has a box with a size");
    }
}
