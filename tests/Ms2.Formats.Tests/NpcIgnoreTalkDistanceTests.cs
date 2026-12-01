using System.Globalization;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// ignore_talk_distance: property tag 0x1a (npcdata.cpp:1381). CNpc::IsInTalkRange (unit_14108e1e0_npcactorandvibrate.cpp:1379)
/// is then always true. The talk range check read the tag as HasTag("26"), a name no row carries, so it never matched.
/// <see cref="NpcRow.IgnoreTalkDistance"/> is true for exactly the rows whose environment lists the tag.
/// </summary>
[DataFixture]
public class NpcIgnoreTalkDistanceTests
{
    [Test, GameData]
    public void EveryRowListingTheTagIgnoresTheTalkDistanceAndNoOtherDoes()
    {
        using var packs = new PackSet(DataSets.Dir());
        var table = new NpcTable(packs);
        var wanted = new List<int>();
        foreach (var row in table.Rows)
            if (row.PropertyTags.Any(t => t.Equals("ignore_talk_distance", StringComparison.OrdinalIgnoreCase))) wanted.Add(row.Id);
        var got = table.Rows.Where(r => r.IgnoreTalkDistance).Select(r => r.Id).ToList();
        TestContext.Out.WriteLine($"{DataSets.Name}: {table.Rows.Count()} npcs, ignore_talk_distance on {string.Join(",", got)}");
        Assert.That(got, Is.EquivalentTo(wanted));
        Assert.That(got, Is.Not.Empty, "the data has npcs with the tag");
        Assert.That(table.Rows.Any(r => r.HasTag("26")), Is.False, "no row lists the tag by number: the old HasTag(\"26\") never matched");
    }
}
