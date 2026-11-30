using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Quest;
using NUnit.Framework;
using QuestRecord = Ms2.Quest.QuestRecord;

namespace Ms2.Ui.Tests;

/// <summary>
/// Every story quest of the data whose remote complete is kind 1 (useRemote="cinematic"): once the quest can be completed from where the
/// player stands, the poll opens its talk 300 without an npc when the quest has one, and opens nothing when it has none; and before the
/// field and the dungeon clear mark say so, it opens nothing (CStoryQuest::FUN_140d73970, stringtable.cpp:276-288).
/// </summary>
[NonParallelizable]
[DataFixture]
public class StoryQuestTalkSweepTests
{
    sealed class States : IQuestState
    {
        public QuestRecord Rec;
        public IReadOnlyList<QuestRecord> Records => new[] { Rec };
        public QuestRecord Get(int questId) => Rec?.Id == questId ? Rec : null;
        public bool CanStart(int questId) => false;
        public int PlayerLevel => 1;
        public long CharacterId => 1;
        public bool NpcFieldOpen(int npcId, int fieldId) => true;
    }

    [DataCase("MS2_DATA", "KR")]
    [DataCase("MS2_GMS2_DATA", "NA")]
    [GameData]
    public void EveryRemoteCompleteStoryQuestOpensItsTalk300WithoutAnNpc(string env, string locale)
    {
        var packs = TestData.Packs(DataSets.Dir());
        var strings = new GameStrings(packs, "en");
        var quests = QuestTable.Load(packs, strings.Languages, locale, _ => true);
        var scripts = new QuestScriptTable(packs, (e, c, k) => FeatureElements.Collect(packs, e, c, k));

        var kind1 = quests.Quests.Where(d => QuestCommon.IsStory(d.Type) && d.RemoteComplete == 1).OrderBy(d => d.Id).ToList();
        var withTalk = kind1.Where(d => scripts.Find(d.Id, StoryQuestTalks.CompleteTalk) != null).ToList();
        TestContext.Out.WriteLine($"{env}: {kind1.Count} story quests with a remote complete of kind 1, {withTalk.Count} with a talk 300");
        foreach (var d in kind1)
        {
            bool talk = withTalk.Contains(d);
            TestContext.Out.WriteLine($"  {d.Id}: field {d.RemoteCompleteField}, dungeon clear {d.RemoteCompleteDungeonClear}, complete npc {d.CompleteNpc}, " +
                                      (talk ? "the poll opens talk 300" : "no talk 300: the poll opens nothing"));
        }
        Assert.That(kind1, Is.Not.Empty, "the data has remote complete story quests");
        // a script read that finds no talk 300 would make every row "opens nothing" and still agree with the poll
        Assert.That(withTalk.Select(d => d.Id), Is.SupersetOf(new[] { 10003060, 10003061, 10003065 }),
            "the dungeon clear quests of the main story have their completion talk");

        var fail = new List<string>();
        foreach (var d in kind1)
        {
            bool talk = withTalk.Contains(d);
            var st = new States { Rec = new QuestRecord(d.Id, 1, 0, 0, 0, true, false) };
            var live = new QuestButtonInputs { FieldId = d.RemoteCompleteField, HomeConvenience = true, DungeonClearMarked = true };
            var begun = new List<(int, int, int)>();
            var t = new StoryQuestTalks
            {
                Data = quests.Quest, State = () => st, Inputs = () => live,
                HasTalk = (q, step) => scripts.Find(q, step) != null,
                BeginTalk = (q, npc, step) => { begun.Add((q, npc, step)); return true; },
            };
            t.Created(d.Id);
            if (!t.IsReady(d.Id)) { fail.Add($"{d.Id}: not kept with its talk flag set"); continue; }

            // the field or the mark is not there yet
            if (d.RemoteCompleteDungeonClear != 0)
            {
                live.DungeonClearMarked = false;
                if (t.Poll(true) || begun.Count != 0) fail.Add($"{d.Id}: opened before the dungeon clear");
                live.DungeonClearMarked = true;
            }
            if (d.RemoteCompleteField != 0)
            {
                live.FieldId = d.RemoteCompleteField + 1;
                if (t.Poll(true) || begun.Count != 0) fail.Add($"{d.Id}: opened on another field");
                live.FieldId = d.RemoteCompleteField;
            }
            if (d.RemoteCompleteField == 62000000)
            {
                live.HomeConvenience = false;                              // FUN_1418fd280: another account's house
                if (t.Poll(true) || begun.Count != 0) fail.Add($"{d.Id}: opened outside the own home");
                live.HomeConvenience = true;
            }
            if (t.Poll(false) || begun.Count != 0) fail.Add($"{d.Id}: opened outside the game scene");

            bool opened = t.Poll(true);
            if (opened != talk) fail.Add($"{d.Id}: poll answered {opened}, talk 300 {talk}");
            else if (talk && !(begun.Count == 1 && begun[0] == (d.Id, d.CompleteNpc, 300))) fail.Add($"{d.Id}: request {string.Join(",", begun)}");
            else if (!talk && begun.Count != 0) fail.Add($"{d.Id}: opened without a talk 300");
            if (talk && t.IsReady(d.Id)) fail.Add($"{d.Id}: talk flag not cleared");
            if (!talk && !t.IsReady(d.Id)) fail.Add($"{d.Id}: talk flag cleared without a talk");
        }
        Assert.That(fail, Is.Empty, string.Join("\n", fail));
    }

    [Test]
    public void TheDispatchButtonOfAStoryQuestOpensItsTalkThroughTheSameFunction()
    {
        var d = new QuestData { Id = 10003061, Type = 0, RemoteComplete = 1, RemoteCompleteDungeonClear = 1, CompleteNpc = 5 };
        var st = new States { Rec = new QuestRecord(d.Id, 1, 0, 0, 0, true, false) };
        var live = new QuestButtonInputs { FieldId = 10, DungeonClearMarked = true };
        var begun = new List<(int, int, int)>();
        var talks = new StoryQuestTalks
        {
            Data = id => id == d.Id ? d : null, State = () => st, Inputs = () => live,
            HasTalk = (_, step) => step == 300, BeginTalk = (q, npc, step) => { begun.Add((q, npc, step)); return true; },
        };
        var g = new Ms2.Ui.Hud.QuestGotoRequests
        {
            Data = id => id == d.Id ? d : null, State = () => st, Inputs = () => live,
            StoryTalk = talks.Button,
        };
        Assert.That(g.Dispatch(d.Id), Is.EqualTo(2), "the remote complete holds: the story talk, no request to the server");
        Assert.That(begun, Is.EqualTo(new[] { (d.Id, 5, 300) }));
        live.DungeonClearMarked = false;
        Assert.That(g.Dispatch(d.Id), Is.EqualTo(0));
        Assert.That(begun, Has.Count.EqualTo(1));
    }
}
