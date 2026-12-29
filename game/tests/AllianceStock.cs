using System.Collections.Generic;
using System.Linq;
using Ms2.Formats;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui;
using Ms2.Ui.Hud;
using QuestRecord = Ms2.Quest.QuestRecord;

namespace Ms2Godot.Tests;

/// <summary>An alliance's officer and the player's quests there, of a server that is the check itself: of the listed quests the first is
/// done, the second is on its way, the last is rewarded, the others can be taken.</summary>
sealed class AllianceStock : IQuestState, IQuestContext
{
    /// <summary>The server's clock.</summary>
    public long Now = 1_798_470_000;
    public readonly List<object> Sent = new();
    public int Ends, Tickets = 500;
    public readonly int Alliance;
    /// <summary>One of the quests can be ended by tickets: only one of the two versions has them.</summary>
    public bool HasTicket { get; private set; }
    readonly SortedDictionary<int, QuestRecord> records = new();
    readonly HashSet<int> shut = new();
    readonly QuestTable table;
    readonly GameTables tables;
    readonly FameBook book = new();
    readonly NpcRow officer;
    readonly NpcScriptTable scripts;
    readonly NpcScriptTable.Npc lines;

    public AllianceStock(GameTables tables, QuestTable table, NpcTable npcs, NpcScriptTable scripts, bool passed = true)
    {
        (this.table, this.tables, this.scripts) = (table, tables, scripts);
        var fame = tables.Fame;
        var def = fame.Defs.OrderByDescending(d => fame.GetLimit(d.Alliance) == null ? table.QuestIdsByAlliance(d.Alliance).Count() : 0).First();
        Alliance = def.Alliance;
        foreach (int a in fame.AllianceIds) Points(a, fame.GetGradePoint(a, fame.GetMaxGrade(a)) * 3 / 5);
        // who has the words of an alliance is one of its officers
        (officer, lines) = scripts.AllNpcs().Where(n => n.ByTag("limitFameGrade") != null || n.Select != null).Select(n => (Row: Row(npcs, n.Id, def.OfficerNpcKind), n)).FirstOrDefault(p => p.Row != null);
        if (passed && fame.GetSeason(Alliance) is { RequireQuest: not 0 } s) Put(s.RequireQuest, 2, false);
        var own = table.QuestIdsByAlliance(Alliance).Select(i => table.Quest((int)i)).Where(q => q != null).ToList();
        // one of each rank first: every ground of a row is seen; one whose words carry marks before the others
        bool Marked(QuestData q) => table.QuestDescFameUI(q.Id).Contains("<font");
        var first = own.Where(q => q.Repeat is 2 or 3).GroupBy(q => q.Rank).Select(g => (g.FirstOrDefault(Marked) ?? g.First()).Id).ToHashSet();
        foreach (var q in own.Where(q => !first.Contains(q.Id))) shut.Add(q.Id);
        var ids = first.Order().ToList();
        if (ids.Count > 0) Put(ids[0], 1, true);
        if (own.FirstOrDefault(q => q.AvailableCompletionTicket && first.Contains(q.Id) && q.Id != ids[0]) is { } t) { Put(t.Id, 1, false); HasTicket = true; }
        if (ids.LastOrDefault(i => !records.ContainsKey(i)) is > 0 and var last) Put(last, 2, false);
    }

    static NpcRow Row(NpcTable npcs, int id, int kind) => npcs.Find(id) is { } r && r.Kind == kind && !string.IsNullOrEmpty(r.Illust) ? r : null;

    public void Points(int alliance, int points) => book.Apply(new UserEnvMessage.FameByAlliance(false, new Dictionary<ushort, int> { [(ushort)alliance] = points }));
    public void Put(int quest, int state, bool done) => records[quest] = new QuestRecord(quest, state, Now - 3600, state == 2 ? Now - 60 : 0, 0, done, false);

    public AllianceQuestDialogController Dialog(UiModel model)
    {
        HasTicket &= model.IsFeatureEnabled(AllianceQuestDialogController.TicketFeature);
        return new()
        {
            Quests = table, State = this, Context = this, Rules = new QuestRules(table, this),
            Fame = new FameTexts { Table = tables.Fame, Book = book, CommonByKey = tables.Common },
            NpcId = officer?.Id ?? 0, NpcKind = tables.Fame.Defs.First(d => d.Alliance == Alliance).OfficerNpcKind, NpcScripts = lines,
            ScriptText = s => scripts.Resolve(s, "Maple"),
            NpcIllust = _ => officer?.Illust ?? "",
            ItemCountByTag = _ => Tickets,
            Send = Sent.Add, EndTalk = () => Ends++,
        };
    }

    public IReadOnlyList<QuestRecord> Records => records.Values.ToList();
    public QuestRecord Get(int questId) => records.GetValueOrDefault(questId);
    public bool CanStart(int questId) => !records.ContainsKey(questId) && !shut.Contains(questId);
    public int PlayerLevel => 99;
    public bool NpcFieldOpen(int npcId, int fieldId) => true;

    public long ServerTime => Now;
    public long ZoneOffset => 0;
    public long CharacterId => 1;
    public int? Selector => 0;
    public int? Level => 99;
    public int? GearScore => null;
    public int? JobGroup => 1;
    public int? SubJob => null;
    public long? CharacterTime => null;
    public bool? InGuild => null;
    public int? GuildLevel => null;
    public int? GuildNpcLevel => null;
    public long? GuildMemberTime => null;
    public bool? AchievementDone(uint id) => null;
    public bool? AchievementGradeCleared(uint id, int grade) => null;
    public int? FameGrade(int alliance) => tables.Fame.GetGradeByPoint(alliance, book.GetFamePoints(alliance));
    public int? MasteryGrade(int type) => null;
    public int? DungeonRecord(uint dungeon) => null;
    public int? DungeonEnterState(uint dungeon) => null;
    public int? DungeonHelperReward(uint dungeon) => null;
    public int? MentoringRole => null;
    public bool? Vip => null;
    public bool? HasEquipment(uint[] items) => null;
    public (bool Known, TermTag Tag) TermTag(string name) => (false, null);
    public bool? HasStamp(int questId) => null;
    public int? FieldId => null;
    public int? ParentField(int field) => null;
    public int? DailyCount(int questId) => 1;
    public int? WeeklyCount(int questId) => 1;
}
