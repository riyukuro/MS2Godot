using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The global client's groggy table (@gms 0x14029d450). The Korean data has the same rows, though its client has no such state.</summary>
[DataFixture]
public class GroggyTableTests
{
    [Test]
    [GameData]
    public void TheSurvivalMapsHaveARow()
    {
        using var packs = new PackSet(DataSets.Dir());
        var table = new GroggyTable(packs);
        Assert.That(table.Rows, Is.Not.Empty);
        foreach (int map in new[] { 82000002, 82000003 })
        {
            var row = table.Get(map);
            Assert.That(row, Is.Not.Null, $"map {map}");
            Assert.That(row.Interval, Is.EqualTo(10000));
            Assert.That(row.Hp, Is.GreaterThan(0));
            Assert.That(row.FillHp, Is.EqualTo(0.6f).Within(1e-6));
        }
        Assert.That(table.Get(2000062), Is.Null);
    }
}
