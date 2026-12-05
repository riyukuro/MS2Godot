using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>A cinematic talk's nameplate and portrait (UICutSceneCinematic::Update, uicutscenecinematic.cpp:413).</summary>
[DataFixture]
public class CutSceneTalkNameplateTests
{
    [Test]
    public void ThePortraitIsTheIllustPathPlusNameWithoutANameNone()
    {
        Assert.That(CutSceneCinematic.TalkIllustPath("Illust/", "Joddy_a"), Is.EqualTo("Illust/Joddy_a.dds"));
        Assert.That(CutSceneCinematic.TalkIllustPath("Illust/", ""), Is.EqualTo(""));
        Assert.That(CutSceneCinematic.TalkIllustPath("Illust/", null), Is.EqualTo(""));
    }

    /// <summary>The speaker is the npc's title and name (FUN_1401aa6a0), so a titled npc is not shown by its bare name.</summary>
    [Test, GameData]
    public void ATitledNpcSpeaksUnderItsTitleAndName()
    {
        var tables = GameTables.Shared(TestData.Packs(DataSets.Dir()), "en");
        Assert.That(tables.CommonResource("ILLUST_PATH"), Is.Not.Empty);
        int titled = 0;
        for (int id = 11000000; id < 11010000 && titled < 20; id++)
        {
            if (tables.NpcTitle(id).Length == 0 || tables.NpcName(id).Length == 0) continue;
            titled++;
            Assert.That(tables.NpcNameWithTitle(id), Is.EqualTo(tables.NpcTitle(id) + " " + tables.NpcName(id)).And.Not.EqualTo(tables.NpcName(id)));
        }
        Assert.That(titled, Is.GreaterThan(0), "the data has titled npcs in the 11000000 range");
    }
}
