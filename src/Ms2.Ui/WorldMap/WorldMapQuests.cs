using Ms2.Formats.World;
using Ms2.Quest;

namespace Ms2.Ui.WorldMap;

/// <summary>
/// The quest lines of the world map (UIWorldMapDialog, uiworldmapdialog.cpp): the quest mode's tooltip lines per tile
/// (AddQuestIcons @0x141b59d40 and AddQuestLine @0x141b58670, the AddtionalInfo m_28 list) and the npc quest lines every tile
/// shows (FUN_141b58f80 @0x141b58f80 with CollectNpcQuests @0x141b5c7a0 and AddNpcQuestLine @0x141b58830, the IconInfo m_80
/// list). Both lists sort as WorldMapTooltipLess (worldmapmanager.cpp:296) and go out as the quest, questType and
/// questLevel arrays (FUN_141b5fb80 :2197, FUN_141b5e580 :2015).
/// </summary>
public sealed class WorldMapQuests
{
    /// <summary>UIWorldMap::TooltipEntry: m_0 the quest, m_4 the kind (icon), m_8 the line, m_10 the quest's level.</summary>
    public readonly record struct Line(int QuestId, int Kind, string Text, int Level);

    public QuestTable Table;
    /// <summary>CQuestManager: the records, the level, CanStart (vfunc_1) and the npc field windows.</summary>
    public IQuestState State;
    public QuestRules Rules;
    public NpcQuestMarks Marks;
    public FieldMeta Meta;
    public WorldMapTable Map;
    /// <summary>CQuestMaskTable::CheckNpc; null when the data has no masks (every npc passes).</summary>
    public QuestMaskTable Masks;
    public Func<int, QuestMaskTable.QuestStatus> MaskStatus = QuestMaskTable.NoQuests;
    /// <summary>The common string of a block id (GetStringCommon / BlockFormat's text).</summary>
    public Func<int, string> Common = _ => "";
    /// <summary>CStringTable FUN_141811980(3, id): a map's name.</summary>
    public Func<uint, string> MapName = _ => "";
    /// <summary>GetQuestName: the quest's name with the value words replaced (the table's, unless set).</summary>
    public Func<int, string> QuestName;
    string NameOf(int id) => QuestName != null ? QuestName(id) : Table.QuestName(id);
    /// <summary>WorldService::GetFieldId: the field the dialog opens on (FUN_141b69690).</summary>
    public int FieldId;

    /// <summary>The setting block m_display.m_18[0..2] (CGameOption etc: epic, world and others, repeatable) and [3] (displayProperQuest).</summary>
    public bool DisplayEpic = true, DisplayWorld = true, DisplayRepeat = true, DisplayProper;

    readonly Dictionary<uint, List<Line>> tileLines = new();
    readonly Dictionary<uint, List<Line>> npcLines = new();

    /// <summary>DisplaySetting::FUN_141b95080 (worldmapmanager.cpp:327): the display filter shows a quest.</summary>
    public bool Shown(QuestData q, int playerLevel)
    {
        if (q == null) return false;
        if (DisplayProper && Math.Abs(q.Level - (ushort)playerLevel) > 5) return false;
        if (q.Type == 0) return DisplayEpic;        // IsEpicQuest
        if (q.Type == 2) return true;               // FUN_140764080: an event quest
        if (q.Repeat != 0) return DisplayRepeat;    // FUN_1407640c0
        return DisplayWorld;
    }

    /// <summary>
    /// FUN_141b62ac0 (:2596): the quest's type picks the value: epic a0, event a3, the world-map kinds 8 and 9 a1, a world quest
    /// (1 and 6) a2 when it repeats else a1, every other type a1. A quest with no data gives a1.
    /// </summary>
    public static int ByKind(QuestData q, int a0, int a1, int a2, int a3)
    {
        if (q == null) return a1;
        return q.Type switch { 0 => a0, 2 => a3, 8 or 9 => a1, 1 or 6 => q.Repeat != 0 ? a2 : a1, _ => a1 };
    }

    int ByKind(int questId, int a0, int a1, int a2, int a3) => ByKind(Table.Quest(questId), a0, a1, a2, a3);

    /// <summary>GetParentFieldId (:2257): the field's outdoor field, else itself.</summary>
    uint ParentOf(uint field) => Meta != null && Meta.ParentFields.TryGetValue((int)field, out int p) ? (uint)p : field;

