using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// the skill visibility gap 3 — level/consume: GMS2 skill/10/10100091.xml level 1 has &lt;consume money="0"&gt;&lt;stat ep="40"/&gt;;
/// SkillDataTable reads level@sp/@ep/@meso only, so the 40 EP is 0. KMS skilldata/101.xml level 1 carries ep="40" and is
/// unchanged.
/// </summary>
[DataFixture]
public class RcSkillvisConsumeTests
{
    [Test]
    [GameData("kms")]
    public void TheKmsLevelKeepsItsEp()
    {
        using var packs = new PackSet(DataSets.Dir());
        var lv = GameTables.Shared(packs, "en").Skills.Skills.GetSkillLevelData(10100091, 1);
        Assert.That(lv, Is.Not.Null, "kms skilldata/101.xml skill 10100091 level 1");
        Assert.That(lv.Ep, Is.EqualTo(40), "level@ep=40");
    }

    [Test]
    [GameData("gms2")]
    public void TheGms2LevelReadsItsConsumeBlock()
    {
        using var packs = new PackSet(DataSets.Dir());
        var lv = GameTables.Shared(packs, "en").Skills.Skills.GetSkillLevelData(10100091, 1);
        Assert.That(lv, Is.Not.Null, "gms/skill/10/10100091.xml level 1");
        Assert.That(lv.Ep, Is.EqualTo(40), "consume/stat ep=\"40\"");
        Assert.That(lv.Sp, Is.EqualTo(0));
        Assert.That(lv.Meso, Is.EqualTo(0), "consume money=\"0\"");
    }

    /// <summary>GMS2 skill 10000001 level 1: beginCondition cooldownTime="0.4" reads as 400 ms. The mapping is the data shape (seconds to ms),
    /// not a recording (SkillTable.ToSkillRows says the cooldown mapping has no recording to check against).</summary>
    [Test]
    [GameData("gms2")]
    public void TheGms2LevelReadsItsCooldownTime()
    {
        using var packs = new PackSet(DataSets.Dir());
        var lv = GameTables.Shared(packs, "en").Skills.Skills.GetSkillLevelData(10000001, 1);
        Assert.That(lv, Is.Not.Null);
        Assert.That(lv.CooldownMs, Is.EqualTo(400u), "round(beginCondition@cooldownTime 0.4 * 1000)");
    }
}
