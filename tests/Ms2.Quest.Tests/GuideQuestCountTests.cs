using System.Text;
using System.Xml.Linq;
using Ms2.Net.Packets;
using Ms2Godot.Net;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Quest.Tests;

/// <summary>
/// CQuestManager::CountCompletedLevelGuideQuests and CountCompletedDailyMissionQuests (questmanager_2.cpp:1538-1568) over the live
/// state: the game menu asks for both at every refresh, so a level up asked for them too. Before, each ask sorted the whole quest book and
/// made a record for every quest of it.
/// </summary>
[TestFixture]
public class GuideQuestCountTests
{
    static readonly string[] Guides = { "", "level", "level_boost", "daily_pick_once", "daily_pick_repeat", "mission_point" };   // a guide's number is its place
    const int Quests = 240;

    /// <summary>A quest of each guide and type in turn, each with one condition of two steps.</summary>
    static QuestTable Table()
    {
        var xml = new StringBuilder("<ms2>");
        for (int i = 1; i <= Quests; i++)
            xml.Append($@"<quest id=""{i}""><basic questType=""{(i % 4 == 0 ? 1 : 3)}"" /><guide guideType=""{Guides[i % 6]}"" /><condition type=""level"" value=""2"" /></quest>");
        var t = new QuestTable("", null);
        t.AddQuests(XDocument.Parse(xml.Append("</ms2>").ToString()));
        t.BuildIndexes();
        return t;
    }

    static (QuestTable Table, QuestBook Book, LiveQuestState State) Rig()
    {
        var table = Table();
        var book = new QuestBook();
        for (int i = 1; i <= Quests; i++)
        {
            book.Apply(new QuestMessage.Start(i, 1000, true, new long[] { i % 5 == 0 ? 1 : 2 }));
            if (i % 7 == 0) book.Apply(new QuestMessage.Complete(i, 1, 2000));
        }
        book.Apply(new QuestMessage.Start(9999, 1000, true, new long[] { 2 }));   // a quest the table does not have
        return (table, book, new LiveQuestState(book, table, null, 1, 50, 2000001, null));
    }

    [Test]
    public void TheCountsAreThoseOfTheRecords()
    {
        var (table, _, state) = Rig();
        Assert.That(table.Quest(5).Conditions, Has.Count.EqualTo(1), "the quest has its condition");
        int Of(params int[] guides) => state.Records.Count(r => r.Complete && table.Quest(r.Id) is { Type: 3 } d && guides.Contains(d.GuideType));
        int level = Of(1, 2), daily = Of(3, 4, 5);
        Assert.That((level, daily), Is.Not.EqualTo((0, 0)));
        Assert.That(QuestCommon.CountCompletedLevelGuideQuests(table, state), Is.EqualTo(level));
        Assert.That(QuestCommon.CountCompletedDailyMissionQuests(table, state), Is.EqualTo(daily));
    }

    [Test]
    public void ACountFollowsTheBook()
    {
        var (table, book, state) = Rig();
        int before = QuestCommon.CountCompletedLevelGuideQuests(table, state);
        book.Apply(new QuestMessage.Update(25, new long[] { 2 }));   // guide 1, one step short until now
        Assert.That(QuestCommon.CountCompletedLevelGuideQuests(table, state), Is.EqualTo(before + 1));
        book.Apply(new QuestMessage.Complete(25, 1, 2000));
        Assert.That(QuestCommon.CountCompletedLevelGuideQuests(table, state), Is.EqualTo(before), "rewarded");
    }

    [Test]
    public void ACountMakesNoRecords()
    {
        var (table, _, state) = Rig();
        int sum = 0;
        long bytes = Alloc.Least(() =>
        {
            sum += QuestCommon.CountCompletedLevelGuideQuests(table, state);
            sum += QuestCommon.CountCompletedDailyMissionQuests(table, state);
        });
        Assert.That(sum, Is.GreaterThan(0));
        Assert.That(bytes, Is.LessThan(256), "two counts over a book of 240 quests");
    }
}
