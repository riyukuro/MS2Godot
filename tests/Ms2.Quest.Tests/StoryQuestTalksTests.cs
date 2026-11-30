using NUnit.Framework;
using Ms2Godot.Tests;

namespace Ms2.Quest.Tests;

/// <summary>
/// CStoryQuest::m_78 and the remote complete's talk without an npc (FUN_140d73970 @0x14180fa70, stringtable.cpp:276-288): the flag's life
/// cycle, the one-second poll (CQuestManager::UpdateQuests, FUN_1416d3430) and its sub scene gate, the request that opens the talk, and the button
/// path (FUN_140d738e0) through the same function.
/// </summary>
public class StoryQuestTalksTests
{
    const int Quest = 10003061, OtherQuest = 10003065, Field = 2000062, Npc = 11001234;

    sealed class Rig
    {
        public readonly Dictionary<int, QuestData> Quests = new();
        public readonly Dictionary<int, QuestRecord> Records = new();
        public readonly HashSet<int> Talks = new();                     // the quests with a script 300
        public readonly List<(int Quest, int Npc, int Step)> Begun = new();
        public readonly QuestButtonInputs Live = new() { FieldId = Field };
        public bool Open = true;                                        // BeginTalkWithoutNpc opens; false: a talk is already open
        public readonly StoryQuestTalks Talks300;
        public int RecordReads;

        sealed class State : IQuestState
        {
            public Rig Rig;
            public IReadOnlyList<QuestRecord> Records => Rig.Records.Values.ToList();
            public QuestRecord Get(int id) { Rig.RecordReads++; return Rig.Records.TryGetValue(id, out var r) ? r : null; }
            public bool CanStart(int questId) => false;
            public int PlayerLevel => 1;
            public long CharacterId => 1;
            public bool NpcFieldOpen(int npcId, int fieldId) => true;
        }

        public Rig()
        {
            Add(Quest);
            var state = new State { Rig = this };
            Talks300 = new StoryQuestTalks
            {
                Data = id => Quests.TryGetValue(id, out var d) ? d : null,
                State = () => state,
                Inputs = () => Live,
                HasTalk = (q, step) => step == 300 && Talks.Contains(q),
                BeginTalk = (q, npc, step) => { Begun.Add((q, npc, step)); return Open; },
            };
        }

        /// <summary>A story quest of the dungeon clear kind: remoteComplete cinematic, requireDungeonClear, a talk 300, active and finished.</summary>
        public void Add(int id)
        {
            Quests[id] = new QuestData { Id = id, Type = 0, RemoteComplete = 1, RemoteCompleteField = Field, RemoteCompleteDungeonClear = 1, CompleteNpc = Npc };
            Records[id] = new QuestRecord(id, 1, 0, 0, 0, true, false);
            Talks.Add(id);
        }
    }

    static StoryQuestTalks T(Rig r) => r.Talks300;

    // ---- m_78 life cycle ----------------------------------------------------------------------------------------------

    [Test]
    public void M78IsSetByTheConstructorClearedByTheTalkAndSetAgainByTheFadeIn()
    {
        var r = new Rig();
        var t = T(r);
        t.Created(Quest);                                                  // stringtable.cpp:164: m_78 = 1
        Assert.That(t.IsReady(Quest), Is.True);
        r.Live.DungeonClearMarked = true;                                  // the result window was closed
        Assert.That(t.Poll(true), Is.True);
        Assert.That(r.Begun, Is.EqualTo(new[] { (Quest, Npc, 300) }), "the talk 300 opens with the complete npc as its special npc");
        Assert.That(t.IsReady(Quest), Is.False, "the talk flag is cleared before the talk is asked for");
        Assert.That(t.Poll(true), Is.False, "asked once, not every second");
        Assert.That(r.Begun, Has.Count.EqualTo(1));
        t.FadeIn();                                                        // FUN_140d73950 from FUN_1416ca670
        Assert.That(t.IsReady(Quest), Is.True);
        Assert.That(t.Poll(true), Is.True, "the next field fade-in asks again while the quest is still ready");
        Assert.That(r.Begun, Has.Count.EqualTo(2));
    }

    [Test]
    public void ARemovedQuestLosesItsFlagAndANewObjectStartsAtOne()
    {
        var r = new Rig();
        var t = T(r);
        t.Created(Quest);
        r.Live.DungeonClearMarked = true;
        t.Poll(true);
        Assert.That(t.IsReady(Quest), Is.False);
        t.Created(Quest);                                                  // OnQuest mode 2 or a list load replaces the object
        Assert.That(t.IsReady(Quest), Is.True, "a new quest object has its talk flag set");
        t.Removed(Quest);                                                  // RemoveQuest
        Assert.That(t.Count, Is.EqualTo(0));
        Assert.That(t.Poll(true), Is.False);
        Assert.That(r.Begun, Has.Count.EqualTo(1), "only the first poll's talk");
    }

