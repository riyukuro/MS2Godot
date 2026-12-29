using System.Linq;
using System.Text;
using System.Xml.Linq;
using Ms2.Formats.Options;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The graphics page's two shadow rows (<see cref="ShadowOptions"/>) against the client's one stored value.</summary>
[DataFixture]
public class ShadowOptionsTests
{
    /// <summary>Every stored value is shown as what it looks like and comes back unchanged when nothing is touched.</summary>
    [Test]
    public void EveryStoredLevelComesBackAsItWas([Range(0, 4)] int level, [Values(ShadowOptions.Low, ShadowOptions.Medium, ShadowOptions.High)] int quality)
    {
        int entry = ShadowOptions.EntryOf(level, quality);
        Assert.That(entry, Is.EqualTo(level >= 2 ? quality : 0));
        Assert.That(ShadowOptions.LevelOf(entry > 0, ShadowOptions.Round(level), level), Is.EqualTo(level));
    }

    [TestCase(0, false, 0), TestCase(0, true, 1), TestCase(ShadowOptions.Low, true, 2), TestCase(ShadowOptions.High, false, 3)]
    public void TheTwoRowsGiveTheClientsLevels(int entry, bool round, int level)
    {
        for (int was = 0; was <= 4; was++)
            Assert.That(ShadowOptions.LevelOf(entry > 0, round, was), Is.EqualTo(was == 4 && level == 3 ? 4 : level), "from " + was);
    }

    /// <summary>The rows say what the client's own table does: at which levels its houses and trees cast, and at which its characters
    /// and monsters have the round shadow.</summary>
    [Test]
    [GameData]
    public void TheRowsAgreeWithTheClientsTable()
    {
        using var packs = new PackSet(DataSets.Dir());
        var t = GraphicOptionTable.Parse(XDocument.Parse(Encoding.UTF8.GetString(packs.Read("Xml", "table/graphicoption.xml")).TrimStart('\uFEFF')));
        for (int level = 0; level <= 4; level++)
        {
            Assert.That(ShadowOptions.SunCasts(level), Is.EqualTo(level >= t.ShadowOption(GraphicOptionTable.MapObject)), $"sun at {level}");
            foreach (string kind in new[] { GraphicOptionTable.MyPC, GraphicOptionTable.PC, GraphicOptionTable.Monster, GraphicOptionTable.BossMonster })
                Assert.That(ShadowOptions.Round(level), Is.EqualTo(level >= t.ShadowOptionOffset(kind) && level < t.ShadowOption(kind)), $"{kind} at {level}");
        }
    }

    [Test]
    public void TheQualityReadsBackFromItsText()
    {
        foreach (int q in new[] { ShadowOptions.Low, ShadowOptions.Medium, ShadowOptions.High })
            Assert.That((ShadowOptions.Parse(ShadowOptions.ConfigName(q).ToUpperInvariant() + " ", out bool known), known), Is.EqualTo((q, true)));
        Assert.That((ShadowOptions.Parse(null, out bool unset), unset), Is.EqualTo((ShadowOptions.High, true)));
        Assert.That((ShadowOptions.Parse("ultra", out bool other), other), Is.EqualTo((ShadowOptions.High, false)));
    }

    /// <summary>High is the client's map. Medium halves every map and still takes the double square on a small card; low has one square
    /// with one map for each view, never the fitted one, and is the only one whose fitted map (free camera) is a quarter. Every map is
    /// a power of two: the engine would round another up.</summary>
    [TestCase(ShadowOptions.High, new[] { 2048, 4096, 4096 }, 2048), TestCase(ShadowOptions.Medium, new[] { 1024, 2048, 2048 }, 2048), TestCase(ShadowOptions.Low, new[] { 512, 512, 1024 }, 512)]
    public void TheQualitiesGiveTheirMaps(int quality, int[] sides, int turnedOnSmallCard)
    {
        var level = ShadowOptions.MapOf(quality);
        static SeenArea Wide(float width) { var a = SeenArea.None; a.Add(new System.Numerics.Vector2(0, 0)); a.Add(new System.Numerics.Vector2(width, 100)); return a; }
        int Side(float width, bool small) => SunShadowBox.SizeFor(Wide(width), small, level) is var size && size == SunShadowBox.Fitted ? level.MapSide(4096) : level.MapSide(size);
        Assert.That(new[] { Side(3000, false), Side(6000, false), level.MapSide(4096) }, Is.EqualTo(sides));
        Assert.That(Side(6000, true), Is.EqualTo(turnedOnSmallCard));
        Assert.That(SunShadowBox.SizeFor(Wide(9000), false, level) == SunShadowBox.Fitted, Is.EqualTo(quality != ShadowOptions.Low));
        foreach (int side in sides) Assert.That(System.Numerics.BitOperations.IsPow2(side), Is.True);
    }
}
