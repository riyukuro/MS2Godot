using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>CQuestMaskTable::LoadFile (@0x140765080, questmasktable.cpp:353): each &lt;mask&gt; element is gated by IsElementAvailable.</summary>
public class QuestMaskTableTests
{
    [Test]
    public void UnavailableMaskElementsAreDroppedFromDocuments()
    {
        var portalXml = XDocument.Parse(@"<ms2><field fieldID=""2000068"">
            <key id=""2"">
                <mask feature=""Off"" startQuestID=""100"" startQuestState=""1"" endQuestID=""100"" endQuestState=""1""/>
                <mask feature=""On"" startQuestID=""200"" startQuestState=""1"" endQuestID=""200"" endQuestState=""1""/>
            </key>
            <key id=""3"">
                <mask feature=""Off"" startQuestID=""300"" startQuestState=""1"" endQuestID=""300"" endQuestState=""1""/>
            </key>
        </field></ms2>");
        var npcXml = XDocument.Parse(@"<ms2><field fieldID=""52000088"">
            <key id=""11003088"">
                <mask feature=""Off"" startQuestID=""400"" startQuestState=""1"" endQuestID=""400"" endQuestState=""1""/>
                <mask feature=""On"" startQuestID=""500"" startQuestState=""1"" endQuestID=""500"" endQuestState=""1""/>
            </key>
        </field></ms2>");

        var table = new QuestMaskTable(portalXml, npcXml, e => (string)e.Attribute("feature") == "On");

        var p2 = table.Portal(2000068, 2);
        Assert.That(p2, Is.Not.Null);
        Assert.That(p2.Ranges.Select(r => r.StartQuest), Is.EqualTo(new[] { 200 }));
        Assert.That(table.Portal(2000068, 3), Is.Null, "key with only unavailable masks is not satisfied");

        var n = table.Npc(52000088, 11003088);
        Assert.That(n, Is.Not.Null);
        Assert.That(n.Ranges.Select(r => r.StartQuest), Is.EqualTo(new[] { 500 }));
    }

    [Test]
    public void FeatureElementsIsAvailableFiltersFeatureAndLocaleMasks()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ms2-questmask-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, "Resource"));
            var tableDir = Path.Combine(dir, "Xml", "table");
            Directory.CreateDirectory(tableDir);
            File.WriteAllText(Path.Combine(tableDir, "feature_setting.xml"), @"<ms2><setting type=""Live"" KR=""30""/></ms2>");
            File.WriteAllText(Path.Combine(tableDir, "feature.xml"),
                @"<ms2><feature name=""OnFeat"" KR=""5""/><feature name=""OffFeat"" KR=""50""/></ms2>");
            var portalXml = XDocument.Parse(@"<ms2><field fieldID=""2000068"">
                <key id=""2"">
                    <mask feature=""OffFeat"" startQuestID=""100"" startQuestState=""1"" endQuestID=""100"" endQuestState=""1""/>
                    <mask locale=""ZZ"" startQuestID=""150"" startQuestState=""1"" endQuestID=""150"" endQuestState=""1""/>
                    <mask feature=""OnFeat"" startQuestID=""200"" startQuestState=""1"" endQuestID=""200"" endQuestState=""1""/>
                </key>
                <key id=""9"">
                    <mask locale=""ZZ"" startQuestID=""250"" startQuestState=""1"" endQuestID=""250"" endQuestState=""1""/>
                </key>
            </field></ms2>");
            var npcXml = XDocument.Parse(@"<ms2><field fieldID=""52000088"">
                <key id=""11003088"">
                    <mask feature=""OffFeat"" startQuestID=""300"" startQuestState=""1"" endQuestID=""300"" endQuestState=""1""/>
                    <mask feature=""OnFeat"" startQuestID=""400"" startQuestState=""1"" endQuestID=""400"" endQuestState=""1""/>
                </key>
            </field></ms2>");

            var packs = new PackSet(dir);
            var masks = new QuestMaskTable(portalXml, npcXml, e => Ms2.Ui.FeatureElements.IsAvailable(packs, e));

            var p2 = masks.Portal(2000068, 2);
            Assert.That(p2, Is.Not.Null);
            Assert.That(p2.Ranges.Select(r => r.StartQuest), Is.EqualTo(new[] { 200 }));
            Assert.That(masks.Portal(2000068, 9), Is.Null, "other-locale mask is dropped");

            var n = masks.Npc(52000088, 11003088);
            Assert.That(n, Is.Not.Null);
            Assert.That(n.Ranges.Select(r => r.StartQuest), Is.EqualTo(new[] { 400 }));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }
}