    [Test]
    public void OnlyStoryQuestsWithACinematicRemoteCompleteAreKept()
    {
        var r = new Rig();
        r.Quests[2] = new QuestData { Id = 2, Type = 0, RemoteComplete = 2 };          // the popup kind: FUN_140d738d0, not this poll
        r.Quests[3] = new QuestData { Id = 3, Type = 4, RemoteComplete = 1 };          // not a CStoryQuest
        r.Quests[4] = new QuestData { Id = 4, Type = 0, RemoteComplete = 0 };
        var t = T(r);
        foreach (int id in new[] { 2, 3, 4, 5 }) t.Created(id);
        Assert.That(t.Count, Is.EqualTo(0));
        t.Created(Quest);
        Assert.That(t.Count, Is.EqualTo(1));
        t.Reload(new[] { 2, 3, Quest });
        Assert.That(t.Count, Is.EqualTo(1), "a list load makes every object new; only the poll's quests stay");
        Assert.That(t.IsReady(Quest), Is.True);
    }

    // ---- the poll ---------------------------------------------------------------------------------------------------

    [Test]
    public void ThePollWaitsForTheGameSubScene()
    {
        var r = new Rig();
        var t = T(r);
        t.Created(Quest);
        r.Live.DungeonClearMarked = true;
        Assert.That(t.Poll(false), Is.False, "the poll runs only in the game sub scene");
        Assert.That(r.Begun, Is.Empty);
        Assert.That(t.IsReady(Quest), Is.True, "nothing was asked, so the flag stays");
        Assert.That(t.Poll(true), Is.True);
        Assert.That(r.Begun, Has.Count.EqualTo(1));
    }

    [Test]
    public void ThePollWaitsForTheDungeonClearTheFieldAndTheFinishedQuest()
    {
        var r = new Rig();
        var t = T(r);
        t.Created(Quest);
        Assert.That(t.Poll(true), Is.False, "no result window was closed: the mark is not set");
        r.Live.DungeonClearMarked = true;
        r.Live.FieldId = Field + 1;
        Assert.That(t.Poll(true), Is.False, "remoteComplete requireField is another field");
        r.Live.FieldId = Field;
        r.Records[Quest] = new QuestRecord(Quest, 1, 0, 0, 0, false, false);
        Assert.That(t.Poll(true), Is.False, "the quest's conditions are not met");
        r.Records[Quest] = new QuestRecord(Quest, 2, 0, 0, 0, true, false);
        Assert.That(t.Poll(true), Is.False, "already rewarded: GetState() != 1");
        r.Records.Remove(Quest);
        Assert.That(t.Poll(true), Is.False, "no record");
        Assert.That(r.Begun, Is.Empty);
        Assert.That(t.IsReady(Quest), Is.True, "every refusal leaves the flag set");
        r.Records[Quest] = new QuestRecord(Quest, 1, 0, 0, 0, true, false);
        Assert.That(t.Poll(true), Is.True);
        Assert.That(r.Begun, Has.Count.EqualTo(1));
        r.Live.DungeonClearMarked = false;                                // the next fade-in clears the mark: m_78 comes back, the quest is not ready
        t.FadeIn();
        Assert.That(t.Poll(true), Is.False);
    }

    [Test]
    public void AQuestWithoutATalk300DoesNothingAndKeepsItsFlag()
    {
        var r = new Rig();
        r.Talks.Remove(Quest);
        var t = T(r);
        t.Created(Quest);
        r.Live.DungeonClearMarked = true;
        Assert.That(t.Poll(true), Is.False, "FindQuestTalk(quest, 300) is null");
        Assert.That(r.Begun, Is.Empty);
        Assert.That(t.IsReady(Quest), Is.True);
    }

    [Test]
    public void ThePollStopsAtTheFirstQuestInIdOrderAndTheNextOneOpensTheNextSecond()
    {
        var r = new Rig();
        r.Add(OtherQuest);
        var t = T(r);
        t.Created(OtherQuest);
        t.Created(Quest);
        r.Live.DungeonClearMarked = true;
        Assert.That(t.Poll(true), Is.True, "the poll stops after the first quest that answered");
        Assert.That(r.Begun.Select(b => b.Quest), Is.EqualTo(new[] { Quest }), "m_quests20 is in quest id order");
        Assert.That(t.Poll(true), Is.True);
        Assert.That(r.Begun.Select(b => b.Quest), Is.EqualTo(new[] { Quest, OtherQuest }));
        Assert.That(t.Poll(true), Is.False);
    }

