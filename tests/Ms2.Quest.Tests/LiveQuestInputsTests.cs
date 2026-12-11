using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2Godot.Net;
using NUnit.Framework;

namespace Ms2.Quest.Tests;

/// <summary>
/// The fame grade (CQuestManager::vfunc_o10_13) and the sub job (vfunc_o10_7) of the live quest state. Without them, the
/// start check of an epic quest that requires either one is unknown, and the quest tracker (which needs a known "can start")
/// never recommended it.
/// </summary>
[DataFixture]
public class LiveQuestInputsTests
{
    // the epic quests whose require reads the fame grade (the first five) or the sub job (the last), by the quest before them
    static readonly (int Before, int Next)[] Candidates =
    {
        (91000015, 93000173), (91000015, 93000175), (91000015, 93000177), (91000015, 93000179), (91000015, 93000181), (50100830, 40002788),
    };

    static LiveQuestState State(QuestBook book, QuestTable table, int job, int? fame, int? subJob) =>
        new(book, table, null, 1, 99, 2000001, null)
        {
            LevelSource = () => 99,
            JobSource = () => job,
            FameGradeSource = fame is int f ? _ => f : null,
            SubJobSource = subJob is int s ? () => s : null,
        };

    [GameData]
    [DataCase("MS2_DATA", "KR")]
    [DataCase("MS2_GMS2_DATA", "NA")]
    public void TheSixFameAndSubJobQuestsCanStartOnceTheirInputsAreKnown(string env, string region)
    {
        using var packs = new PackSet(RcGap.Data(env));
        var table = QuestTable.Load(packs, new[] { "en" }, region, _ => true);
        foreach (var (before, next) in Candidates)
        {
            var data = table.Quest(next);
            Assert.That(data, Is.Not.Null, next.ToString());
            var r = data.Require;
            int job = r.Job.Length > 0 ? r.Job[0] : 0;
            var book = new QuestBook();
            book.Apply(new QuestMessage.Start(before, 1_800_000_000, false, new long[] { 0 }));
            book.Apply(new QuestMessage.Complete(before, 1, 1_800_000_001));
            int? sub = r.SubJob.Length > 0 ? r.SubJob[0] : null;
            int? fame = r.FameGrade != 0 ? r.FameGrade : null;
            Assert.That(sub != null || fame != null, $"{next} requires a fame grade or a sub job");

            Assert.That(new QuestRules(table, State(book, table, job, null, null)).CanStart(next), Is.Null, $"{next} is unknown without the inputs");
            Assert.That(new QuestRules(table, State(book, table, job, fame ?? 9, sub ?? 0)).CanStart(next), Is.True, next.ToString());
            if (fame != null)
                Assert.That(new QuestRules(table, State(book, table, job, fame - 1, sub ?? 0)).CanStart(next), Is.False, $"{next} one grade short");
            if (sub != null)
                Assert.That(new QuestRules(table, State(book, table, job, fame ?? 9, 7)).CanStart(next), Is.False, $"{next} other sub job");
        }
    }

    [GameData]
    [DataCase("MS2_DATA", "KR")]
    [DataCase("MS2_GMS2_DATA", "NA")]
    public void AQuestWithAnEnterDungeonStartsOnlyWhileTheDungeonsEnterStateIsUnderTen(string env, string region)
    {
        // vfunc_o10_16 (questmanager_2.cpp:527-530) is GetDungeonEnterState; the require (QuestRules) passes below 10
        using var packs = new PackSet(RcGap.Data(env));
        var table = QuestTable.Load(packs, new[] { "en" }, region, _ => true);
        var quests = table.Quests.Where(q => q.Require.EnterDungeon != 0).ToList();
        Assert.That(quests, Is.Not.Empty, "the data has quests with an enterDungeon");
        bool? Start(QuestData q, Func<uint, int?> source)
        {
            var st = new LiveQuestState(new QuestBook(), table, null, 1, 99, 2000001, null)
            {
                LevelSource = () => 99, JobSource = () => q.Require.Job.Length > 0 ? q.Require.Job[0] : 0, DungeonEnterStateSource = source,
            };
            return new QuestRules(table, st).CanStart((int)q.Id);
        }
        foreach (var q in quests)
        {
            Assert.That(Start(q, null), Is.Not.True, $"{q.Id} without a table is unknown or refused");
            foreach (int limit in new[] { 10, 12, 15, 18 })
                Assert.That(Start(q, _ => limit), Is.False, $"{q.Id} at limit {limit}");
        }
        // the quests the rest of the require lets through at state 0 or 1 start; with no source their start is unknown
        var open = quests.Where(q => Start(q, _ => 0) == true).ToList();
        Assert.That(open, Is.Not.Empty, "a quest starts once the table says rookie");
        foreach (var q in open)
        {
            Assert.That(Start(q, null), Is.Null, $"{q.Id} unknown without the table");
            Assert.That(Start(q, _ => 1), Is.True, $"{q.Id} veteran");
        }
    }

