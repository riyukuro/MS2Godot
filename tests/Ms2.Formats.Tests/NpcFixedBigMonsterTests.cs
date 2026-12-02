using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// fixed_big_monster: property tag 0x11 (CNpcData::HasPropertyTag(0x11), npcdata.cpp:1363). A hit on such an npc keeps the
/// packet's hit point (FUN_14145e1a0's bAttach, magicdata.cpp:866) and its damage number appears there
/// (scenestategame.cpp:5645). <see cref="NpcRow.FixedBigMonster"/> is that test over every row.
/// </summary>
[DataFixture]
public class NpcFixedBigMonsterTests
{
    [Test, GameData]
    public void EveryRowWithTheTagIsFixedBigAndNoOtherRowIs()
    {
        using var packs = new PackSet(DataSets.Dir());
        var table = new NpcTable(packs);
        var tagged = table.Rows.Where(r => r.PropertyTags.Any(t => t.Equals("fixed_big_monster", StringComparison.OrdinalIgnoreCase))).Select(r => r.Id).ToList();
        var flagged = table.Rows.Where(r => r.FixedBigMonster).Select(r => r.Id).ToList();
        TestContext.Out.WriteLine($"{DataSets.Name}: {table.Rows.Count()} npcs, fixed_big_monster on {string.Join(",", tagged)}");
        Assert.That(flagged, Is.EquivalentTo(tagged));
        Assert.That(tagged, Is.Not.Empty, "the data has npcs with the tag");
    }
}