    [Test]
    public void ARefusedTalkStillSpendsTheFlag()
    {
        var r = new Rig { Open = false };                                   // BeginTalkWithoutNpc: a talk is open already
        var t = T(r);
        t.Created(Quest);
        r.Live.DungeonClearMarked = true;
        Assert.That(t.Poll(true), Is.True, "the quest answers even when the talk is refused, because the flag was cleared first");
        Assert.That(t.IsReady(Quest), Is.False);
        Assert.That(t.Poll(true), Is.False);
        Assert.That(r.Begun, Has.Count.EqualTo(1));
    }

    [Test]
    public void TheCounterRunsEverySecondAndTheFirstCallRunsAtOnce()
    {
        var r = new Rig();
        var t = T(r);
        t.Created(Quest);
        r.Live.DungeonClearMarked = true;
        r.Open = false;
        Assert.That(t.Tick(5000, true), Is.True, "the first Check of the counter runs");
        t.FadeIn();
        Assert.That(t.Tick(5999, true), Is.False, "999 ms later: not yet");
        Assert.That(r.Begun, Has.Count.EqualTo(1));
        Assert.That(t.Tick(6000, true), Is.True, "1000 ms later");
        Assert.That(r.Begun, Has.Count.EqualTo(2));
        t.FadeIn();
        Assert.That(t.Tick(6500, true), Is.False);
        Assert.That(t.PollNow(6500, true), Is.True, "the fade-in polls once now and restarts the counter");
        t.FadeIn();
        Assert.That(t.Tick(7499, true), Is.False);
        Assert.That(t.Tick(7500, true), Is.True);
    }

    [Test]
    public void TheCounterSurvivesTheMillisecondClockWrapping()
    {
        var r = new Rig { Open = false };
        var t = T(r);
        t.Created(Quest);
        r.Live.DungeonClearMarked = true;
        Assert.That(t.Tick(uint.MaxValue - 100, true), Is.True);
        t.FadeIn();
        Assert.That(t.Tick(uint.MaxValue - 1, true), Is.False);
        Assert.That(t.Tick(899, true), Is.True, "1000 ms after the first run, across the wrap");
    }

    // ---- the button path --------------------------------------------------------------------------------------------

    [Test]
    public void TheButtonSetsTheFlagAndAsksTheSameFunction()
    {
        var r = new Rig();
        var t = T(r);
        t.Created(Quest);
        r.Live.DungeonClearMarked = true;
        t.Poll(true);                                                      // the poll opened it already: m_78 = 0
        Assert.That(t.IsReady(Quest), Is.False);
        Assert.That(t.Button(Quest), Is.True, "the button sets the flag, then asks for the talk");
        Assert.That(r.Begun, Has.Count.EqualTo(2));
        Assert.That(r.Begun[1], Is.EqualTo((Quest, Npc, 300)));
        r.Live.DungeonClearMarked = false;
        Assert.That(t.Button(Quest), Is.False, "not ready: nothing opens");
        Assert.That(t.IsReady(Quest), Is.True, "but the flag was set first, so the poll takes over once the quest is ready");
        r.Live.DungeonClearMarked = true;
        Assert.That(t.Poll(true), Is.True);
        Assert.That(r.Begun, Has.Count.EqualTo(3));
    }

    [Test]
    public void TheButtonOfAQuestTheListsDidNotTellOfStillOpensItsTalk()
    {
        var r = new Rig();
        var t = T(r);
        r.Live.DungeonClearMarked = true;
        Assert.That(t.Count, Is.EqualTo(0));
        Assert.That(t.Button(Quest), Is.True);
        Assert.That(r.Begun, Has.Count.EqualTo(1));
        Assert.That(t.Button(999), Is.False, "no data: no quest");
    }

    // ---- cost ---------------------------------------------------------------------------------------------------------

    [Test]
    public void AWaitingQuestCostsNoAllocationAndNoRecordReadPerSecond()
    {
        var r = new Rig();
        r.Add(OtherQuest);
        var t = T(r);
        t.Created(Quest);
        t.Created(OtherQuest);
        r.Live.DungeonClearMarked = false;                                 // both wait for the dungeon clear
        uint now = 0;
        t.Tick(now, true);
        long bytes = Alloc.Least(() => { for (int i = 0; i < 300; i++) t.Tick(now += 1000, true); });
        Assert.That(bytes, Is.Zero, "300 polls of two waiting quests");
        Assert.That(r.RecordReads, Is.Zero, "the record is read only once the field and the mark say the quest is ready");
        bytes = Alloc.Least(() => { for (int i = 0; i < 300; i++) t.Tick(now += 1000, false); });
        Assert.That(bytes, Is.Zero, "outside the game scene");
        var empty = new StoryQuestTalks();
        bytes = Alloc.Least(() => { for (int i = 0; i < 300; i++) empty.Tick(now += 1000, true); });
        Assert.That(bytes, Is.Zero, "no quest kept");
    }
}
