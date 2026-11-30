using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Quest;
using NUnit.Framework;
using QuestRecord = Ms2.Quest.QuestRecord;

namespace Ms2.Ui.Tests;

/// <summary>
/// Every quest of the data whose remoteAccept is kind 1 (useRemote="cinematic", GetRemoteAcceptQuestIds): at the first moment the
/// character may take it (its level, its job, its previous quests rewarded, on its field), the remote accept walk opens its accept talk
/// (script 100) without an npc, with its start npc, when it has one, and nothing when it has none; a level short of it, another field, or
/// another account's house opens nothing (CQuestManager::FUN_1416d3510, questmanager_2.cpp:2248-2266). The start rules are the client's
/// (vfunc_1 through <see cref="QuestRules"/>) on the inputs the live session knows; a quest whose rules read an input it does not know
/// yet is listed with that input (it is never offered rather than offered on a guess).
/// </summary>
[NonParallelizable]
[DataFixture]
public class RemoteAcceptTalkSweepTests
{
    /// <summary>The start rules' inputs as the live session gives them (the level, the job, the sub job, the records, the field, the fame
    /// grade, the dungeon helper reward, the daily and weekly counts); every other input is unknown, and asking it is written down.</summary>
    sealed class LiveCtx : IQuestContext
    {
        public readonly Dictionary<int, QuestRecord> Records = new();
        public readonly SortedSet<string> UnknownAsked = new();
        public QuestRecord Get(int questId) => Records.TryGetValue(questId, out var r) ? r : null;
        public long ServerTime { get; set; } = 1_767_225_600;            // a fixed time: 2026-01-01 00:00 UTC, a Thursday
        public long ZoneOffset => 0;
        public long CharacterId => 0x0000_0007_0000_0001;
        public int? Selector => 0;
        public int? Level { get; set; }
        public int? JobGroup { get; set; }
        public int? SubJob { get; set; }
        public int? FieldId { get; set; }
        public int Fame;
        T? U<T>(string what) where T : struct { UnknownAsked.Add(what); return null; }
        public int? GearScore => U<int>("gear score");
        public long? CharacterTime => U<long>("character time");
        public bool? InGuild => U<bool>("guild");
        public int? GuildLevel => U<int>("guild level");
        public int? GuildNpcLevel => U<int>("guild npc level");
        public long? GuildMemberTime => U<long>("guild member time");
        public bool? AchievementDone(uint id) => U<bool>("achievement");
        public bool? AchievementGradeCleared(uint id, int grade) => U<bool>("achievement");
        public int? FameGrade(int alliance) => Fame;
        public int? MasteryGrade(int type) => U<int>("mastery");
        public int? DungeonRecord(uint dungeon) => U<int>("dungeon record");
        public int? DungeonEnterState(uint dungeon) => U<int>("dungeon enter state");
        public int? DungeonHelperReward(uint dungeon) => 0;
        public int? MentoringRole => U<int>("mentoring");
        public bool? Vip => U<bool>("vip");
        public bool? HasEquipment(uint[] items) => U<bool>("equipment");
        public (bool Known, TermTag Tag) TermTag(string name) { UnknownAsked.Add("term tag"); return (false, null); }
        public bool? HasStamp(int questId) => U<bool>("stamp event");
        public int? ParentField(int field) => null;
        public readonly HashSet<int> Daily = new(), Weekly = new();
        public int? DailyCount(int questId) => Daily.Contains(questId) ? 1 : 0;
        public int? WeeklyCount(int questId) => Weekly.Contains(questId) ? 1 : 0;
    }

    static QuestRecord Rec(int id, int state) => new(id, state, 0, 0, 0, false, false);

    /// <summary>The first moment the quest may be taken: its least level, its first job and sub job, its previous quests rewarded (one of the
    /// selectable ones), the quests it needs in progress taken, its field, the fame grade it asks, a weekday it allows.</summary>
    static LiveCtx Eligible(QuestData d)
    {
        var r = d.Require;
        var c = new LiveCtx
        {
            Level = Math.Max(1, (int)r.Level),
            JobGroup = r.Job.Length > 0 ? r.Job[0] : 1,
            SubJob = r.SubJob.Length > 0 ? r.SubJob[0] : 1,
            FieldId = d.Type == 4 && d.Fields.Length > 0 ? (int)d.Fields[0] : d.RemoteRequireField,
            Fame = r.FameGrade,
        };
        foreach (uint q in d.RequireQuest) if (q != 0) c.Records[(int)q] = Rec((int)q, 2);
        if (d.SelectableQuest.FirstOrDefault(q => q != 0) is var s and not 0) c.Records[(int)s] = Rec((int)s, 2);
        foreach (uint q in r.ProgressQuest) if (q != 0) c.Records[(int)q] = Rec((int)q, 1);
        if (r.DayOfWeek.Length > 0)
            for (int day = 0; day < 7; day++)
            {
                long t = 1_767_225_600 + day * 86400L;
                if (Array.IndexOf(r.DayOfWeek, QuestTime.DayOfWeek(t, 0)) >= 0) { c.ServerTime = t; break; }
            }
        c.Daily.Add(d.Id);
        c.Weekly.Add(d.Id);
        return c;
    }