    /// <summary>
    /// CFieldMetaTable::GetNpcMapSearchFields (@0x1406fb3a0): the npc's fields in order, each once, whose time window holds, that
    /// the field table finds with its mapSearch flag set.
    /// </summary>
    List<uint> NpcMapSearchFields(int npc)
    {
        var list = new List<uint>();
        if (Meta == null || !Meta.NpcFields.TryGetValue(npc, out var fields)) return list;
        foreach (int f in fields)
        {
            if (list.Contains((uint)f)) continue;
            if (Meta.TimedNpcFields.Contains((npc, f)) && !State.NpcFieldOpen(npc, f)) continue;
            if (Map.FindField((uint)f) is not { MapSearch: true }) continue;
            list.Add((uint)f);
        }
        return list;
    }

    string Fill(int id, params object[] args)
    {
        string text = Common(id) ?? "";
        for (int i = 0; i < args.Length; i++)
            text = text.Replace("{" + i + "}", Convert.ToString(args[i], System.Globalization.CultureInfo.InvariantCulture));
        return text;
    }

    // ---- quest mode: the tile's lines ----

    /// <summary>
    /// ClearAddtionalInfos and AddQuestIcons (:1304): every started quest (GetQuestsFiltered state 1, any type, any group) the
    /// display filter shows. A finished one (IsComplete) is listed on its complete npc's search fields' tiles, kind by the
    /// quest's type (1-4); the others on the tiles of their progress maps (m_fields), kind 5.
    /// </summary>
    public void BuildTileLines(int playerLevel)
    {
        tileLines.Clear();
        foreach (var r in State.Records)
        {
            if (r.State != 1) continue;
            var q = Table.Quest(r.Id);
            if (q == null || !Shown(q, playerLevel)) continue;
            if (r.Complete)
            {
                foreach (uint f in NpcMapSearchFields(q.CompleteNpc))
                    AddQuestLine(ParentOf(f), r.Id, q.Level, true);
            }
            else
            {
                foreach (uint f in q.Fields)
                    AddQuestLine(ParentOf(f), r.Id, q.Level, false);
            }
        }
    }

    /// <summary>AddQuestLine (:1061): one line per quest on a tile, the related kind 1-4 or 5 for a quest still to do.</summary>
    void AddQuestLine(uint field, int questId, int level, bool related)
    {
        if (!tileLines.TryGetValue(field, out var list)) tileLines[field] = list = new List<Line>();
        if (list.Exists(l => l.QuestId == questId)) return;
        list.Add(new Line(questId, related ? ByKind(questId, 1, 2, 3, 4) : 5, NameOf(questId), level));
    }

    /// <summary>The tile's quest lines in quest mode, sorted as WorldMapTooltipLess (FUN_141b5fb80).</summary>
    public IReadOnlyList<Line> TileLines(uint field) => Sorted(tileLines, field);

    // ---- every mode: the npc quest lines of a tile ----

    /// <summary>
    /// FUN_141b58f80 (:1162): for every field with npcs (the field table's own, or the outdoor field of an indoor one) that
    /// can be entered (FUN_140a55d20: enterAdminLevel 0) and is not another continent's when the continent hides them
    /// (hideOtherWorldQuest), the quests of its npcs (CollectNpcQuests with the character's level + 1): each start the npc
    /// can give (CanStart; kind 10 when the quest wants more level, else 6-9 by its type) and each completion (kind 1-4 by its
    /// type when it can be completed, kind 5 when it is in progress here). The quest mask of the npc in its own field
    /// and the HideWorldMap property (3) leave a quest out.
    /// </summary>
    public void BuildNpcLines(int playerLevel)
    {
        npcLines.Clear();
        if (Meta == null || Rules == null || Marks == null) return;     // offline the character can accept nothing
        int continent = Map.FindField((uint)FieldId)?.Continent ?? 0;
        bool hideOther = Map.HideOtherWorldQuest(continent);
        ushort level = (ushort)playerLevel;
        foreach (var (npcField, npcs) in Meta.FieldNpcs)
        {
            uint parent = Meta.ParentFields.TryGetValue(npcField, out int p) ? (uint)p : 0;
            uint field = parent != 0 ? parent : (uint)npcField;
            if (Map.FindField(field) is not { } target) continue;
            if (target.EnterAdminLevel > 0) continue;
            if (hideOther && continent != target.Continent) continue;
            CollectNpcQuests(npcs, level, 1, out var starts, out var completes);
            foreach (var q in starts)
            {
                int npc = q.StartNpc;
                if (!MaskPass(npcField, npc) || q.HasProperty(3)) continue;
                if (Rules.CanStart(q.Id, npc) != true) continue;
                int kind = (ushort)q.Require.Level > level ? 10 : ByKind(q, 6, 7, 8, 9);
                AddNpcQuestLine(field, npcField, parent, kind, q.Id, q.Level, q.Type);
            }
            foreach (var q in completes)
            {
                int npc = q.CompleteNpc;
                if (!MaskPass(npcField, npc) || q.HasProperty(3)) continue;
                var r = State.Get(q.Id);
                bool active = r is { State: 1, Expired: false };
                if (active && r.Complete && (npc == 0 || q.CompleteNpc == npc))                     // FUN_140746ba0 == 0
                    AddNpcQuestLine(field, npcField, parent, ByKind(q, 1, 2, 3, 4), q.Id, q.Level, q.Type);
                else if (active && !r.Complete && q.CompleteNpc == npc)                             // FUN_140746850
                    AddNpcQuestLine(field, npcField, parent, 5, q.Id, q.Level, q.Type);
            }
        }
    }

