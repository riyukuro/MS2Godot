using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2Godot.Net;
using NUnit.Framework;

namespace Ms2.Quest.Tests;

/// <summary>
/// The npc quest marks over the live quest state (<see cref="LiveQuestState"/>), kept for as long as a field and asked again
/// every second like CNpc::RefreshQuestState (@0x141093c80, GetNpcQuestState(npc, m_questState, 0)): each completion and each
/// level change shows in the next question, with no field change. The client drops its cached level on a level change
/// (CQuestManager::MarkLevelAndAvailableDirty, questmanager_2.cpp:727), so the quest that needs the level a reward just gave is
/// offered at once.
/// </summary>
[DataFixture]
public class LiveQuestMarksTests
{
    static QuestTable Table(params string[] quests)
    {
        var t = new QuestTable("", null);
        t.AddQuests(XDocument.Parse("<ms2>" + string.Concat(quests) + "</ms2>"));
        t.BuildIndexes();
        return t;
    }

    static string Quest(int id, int type, int level, int start, int complete, string previous = "", string conditions = "") =>
        $@"<quest id=""{id}""><basic questType=""{type}"" standardLevel=""{level}"" /><require level=""{level}"" quest=""{previous}"" />" +
        $@"<start npc=""{start}"" /><complete npc=""{complete}"" />{conditions}</quest>";

    sealed class Rig
    {
        public readonly QuestBook Book = new();
        public readonly QuestTable Table;
        public readonly NpcQuestMarks Marks;
        public readonly LiveQuestState State;
        public readonly QuestRules Rules;
        public int Level = 1;

        public Rig(QuestTable table, bool liveLevel)
        {
            Table = table; Marks = new NpcQuestMarks(table);
            // built once, as an npc's field node keeps it (NpcTalk.LiveQuests)
            State = new LiveQuestState(Book, table, null, 1, Level, 2000001, null)
            {
                LevelSource = liveLevel ? () => Level : null,
                JobSource = () => 1,
            };
            Rules = new QuestRules(table, State);
        }

        public NpcQuestMarks.Mark Mark(int npc) => Marks.Get(npc, State, Rules);
        public void Take(int id, params long[] progress) => Book.Apply(new QuestMessage.Start(id, 1_800_000_000, false, progress));
        public void Progress(int id, params long[] progress) => Book.Apply(new QuestMessage.Update(id, progress));
        public void Reward(int id) => Book.Apply(new QuestMessage.Complete(id, 1, 1_800_000_000));
    }

    const int Available = 0, InProgress = 1, Ready = 2, NoMark = 4;

    static QuestTable Chain() => Table(Quest(1, 0, 1, 500, 500), Quest(2, 0, 5, 600, 600, previous: "1"), Quest(3, 0, 5, 700, 700, previous: "2"));

    [Test]
    public void TheNextChainQuestIsMarkedAtOnceWhenItsRewardRaisedTheLevel()
    {
        var rig = new Rig(Chain(), liveLevel: true);
        Assert.That(rig.Mark(500).State, Is.EqualTo(Available));
        Assert.That(rig.Mark(600).State, Is.EqualTo(NoMark), "quest 1 is not done");
        rig.Take(1);
        Assert.That(rig.Mark(500).State, Is.EqualTo(Ready), "nothing to do in quest 1");
        rig.Level = 5;   // the reward of quest 1 levels the character up in the same packet burst
        rig.Reward(1);
        Assert.That(rig.Mark(500).State, Is.EqualTo(NoMark));
        var next = rig.Mark(600);
        Assert.That((next.State, next.QuestId), Is.EqualTo((Available, 2)), "the start npc of quest 2 is marked, no field change");
    }

    [Test]
    public void AStateWithoutALevelSourceKeepsTheLevelItWasBuiltWith()
    {
        // the per-call states (a quest asked for once) are built with the current level; only a kept state needs the source
        var rig = new Rig(Chain(), liveLevel: false);
        rig.Take(1);
        rig.Level = 5;
        rig.Reward(1);
        Assert.That(rig.Mark(600).State, Is.EqualTo(NoMark));
    }

