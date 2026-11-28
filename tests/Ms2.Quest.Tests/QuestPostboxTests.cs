using System.Xml.Linq;
using Ms2.Formats.Pack;
using NUnit.Framework;
using Ctx = Ms2.Quest.Tests.QuestRulesTests.Ctx;

namespace Ms2.Quest.Tests;

/// <summary>
/// The quest postbox list (CQuestManager::FUN_1416d0920, questmanager_2.cpp @0x1416d0920): the quests of m_360 (the data's
/// basic usePostbox, questdata.cpp:1297, collected in quest id order by BuildIndexes :2413-2414) that pass vfunc_1. The old
/// code read no usePostbox and had no list: the game menu's quest button and the postbox never offered these quests.
/// </summary>
public class QuestPostboxTests
{
    static QuestTable Table(string quests)
    {
        var t = new QuestTable("", null);
        t.AddQuests(XDocument.Parse("<ms2>" + quests + "</ms2>"));
        t.BuildIndexes();
        return t;
    }

    static string Quest(int id, string basic = "", string require = "") =>
        $@"<quest id=""{id}""><basic {basic} /><require {require} /></quest>";

    static QuestRecord Rec(int id, int state) => new(id, state, 0, 0, 0, false, false);

    [Test]
    public void ThePostboxListsItsQuestsInIdOrderOnceTheyMayBeTaken()
    {
        var t = Table(Quest(30, @"questType=""0"" usePostbox=""1""", @"quest=""2""") + Quest(10, @"questType=""1"" usePostbox=""1""")
                      + Quest(2, @"questType=""0""") + Quest(20, @"questType=""0""") + Quest(40, @"questType=""0"" usePostbox=""1"" locking=""1"""));
        Assert.That(t.PostboxQuestIds, Is.EqualTo(new uint[] { 10, 30, 40 }), "m_360: the usePostbox quests, id order");
        var ctx = new Ctx { FieldId = 2000001 };
        var rules = new QuestRules(t, ctx);
        Assert.That(rules.PostboxQuests(), Is.EqualTo(new[] { 10 }), "30's previous quest is not done, 40 is locked");
        ctx.Records[2] = Rec(2, 2);
        Assert.That(rules.PostboxQuests(), Is.EqualTo(new[] { 10, 30 }));
        ctx.Records[10] = Rec(10, 1);
        Assert.That(rules.PostboxQuests(), Is.EqualTo(new[] { 30 }), "taken already");
    }

    // The data's usePostbox main quests (questType 0): KMS 10, GMS2 the 8 its data has

    static void EpicPostboxQuests(string env, string locale, int least)
    {
        var data = System.Environment.GetEnvironmentVariable(env);
        if (string.IsNullOrEmpty(data) || !System.IO.Directory.Exists(data)) Assert.Ignore($"{env} is not set");
        var t = QuestTable.Load(new PackSet(data), new[] { "en" }, locale, _ => true);
        var epic = t.PostboxQuestIds.Where(q => t.Quest((int)q)?.Type == 0).Select(q => (int)q).ToArray();
        TestContext.WriteLine($"{env}: the usePostbox main quests {string.Join(" ", epic)}");
        Assert.That(epic.Length, Is.GreaterThanOrEqualTo(least), "the usePostbox main quests");
        foreach (int id in epic)
        {
            var d = t.Quest(id);
            int field = d.Fields.Length > 0 ? (int)d.Fields[0] : 2000001;
            var ctx = new Ctx { FieldId = field, Level = System.Math.Max(d.Require.Level, d.Level), JobGroup = d.Require.Job.Length > 0 ? d.Require.Job[0] : 10,
                            SubJob = d.Require.SubJob.Length > 0 ? d.Require.SubJob[0] : null };
            var rules = new QuestRules(t, ctx);
            if (d.RequireQuest.Length > 0 || d.SelectableQuest.Length > 0)
                Assert.That(rules.PostboxQuests(), Does.Not.Contain(id), $"{id} before its previous quests");
            foreach (uint r in d.RequireQuest) ctx.Records[(int)r] = Rec((int)r, 2);
            foreach (uint r in d.SelectableQuest.Take(1)) ctx.Records[(int)r] = Rec((int)r, 2);
            Assert.That(rules.PostboxQuests(), Does.Contain(id), $"{id} once its previous quests are rewarded");
            ctx.Records[id] = Rec(id, 1);
            Assert.That(rules.PostboxQuests(), Does.Not.Contain(id), $"{id} once taken");
        }
    }

    [Test]
    public void TheKmsPostboxMainQuestsAreListed() => EpicPostboxQuests("MS2_DATA", "KR", 10);

    [Test]
    public void TheGms2PostboxMainQuestsAreListed() => EpicPostboxQuests("MS2_GMS2_DATA", "NA", 8);
}