    bool MaskPass(int field, int npc) => Masks == null || Masks.CheckNpc(field, npc, MaskStatus);

    /// <summary>
    /// CollectNpcQuests (:1754): each npc's quests (GetQuestIdsByNpc) except those of a tutorial chapter (FUN_1416e8060), those
    /// the display filter hides and those that want more than level + range; the npc's starts and completes, each quest once.
    /// </summary>
    void CollectNpcQuests(List<int> npcs, ushort level, int range, out List<QuestData> starts, out List<QuestData> completes)
    {
        var s = new SortedDictionary<int, QuestData>();
        var c = new SortedDictionary<int, QuestData>();
        foreach (int npc in npcs)
            foreach (int id in Marks.Quests(npc))
            {
                var q = Table.Quest(id);
                if (q == null || Table.IsTutorial(q.Chapter) || !Shown(q, level)) continue;
                if ((ushort)q.Require.Level > level + range) continue;
                if (q.StartNpc == npc) s[q.Id] = q;
                if (q.CompleteNpc == npc) c[q.Id] = q;
            }
        starts = s.Values.ToList();
        completes = c.Values.ToList();
    }

    /// <summary>
    /// AddNpcQuestLine (:1085): one line per quest on a tile. The line is the kind's block (0x720 for the complete kinds 1-4,
    /// 0x721 in progress, 0x722 the start kinds 6-9, 0x723 too high a level) of the quest type's tag (0x72a epic, 0x72b world),
    /// the name and, for an indoor field's npc, " (the indoor field's name)".
    /// </summary>
    void AddNpcQuestLine(uint field, int npcField, uint parent, int kind, int questId, int level, int type)
    {
        if (!npcLines.TryGetValue(field, out var list)) npcLines[field] = list = new List<Line>();
        if (list.Exists(l => l.QuestId == questId)) return;
        string npc = parent > 0 ? " (" + MapName((uint)npcField) + ")" : "";
        string state = type switch { 0 => Common(0x72a) ?? "", 1 => Common(0x72b) ?? "", _ => "" };
        string name = NameOf(questId);
        string text = kind switch
        {
            >= 1 and <= 4 => Fill(0x720, state, name, npc),
            5 => Fill(0x721, state, name, npc),
            >= 6 and <= 9 => Fill(0x722, state, name, npc),
            10 => Fill(0x723, state, name, npc),
            _ => "",
        };
        list.Add(new Line(questId, kind, text, level));
    }

    /// <summary>The tile's npc quest lines (IconInfo m_80), sorted as WorldMapTooltipLess (FUN_141b5e580).</summary>
    public IReadOnlyList<Line> NpcLines(uint field) => Sorted(npcLines, field);

    /// <summary>WorldMapTooltipLess (worldmapmanager.cpp:296): the kind ascending, the level descending within a kind.
    /// The client's std::sort leaves equal entries in no defined order; here they stay in the order they were added.</summary>
    static IReadOnlyList<Line> Sorted(Dictionary<uint, List<Line>> lines, uint field) =>
        lines.TryGetValue(field, out var l) ? l.OrderBy(x => x.Kind).ThenByDescending(x => (ushort)x.Level).ToList() : Array.Empty<Line>();

    /// <summary>FUN_141b622d0 (:2579): the level line of an entry, BlockFormat 0x714 for the in-progress and too-high kinds
    /// (5, 10), else 0x713.</summary>
    public string LevelLine(Line l) => Fill(l.Kind is 5 or 10 ? 0x714 : 0x713, (ushort)l.Level);

    /// <summary>The quest, questType and questLevel members of a tile object (FUN_141b5fb80 / FUN_141b5e580).</summary>
    public void Members(IReadOnlyList<Line> lines, Dictionary<string, object> o)
    {
        o["quest"] = lines.Select(l => (object)l.Text).ToArray();
        o["questType"] = lines.Select(l => (object)l.Kind).ToArray();
        o["questLevel"] = lines.Select(l => (object)LevelLine(l)).ToArray();
    }
}