    [GameData]
    [DataCase("MS2_DATA", "KR")]
    [DataCase("MS2_GMS2_DATA", "NA")]
    public void AStampEventMissionIsRefusedWithoutItsStamp(string env, string region)
    {
        // questmanager_2.cpp:570-575: a type 5 quest with eventMission 2 asks GetStampEvent; no event or no stamp of the quest refuses it
        using var packs = new PackSet(RcGap.Data(env));
        var table = QuestTable.Load(packs, new[] { "en" }, region, _ => true);
        var quests = table.Quests.Where(q => q.Type == 5 && q.EventMission == 2).ToList();
        Assert.That(quests, Is.Not.Empty, "the data has stamp event missions");
        bool? Start(QuestData q, Func<int, bool> stamp)
        {
            var st = new LiveQuestState(new QuestBook(), table, null, 1, Math.Max(1, q.Require.Level), 2000001, null)
            {
                JobSource = () => q.Require.Job.Length > 0 ? q.Require.Job[0] : 0, StampSource = stamp,
            };
            return new QuestRules(table, st).CanStart((int)q.Id);
        }
        // no stamp event (or one without the quest's stamp) refuses every one; with no session source the answer is unknown, and with
        // the quest's stamp the start goes on to the rest of the require (the term tag, which this state does not know yet)
        foreach (var q in quests)
        {
            Assert.That(Start(q, _ => false), Is.False, $"{q.Id} with no stamp event");
            Assert.That(Start(q, id => id == q.Id + 1), Is.False, $"{q.Id} with another quest's stamp");
        }
        var asked = quests.Where(q => Start(q, null) == null).ToList();
        Assert.That(asked, Is.Not.Empty, "the rest of the require leaves the stamp to decide");
        foreach (var q in asked)
            Assert.That(Start(q, id => id == q.Id), Is.Not.False, $"{q.Id} with its stamp");
        TestContext.Out.WriteLine($"{env}: {quests.Count} stamp event missions, {asked.Count} left to the stamp");
    }

    [GameData]
    [DataCase("MS2_DATA", "KR")]
    [DataCase("MS2_GMS2_DATA", "NA")]
    public void APostboxQuestWithAnEquipmentRequireStartsOnlyWhileOneOfItsItemsIsWorn(string env, string region)
    {
        // CanAcceptQuest's equipment require (vfunc_o10_20): FUN_1416d3af0's worn count over the gear and outfit is not 0. Before,
        // the live state never answered it, so these postbox quests (the premium outfit quests) never lit the game menu's quest button
        using var packs = new PackSet(RcGap.Data(env));
        var table = QuestTable.Load(packs, new[] { "en" }, region, _ => true);
        var quests = table.PostboxQuestIds.Select(i => table.Quest((int)i))
            .Where(q => q != null && q.Require.Equipment.Length != 0 && string.IsNullOrEmpty(q.Schedule) && q.RequireQuest.Length == 0).ToList();
        if (quests.Count == 0) Assert.Ignore($"{env}: no postbox quest with an equipment require and no schedule");
        bool? Start(QuestData q, List<EquipItem> gear, List<EquipItem> outfit, bool withSource = true)
        {
            var st = new LiveQuestState(new QuestBook(), table, null, 1, Math.Max(1, q.Require.Level), 2000001, null)
            {
                JobSource = () => q.Require.Job.Length > 0 ? q.Require.Job[0] : 0,
                EquipmentSource = withSource ? items => QuestBook.WearsAny(items, gear, outfit) : null,
            };
            return new QuestRules(table, st).CanStart((int)q.Id);
        }
        var none = new List<EquipItem> { new() { Id = 1 } };
        foreach (var q in quests)
        {
            Assert.That(Start(q, none, null, withSource: false), Is.Not.True, $"{q.Id}: no source, the require is unknown");
            Assert.That(Start(q, none, null), Is.False, $"{q.Id}: none of its items worn");
            var item = new EquipItem { Id = (int)q.Require.Equipment[^1] };
            Assert.That(Start(q, none, new List<EquipItem> { new() { Id = item.Id, HeaderFlagD4 = true } }), Is.False, $"{q.Id}: its item with m_d4 set");
            Assert.That(Start(q, none, new List<EquipItem> { item }), Is.True, $"{q.Id}: its item worn on the outfit layer");
        }
        TestContext.Out.WriteLine($"{env}: {quests.Count} postbox quests with an equipment require: {string.Join(" ", quests.Select(q => q.Id))}");
    }
}
