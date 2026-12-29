using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The highest character level (<see cref="LevelCap"/>): the client's feature ladder, held to the files' characterMaxLevel.</summary>
[DataFixture]
public class LevelCapTests
{
    [Test]
    public void TheLadderGivesTheHighestFeatureThatIsOn()
    {
        Assert.That(LevelCap.Of(_ => true, 0), Is.EqualTo(99));
        Assert.That(LevelCap.Of(_ => false, 0), Is.EqualTo(50));
        Assert.That(LevelCap.Of(f => f is "ExtendLevel55" or "ExtendLevel70", 0), Is.EqualTo(70));
    }

    [Test]
    public void TheFilesHighestRowHoldsItDownAndNeverUp()
    {
        Assert.That(LevelCap.MostOf(new[] { "60", "99", "" }), Is.EqualTo(99));
        Assert.That(LevelCap.MostOf(System.Array.Empty<string>()), Is.Zero);
        Assert.That(LevelCap.Of(_ => true, 99), Is.EqualTo(99));
        Assert.That(LevelCap.Of(_ => true, 40), Is.EqualTo(40));
        Assert.That(LevelCap.Of(_ => false, 99), Is.EqualTo(50));
    }

    /// <summary>99 on the official Korean and global files; below that only where every row says so.</summary>
    [Test]
    [GameData]
    public void TheOfficialFilesStayAtNinetyNine()
    {
        using var packs = new Ms2.Formats.Pack.PackSet(DataSets.Dir());
        int cap = LevelCap.Of(packs);
        TestContext.Out.WriteLine($"{DataSets.Var}: {cap}");
        if (packs.Exists("Resource/Gfx", "uirewarddashboarddialog.gfx")) Assert.That(cap, Is.LessThan(99));
        else Assert.That(cap, Is.EqualTo(99));
    }
}
