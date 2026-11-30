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
}
