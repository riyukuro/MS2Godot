using System.Xml.Linq;
using NUnit.Framework;

namespace Ms2.Quest.Tests;

/// <summary>
/// m_require.m_followingQuests (FUN_1407503f0): the quests that require a quest, then those that may select it, each added
/// once per list in quest id order, also when a quest names the same one twice, and the same lists after a second
/// BuildIndexes.
/// </summary>
public class QuestFollowingTests
{
    static string Quest(int id, string require = "") => $@"<quest id=""{id}""><basic questType=""0"" /><require {require} /></quest>";

    [Test]
    public void EachFollowingQuestIsAddedOncePerListInIdOrder()
    {
        var t = new QuestTable("", null);
        t.AddQuests(XDocument.Parse("<ms2>" + Quest(5) + Quest(6)
            + Quest(12, @"quest=""5,5,6""") + Quest(9, @"quest=""5"" selectableQuest=""5,6,5""") + Quest(11, @"selectableQuest=""6""")
            + Quest(13, @"quest=""77""") + "</ms2>"));
        t.BuildIndexes();
        Assert.That(t.Quest(5).Following, Is.EqualTo(new uint[] { 9, 9, 12 }), "9 requires and may select 5: once in each list");
        Assert.That(t.Quest(6).Following, Is.EqualTo(new uint[] { 9, 11, 12 }));
        Assert.That(t.Quest(12).Following, Is.Empty);
        t.BuildIndexes();
        Assert.That(t.Quest(5).Following, Is.EqualTo(new uint[] { 9, 9, 12 }), "a second build");
        Assert.That(t.Quest(6).Following, Is.EqualTo(new uint[] { 9, 11, 12 }));
    }
}
