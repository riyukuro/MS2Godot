using System.Xml.Linq;
using NUnit.Framework;
using Ctx = Ms2.Quest.Tests.QuestRulesTests.Ctx;

namespace Ms2.Quest.Tests;

/// <summary>
/// The remote accept talk (CQuestManager::FUN_1416d3510 @0x1416d3510, questmanager_2.cpp:2248-2266): the kind 1 remote accept list
/// (GetRemoteAcceptQuestIds, m_1d8), the field and own home tests, the start rules (vfunc_1), the accept talk 100 opened without an npc
/// with the start npc, one talk per walk; and its two callers, the field fade-in after the remote complete poll (FUN_1416d3220) and
/// UpdateQuests' m_levelDirty (:684-689). The old code had none of it: a quest the client offers on its own never opened.
/// </summary>
public class RemoteAcceptTalksTests
{
    const int Field = 2000062, OtherField = 2000063, Npc = 11001234;

    static QuestTable Table(string quests)
    {
        var t = new QuestTable("", null);
        t.AddQuests(XDocument.Parse("<ms2>" + quests + "</ms2>"));
        t.BuildIndexes();
        return t;
    }

    /// <summary>A quest with a start npc, a level, an optional previous quest and a remote accept of the given kind and field.</summary>
    static string Quest(int id, string remote = "cinematic", int field = 0, int level = 1, int previous = 0, int npc = Npc) =>
        $@"<quest id=""{id}""><basic questType=""0"" /><start npc=""{npc}"" /><require level=""{level}""{(previous != 0 ? $@" quest=""{previous}""" : "")} />" +
        (remote != null ? $@"<remoteAccept useRemote=""{remote}"" requireField=""{field}"" />" : "") + "</quest>";

    static QuestRecord Rec(int id, int state) => new(id, state, 0, 0, 0, false, false);

    sealed class Rig
    {
        public readonly QuestTable Table;
        public readonly Ctx Ctx = new() { Level = 10, FieldId = Field };
        public readonly QuestButtonInputs Live = new() { FieldId = Field };
        public readonly HashSet<int> Talks = new();                    // the quests with a script 100
        public readonly List<(int Quest, int Npc, int Step)> Begun = new();
        public bool Open = true;
        public readonly RemoteAcceptTalks Accept;

        public Rig(string quests, params int[] talks)
        {
            Table = Table(quests);
            foreach (int t in talks) Talks.Add(t);
            var rules = new QuestRules(Table, Ctx);
            Accept = new RemoteAcceptTalks
            {
                Ids = () => Table.RemoteAcceptQuestIds,
                Data = Table.Quest,
                Inputs = () => Live,
                CanStart = id => rules.CanStart(id) == true,
                HasTalk = (q, step) => step == 100 && Talks.Contains(q),
                BeginTalk = (q, npc, step) => { Begun.Add((q, npc, step)); return Open; },
            };
        }
    }

    [Test]
    public void TheListHoldsTheCinematicRemoteAcceptQuestsInQuestIdOrder()
    {
        var t = Table(Quest(30, level: 1) + Quest(10, level: 50) + Quest(20, "popup") + Quest(25, "system") + Quest(40, remote: null)
                      + Quest(15, "CINEMATIC") + Quest(35, "other"));
        // m_1d8 takes m_320.m_0 == 1 in the m_quests walk (id order); the level sort of m_1d8 is never called
        Assert.That(t.RemoteAcceptQuestIds, Is.EqualTo(new uint[] { 10, 15, 30 }));
    }

    [Test]
    public void TheFirstQuestThatMayBeTakenOpensItsAcceptTalkWithItsStartNpc()
    {
        var r = new Rig(Quest(10, level: 50) + Quest(20, npc: 11000001) + Quest(30, npc: 11000002), 10, 20, 30);
        Assert.That(r.Accept.Run(), Is.True);
        Assert.That(r.Begun, Is.EqualTo(new[] { (20, 11000001, 100) }), "10 needs level 50; 20 is the first one; one talk per walk");
    }

    [Test]
    public void AQuestOfAnotherFieldWaitsAndAnAnyFieldQuestOpensAnywhere()
    {
        var r = new Rig(Quest(10, field: OtherField) + Quest(20, field: 0), 10, 20);
        Assert.That(r.Accept.Run(), Is.True);
        Assert.That(r.Begun, Is.EqualTo(new[] { (20, Npc, 100) }));
        r.Begun.Clear();
        r.Ctx.Records[20] = Rec(20, 1);                                   // taken: vfunc_1 no more
        Assert.That(r.Accept.Run(), Is.False);
        r.Live.FieldId = OtherField;
        Assert.That(r.Accept.Run(), Is.True);
        Assert.That(r.Begun, Is.EqualTo(new[] { (10, Npc, 100) }));
    }

    [Test]
    public void AHomeQuestOpensOnlyInTheOwnHome()
    {
        var r = new Rig(Quest(10, field: RemoteAcceptTalks.HomeField), 10);
        r.Live.FieldId = RemoteAcceptTalks.HomeField;
        r.Live.HomeConvenience = false;                                   // FUN_1418fd280: another account's house
        Assert.That(r.Accept.Run(), Is.False);
        Assert.That(r.Begun, Is.Empty);
        r.Live.HomeConvenience = true;
        Assert.That(r.Accept.Run(), Is.True);
        Assert.That(r.Begun, Is.EqualTo(new[] { (10, Npc, 100) }));
    }

    [Test]
    public void AQuestWithoutAnAcceptTalkIsPassedOverForTheNextOne()
    {
        var r = new Rig(Quest(10) + Quest(20), 20);
        Assert.That(r.Accept.Run(), Is.True);
        Assert.That(r.Begun, Is.EqualTo(new[] { (20, Npc, 100) }));
        var none = new Rig(Quest(10));
        Assert.That(none.Accept.Run(), Is.False, "no talk 100: nothing opens");
        Assert.That(none.Begun, Is.Empty);
    }

    [Test]
    public void TheNextQuestOfAChainOpensOnceThePreviousIsRewarded()
    {
        var r = new Rig(Quest(9, remote: null) + Quest(10, previous: 9), 10);
        Assert.That(r.Accept.Run(), Is.False, "the previous quest is not done");
        r.Ctx.Records[9] = Rec(9, 1);
        Assert.That(r.Accept.Run(), Is.False, "the previous quest is only taken");
        r.Ctx.Records[9] = Rec(9, 2);
        Assert.That(r.Accept.Run(), Is.True);
        Assert.That(r.Begun, Is.EqualTo(new[] { (10, Npc, 100) }));
    }

    [Test]
    public void ARefusedTalkStillEndsTheWalk()
    {
        // BeginTalkWithoutNpc's answer is not read: the walk returns 1 after asking (questmanager_2.cpp:2262-2263)
        var r = new Rig(Quest(10) + Quest(20), 10, 20) { Open = false };
        Assert.That(r.Accept.Run(), Is.True);
        Assert.That(r.Begun, Is.EqualTo(new[] { (10, Npc, 100) }));
    }

    [Test]
    public void ALevelChangeWaitsForTheGameSubSceneThenWalksOnce()
    {
        var r = new Rig(Quest(10, level: 11), 10);
        Assert.That(r.Accept.Tick(true), Is.False, "the flag is 0 from the constructor");
        r.Ctx.Level = 11;
        r.Accept.MarkLevelDirty();                                        // NotifyChangeMyLevel
        Assert.That(r.Accept.Tick(false), Is.False, "not in 0x620001d: the flag waits");
        Assert.That(r.Accept.LevelDirty, Is.True);
        Assert.That(r.Begun, Is.Empty);
        Assert.That(r.Accept.Tick(true), Is.True);
        Assert.That(r.Begun, Is.EqualTo(new[] { (10, Npc, 100) }));
        Assert.That(r.Accept.LevelDirty, Is.False);
        Assert.That(r.Accept.Tick(true), Is.False, "cleared: no second walk until the next change");
        Assert.That(r.Begun, Has.Count.EqualTo(1));
    }

    [Test]
    public void ALevelChangeThatMakesNothingEligibleClearsTheFlagAllTheSame()
    {
        var r = new Rig(Quest(10, level: 20), 10);
        r.Accept.MarkLevelDirty();
        Assert.That(r.Accept.Tick(true), Is.False);
        Assert.That(r.Accept.LevelDirty, Is.False, "m_levelDirty = 0 comes before the walk");
    }

    [Test]
    public void TheFadeInWalksOnlyWhenTheRemoteCompletePollOpenedNothing()
    {
        var r = new Rig(Quest(10), 10);
        Assert.That(r.Accept.FadeIn(storyTalkBegun: true), Is.False);
        Assert.That(r.Begun, Is.Empty, "FUN_1416d3220 returns after FUN_1416d3430 answered 1");
        Assert.That(r.Accept.FadeIn(storyTalkBegun: false), Is.True);
        Assert.That(r.Begun, Is.EqualTo(new[] { (10, Npc, 100) }));
    }

    [Test]
    public void TheFadeInAndTheRemoteCompletePollShareTheOneTalk()
    {
        // FUN_1416ca670 -> FUN_1416d3220: the story quest's talk 300 comes first; the accept talk waits for the next fade-in or level change
        var story = new QuestData { Id = 10003061, Type = 0, RemoteComplete = 1, RemoteCompleteField = Field, CompleteNpc = 5 };
        var rec = new QuestRecord(story.Id, 1, 0, 0, 0, true, false);
        var r = new Rig(Quest(10), 10);
        var opened = new List<(int, int, int)>();
        var talks300 = new StoryQuestTalks
        {
            Data = id => id == story.Id ? story : null,
            State = () => new OneRecord(rec),
            Inputs = () => r.Live,
            HasTalk = (_, step) => step == 300,
            BeginTalk = (q, npc, step) => { opened.Add((q, npc, step)); return true; },
        };
        talks300.Created(story.Id);
        talks300.FadeIn();
        r.Accept.FadeIn(talks300.PollNow(0, true));
        Assert.That(opened, Is.EqualTo(new[] { (story.Id, 5, 300) }));
        Assert.That(r.Begun, Is.Empty);
        talks300.FadeIn();
        rec = new QuestRecord(story.Id, 2, 0, 0, 0, true, false);         // completed: the poll has nothing more
        r.Accept.FadeIn(talks300.PollNow(1000, true));
        Assert.That(r.Begun, Is.EqualTo(new[] { (10, Npc, 100) }));
    }

    sealed class OneRecord : IQuestState
    {
        readonly QuestRecord rec;
        public OneRecord(QuestRecord r) { rec = r; }
        public IReadOnlyList<QuestRecord> Records => new[] { rec };
        public QuestRecord Get(int questId) => rec.Id == questId ? rec : null;
        public bool CanStart(int questId) => false;
        public int PlayerLevel => 1;
        public long CharacterId => 1;
        public bool NpcFieldOpen(int npcId, int fieldId) => true;
    }
}