    [Test]
    public void ALevelUpAloneOffersTheQuestsWaitingForIt()
    {
        var rig = new Rig(Chain(), liveLevel: true);
        rig.Take(1); rig.Reward(1);
        Assert.That(rig.Mark(600).State, Is.EqualTo(NoMark), "level 1 is below the quest's level 5");
        rig.Level = 5;
        Assert.That(rig.Mark(600).State, Is.EqualTo(Available));
    }

    [Test]
    public void AvailableInProgressAndReadyFollowAcceptProgressAndReward()
    {
        var t = Table(Quest(1, 0, 1, 500, 600, conditions: @"<condition type=""run"" value=""3"" />"), Quest(2, 0, 1, 600, 600, previous: "1"));
        var rig = new Rig(t, liveLevel: true);
        Assert.That(rig.Table.Quest(1).Conditions, Has.Count.EqualTo(1), "the condition is read");
        Assert.That(rig.Mark(500).State, Is.EqualTo(Available));
        rig.Take(1, 0);
        Assert.That(rig.Mark(500).State, Is.EqualTo(NoMark), "started: the start npc has no mark");
        Assert.That(rig.Mark(600).State, Is.EqualTo(InProgress));
        rig.Progress(1, 2);
        Assert.That(rig.Mark(600).State, Is.EqualTo(InProgress));
        rig.Progress(1, 3);
        Assert.That(rig.Mark(600).State, Is.EqualTo(Ready), "the complete npc: ready");
        rig.Reward(1);
        Assert.That(rig.Mark(600).State, Is.EqualTo(Available), "quest 2 starts at the npc that completed quest 1");
    }

    // The main story chain of each data set: every completion shows the next quest's start npc marked at once.
    // A reward raises the level to the next quest's, which is the most the quest's own level needs.
    [GameData]
    [DataCase("MS2_DATA", "KR")]
    [DataCase("MS2_GMS2_DATA", "NA")]
    public void EveryEpicChainStepIsMarkedWhenItsPreviousQuestIsRewarded(string env, string locale)
    {
        var data = env == "MS2_DATA" ? RcGap.KmsCaseData() : RcGap.Data(env);
        var table = QuestTable.Load(new PackSet(data), new[] { "en" }, locale, _ => true);
        int steps = 0, marked = 0;
        var wrong = new List<string>();
        foreach (var next in table.Quests)
        {
            if (next.Type != 0 || next.Locking || next.RequireQuest.Length == 0 || next.StartNpc == 0) continue;
            int job = next.Require.Job.Length > 0 ? next.Require.Job[0] : 1;
            // every previous quest of the step is rewarded; the one just rewarded is the last of them
            var rig = new Rig(table, liveLevel: true);
            rig.Level = 1;
            var state = new LiveQuestState(rig.Book, table, null, 1, 1, null, null) { LevelSource = () => rig.Level, JobSource = () => job };
            var rules = new QuestRules(table, state);
            var marks = rig.Marks;
            foreach (uint r in next.RequireQuest) { rig.Take((int)r); rig.Reward((int)r); }
            foreach (uint r in next.SelectableQuest.Take(1)) { rig.Take((int)r); rig.Reward((int)r); }
            steps++;
            rig.Level = Math.Max(next.Require.Level, 1);
            var m = marks.Get(next.StartNpc, state, rules);
            if (m.State == Available && table.Quest(m.QuestId)?.Type == 0) marked++;
            else
            {
                bool unknown = rules.CanStart(next.Id, next.StartNpc) == null;
                wrong.Add($"{next.Id} start npc {next.StartNpc}: state {m.State} quest {m.QuestId}{(unknown ? " (a rule reads what the session does not carry yet)" : "")}");
            }
        }
        TestContext.Out.WriteLine($"{locale}: {steps} epic chain steps, {marked} marked at the start npc, {steps - marked} not");
        foreach (string w in wrong.Take(40)) TestContext.Out.WriteLine("  " + w);
        Assert.That(steps, Is.GreaterThan(100));
        Assert.That(marked, Is.GreaterThan(steps * 9 / 10), $"the chain steps not marked: {string.Join("; ", wrong.Take(10))}");
    }
}
