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

    sealed class ScriptPane : ICinematicPane
    {
        public readonly List<string> Scripts = new();
        public bool Loaded { get; set; } = true;
        public void SetCinematic(int id, string text) { }
        public void SetOpening(string text, bool isOpening) { }
        public void SetIntro(string text) { }
        public void SetScript(string name, string text, string illust, int align) => Scripts.Add($"{name}|{text}|{illust}|{align}");
        public void HideScript() { }
        public void Close() { }
        public void SetSkip(bool on, string key, string label, bool skipVisible) { }
        public void SetSkipVisible(bool visible) { }
        public void SetCaption(Ms2.Net.Packets.CinematicPacket.Caption caption, string text1, string text2) { }
    }

    /// <summary>A talk line of a titled npc reaches the pane as "title name" with the ILLUST_PATH portrait; a line without an
    /// illustration gets "" (the cinematic wired from the tables, as the HUD wires it).</summary>
    [Test, GameData]
    public void ACinematicTalkShowsTheTitledSpeakerAndThePortraitPath()
    {
        var tables = GameTables.Shared(TestData.Packs(DataSets.Dir()), "en");
        int npc = 11000000;
        while (npc < 11010000 && (tables.NpcTitle(npc).Length == 0 || tables.NpcName(npc).Length == 0)) npc++;
        Assert.That(npc, Is.LessThan(11010000), "a titled npc in the 11000000 range");
        var pane = new ScriptPane();
        var c = new CutSceneCinematic { Pane = pane };
        c.SpeakFrom(tables);
        c.Apply(new Ms2.Net.Packets.CinematicPacket.Talk(npc, "Joddy_a", "line one", 1000, 1));
        c.Update(10_000);
        c.Apply(new Ms2.Net.Packets.CinematicPacket.Talk(npc, "", "line two", 1000, 0));
        c.Update(20_000);
        string who = tables.NpcTitle(npc) + " " + tables.NpcName(npc);
        Assert.That(pane.Scripts, Is.EqualTo(new[]
        {
            $"{who}|line one|{tables.CommonResource("ILLUST_PATH")}Joddy_a.dds|1",
            $"{who}|line two||0",
        }));
    }
}