    [DataCase("MS2_DATA", "KR")]
    [DataCase("MS2_GMS2_DATA", "NA")]
    [GameData]
    public void EveryRemoteAcceptQuestOpensItsAcceptTalkAtTheFirstMomentItMayBeTaken(string env, string locale)
    {
        var packs = TestData.Packs(DataSets.Dir());
        var strings = new GameStrings(packs, "en");
        var quests = QuestTable.Load(packs, strings.Languages, locale, _ => true);
        var scripts = new QuestScriptTable(packs, (e, c, k) => FeatureElements.Collect(packs, e, c, k));

        var ids = quests.RemoteAcceptQuestIds;
        var all = quests.Quests.Where(d => d.RemoteAccept == 1).Select(d => (uint)d.Id).OrderBy(i => i).ToList();
        Assert.That(ids, Is.EqualTo(all), "m_1d8: every kind 1 remote accept quest, quest id order");
        Assert.That(ids, Is.Not.Empty, "the data has remote accept quests");

        int opens = 0, noTalk = 0;
        var locked = new List<int>();
        var unported = new SortedDictionary<string, List<int>>();
        var fail = new List<string>();
        foreach (uint u in ids)
        {
            var d = quests.Quest((int)u);
            bool talk = scripts.Find(d.Id, RemoteAcceptTalks.AcceptTalk) != null;
            var ctx = Eligible(d);
            var rules = new QuestRules(quests, ctx);
            bool? can = rules.CanStart(d.Id);
            string rulesNote;
            if (can == null)
            {
                string key = string.Join(", ", ctx.UnknownAsked);
                if (!unported.TryGetValue(key, out var l)) unported[key] = l = new List<int>();
                l.Add(d.Id);
                rulesNote = $"start rules read {key} (not known to the client yet: never offered)";
            }
            else if (can == false && d.Locking)
            {
                locked.Add(d.Id);                                        // CanAcceptQuest: m_30 refuses always (questdata.cpp @0x140745820)
                rulesNote = "locked: never offered";
            }
            else if (can == false)
            {
                fail.Add($"{d.Id}: the start rules refuse the first eligible state (level {d.Require.Level}, field {d.RemoteRequireField})");
                continue;
            }
            else rulesNote = "start rules pass";

            int field = d.RemoteRequireField != 0 ? d.RemoteRequireField : 2000001;
            var live = new QuestButtonInputs { FieldId = field, HomeConvenience = true };
            var begun = new List<(int, int, int)>();
            // the row's quest is the one the character may take; the walk goes over the whole list in its order
            Func<int, bool> canStart = id => id == d.Id && rules.CanStart(id) == true;
            var walk = new RemoteAcceptTalks
            {
                Ids = () => ids, Data = quests.Quest, Inputs = () => live, CanStart = id => canStart(id),
                HasTalk = (q, step) => scripts.Find(q, step) != null,
                BeginTalk = (q, npc, step) => { begun.Add((q, npc, step)); return true; },
            };
            TestContext.Out.WriteLine($"  {d.Id}: level {d.Require.Level}, field {d.RemoteRequireField}, start npc {d.StartNpc}, " +
                                      $"{rulesNote}, {(talk ? "talk 100" : "no talk 100")}");
            if (can == true)
            {
                if (d.Require.Level > 1)
                {
                    ctx.Level = d.Require.Level - 1;
                    if (walk.Run() || begun.Count != 0) fail.Add($"{d.Id}: opened a level short");
                    ctx.Level = d.Require.Level;
                }
                if (d.RemoteRequireField != 0)
                {
                    live.FieldId = field + 1;
                    if (walk.Run() || begun.Count != 0) fail.Add($"{d.Id}: opened on another field");
                    live.FieldId = field;
                }
                if (d.RemoteRequireField == RemoteAcceptTalks.HomeField)
                {
                    live.HomeConvenience = false;
                    if (walk.Run() || begun.Count != 0) fail.Add($"{d.Id}: opened outside the own home");
                    live.HomeConvenience = true;
                }
                // the level change that makes it eligible: the flag, then the walk in the game sub scene
                walk.MarkLevelDirty();
                if (walk.Tick(false) || begun.Count != 0) fail.Add($"{d.Id}: opened outside the game sub scene");
                bool opened = walk.Tick(true);
                if (opened != talk) fail.Add($"{d.Id}: walk answered {opened}, talk 100 {talk}");
                else if (talk && !(begun.Count == 1 && begun[0] == (d.Id, d.StartNpc, 100))) fail.Add($"{d.Id}: request {string.Join(",", begun)}");
                else if (!talk && begun.Count != 0) fail.Add($"{d.Id}: opened without a talk 100");
                if (talk) opens++; else noTalk++;
            }
            else if (walk.Run() || begun.Count != 0) fail.Add($"{d.Id}: opened while its start rules refuse it or are unknown");
        }
        TestContext.Out.WriteLine($"{env}: {ids.Count} remote accept quests of kind 1: {opens} open their talk 100, {noTalk} have no talk 100, " +
                                  $"{locked.Count} locked, {unported.Values.Sum(l => l.Count)} read an input the client does not know yet");
        if (locked.Count > 0) TestContext.Out.WriteLine($"  locked (never offered): {string.Join(" ", locked)}");
        foreach (var (inputs, list) in unported) TestContext.Out.WriteLine($"  not offered, rules read {inputs}: {string.Join(" ", list)}");
        Assert.That(opens, Is.GreaterThan(0), "a script read that finds no talk 100 would make every row open nothing");
        Assert.That(fail, Is.Empty, string.Join("\n", fail));
    }
}
