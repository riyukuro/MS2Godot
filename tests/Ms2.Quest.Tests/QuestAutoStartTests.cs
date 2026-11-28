using System.Xml.Linq;
using Ms2.Formats.Pack;
using NUnit.Framework;
using Ctx = Ms2.Quest.Tests.QuestRulesTests.Ctx;

namespace Ms2.Quest.Tests;

/// <summary>
/// The client's Quest mode 8 list (CQuestManager::FUN_1416d3250, questmanager_2.cpp @0x1416d3250): the auto start quests of
/// GetAutoStartAndMapQuestIds (questdata.cpp @0x14074d080; m_128/m_1f8 built at :2416, :2453-2458) that pass vfunc_1 and
/// FUN_140746e60 (questdata.cpp @0x140746e60). The old code had no list: no auto start quest was ever asked for.
/// </summary>
public class QuestAutoStartTests
{
    static QuestTable Table(string quests)
    {
        var t = new QuestTable("", null);
        t.AddQuests(XDocument.Parse("<ms2>" + quests + "</ms2>"));
        t.BuildIndexes();
        return t;
    }

    static string Quest(int id, string basic = "", string require = "", string more = "") =>
        $@"<quest id=""{id}""><basic {basic} /><require {require} />{more}</quest>";

    static QuestRecord Rec(int id, int state) => new(id, state, 0, 0, 0, false, false);

    [Test]
    public void AnAutoStartQuestIsAskedForOnceItsPreviousQuestIsRewarded()
    {
        var t = Table(Quest(9, @"questType=""0""") + Quest(10, @"questType=""0"" autoStart=""1""", @"quest=""9"""));
        var ctx = new Ctx { FieldId = 2000001 };
        var rules = new QuestRules(t, ctx);
        Assert.That(rules.AutoStartQuests(2000001), Is.Empty, "the previous quest is not done");
        ctx.Records[9] = Rec(9, 1);
        Assert.That(rules.AutoStartQuests(2000001), Is.Empty, "the previous quest is only taken");
        ctx.Records[9] = Rec(9, 2);
        Assert.That(rules.AutoStartQuests(2000001), Is.EqualTo(new[] { 10 }));
        ctx.Records[10] = Rec(10, 1);
        Assert.That(rules.AutoStartQuests(2000001), Is.Empty, "taken already (FUN_140747350)");
    }

    [Test]
    public void LockedTypeEightAndTenAndQuestsWithoutAutoStartAreNeverAskedFor()
    {
        var t = Table(Quest(1, @"questType=""0"" autoStart=""1"" locking=""1""") + Quest(2, @"questType=""8"" autoStart=""1""")
                      + Quest(3, @"questType=""10"" autoStart=""1""") + Quest(4, @"questType=""0""") + Quest(5, @"questType=""1"" autoStart=""1"""));
        Assert.That(new QuestRules(t, new Ctx { FieldId = 2000001 }).AutoStartQuests(2000001), Is.EqualTo(new[] { 5 }));
    }

    [Test]
    public void AGuideQuestNeedsGuideTypeLevelAndAFieldMissionOnlyItsOwnField()
    {
        var t = Table(Quest(1, @"questType=""3"" autoStart=""1""", more: @"<guide guideType=""level"" />")
                      + Quest(2, @"questType=""3"" autoStart=""1""", more: @"<guide guideType=""level_boost"" />")
                      + Quest(3, @"questType=""4"" autoStart=""1""", more: @"<progressMap progressMap=""2000002"" />"));
        Assert.That(new QuestRules(t, new Ctx { FieldId = 2000001 }).AutoStartQuests(2000001), Is.EqualTo(new[] { 1 }));
        Assert.That(new QuestRules(t, new Ctx { FieldId = 2000002 }).AutoStartQuests(2000002), Is.EqualTo(new[] { 1, 3 }));
    }

    // The main quest's auto start quests that are not locked (the census chain): each starts with no talk once its
    // previous quests are rewarded. KMS 27, GMS2 the 11 its data has.
    static readonly int[] Kms =
    {
        50001737, 50001740, 40002660, 40002671, 40002680, 40002685, 10002789, 10002812, 50100110, 50100660, 50100840,
        50100880, 10003210, 10003250, 10003390, 10003408, 10003421, 10003422, 10003423, 10003427, 10003430, 10003431,
        10003448, 10003449, 10003456, 10003457, 10003461,
    };
    static readonly int[] Gms2 =
    {
        50001737, 50001740, 40002660, 40002671, 40002680, 40002685, 10002789, 10002812, 50100110, 50100840, 50100880,
    };

    static void ChainQuestsAreAskedFor(string env, string locale, int[] ids)
    {
        var data = System.Environment.GetEnvironmentVariable(env);
        if (string.IsNullOrEmpty(data) || !System.IO.Directory.Exists(data)) Assert.Ignore($"{env} is not set");
        var t = QuestTable.Load(new PackSet(data), new[] { "en" }, locale, _ => true);
        foreach (int id in ids)
        {
            var d = t.Quest(id);
            Assert.That(d, Is.Not.Null, $"{id} has data");
            int field = d.Fields.Length > 0 ? (int)d.Fields[0] : 2000001;
            var ctx = new Ctx { FieldId = field, Level = System.Math.Max(d.Require.Level, d.Level), JobGroup = d.Require.Job.Length > 0 ? d.Require.Job[0] : 10 };
            var rules = new QuestRules(t, ctx);
            Assert.That(rules.AutoStartQuests(field), Does.Not.Contain(id), $"{id} before its previous quests");
            foreach (uint r in d.RequireQuest) ctx.Records[(int)r] = Rec((int)r, 2);
            foreach (uint r in d.SelectableQuest.Take(1)) ctx.Records[(int)r] = Rec((int)r, 2);
            Assert.That(rules.AutoStartQuests(field), Does.Contain(id), $"{id} once its previous quests are rewarded");
            ctx.Records[id] = Rec(id, 1);
            Assert.That(rules.AutoStartQuests(field), Does.Not.Contain(id), $"{id} once taken");
        }
        // no locked quest is ever in the list (CanAcceptQuest refuses it, questdata.cpp:461)
        var all = new Ctx { FieldId = 2000001, Level = 99 };
        foreach (int q in new QuestRules(t, all).AutoStartQuests(2000001))
            Assert.That(t.Quest(q).Locking, Is.False, $"{q} is locked");
    }

    [Test]
    public void TheKmsMainQuestAutoStartQuestsAreAskedFor() => ChainQuestsAreAskedFor("MS2_DATA", "KR", Kms);

    [Test]
    public void TheGms2MainQuestAutoStartQuestsAreAskedFor() => ChainQuestsAreAskedFor("MS2_GMS2_DATA", "NA", Gms2);
}
