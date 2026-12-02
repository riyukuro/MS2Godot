using Ms2.Formats.World;
using Ms2.Quest;

namespace Ms2.Ui.WorldMap;

/// <summary>
/// The quest lines of the world map (UIWorldMapDialog, uiworldmapdialog.cpp): the quest mode's tooltip lines per tile
/// (AddQuestIcons @0x141b59d40 and AddQuestLine @0x141b58670, the AddtionalInfo m_28 list). The list sorts as
/// WorldMapTooltipLess (worldmapmanager.cpp:296) and goes out as the quest, questType and questLevel arrays (FUN_141b5fb80 :2197).
/// </summary>
public sealed class WorldMapQuests
{
    /// <summary>UIWorldMap::TooltipEntry: m_0 the quest, m_4 the kind (icon), m_8 the line, m_10 the quest's level.</summary>
    public readonly record struct Line(int QuestId, int Kind, string Text, int Level);

    public QuestTable Table;
    /// <summary>CQuestManager: the records, the level and the npc field windows.</summary>
    public IQuestState State;
    public FieldMeta Meta;
    public WorldMapTable Map;
    /// <summary>The common string of a block id (GetStringCommon / BlockFormat's text).</summary>
    public Func<int, string> Common = _ => "";
    /// <summary>GetQuestName: the quest's name with the value words replaced (the table's, unless set).</summary>
    public Func<int, string> QuestName;
    string NameOf(int id) => QuestName != null ? QuestName(id) : Table.QuestName(id);

    /// <summary>The setting block m_display.m_18[0..2] (CGameOption etc: epic, world and others, repeatable) and [3] (displayProperQuest).</summary>
    public bool DisplayEpic = true, DisplayWorld = true, DisplayRepeat = true, DisplayProper;

    readonly Dictionary<uint, List<Line>> tileLines = new();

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

    /// <summary>WorldMapTooltipLess (worldmapmanager.cpp:296): the kind ascending, the level descending within a kind.
    /// The client's std::sort leaves equal entries in no defined order; here they stay in the order they were added.</summary>
    static IReadOnlyList<Line> Sorted(Dictionary<uint, List<Line>> lines, uint field) =>
        lines.TryGetValue(field, out var l) ? l.OrderBy(x => x.Kind).ThenByDescending(x => (ushort)x.Level).ToList() : Array.Empty<Line>();

    /// <summary>FUN_141b622d0 (:2579): the level line of an entry, BlockFormat 0x714 for the in-progress and too-high kinds
    /// (5, 10), else 0x713.</summary>
    public string LevelLine(Line l) => Fill(l.Kind is 5 or 10 ? 0x714 : 0x713, (ushort)l.Level);

    /// <summary>The quest, questType and questLevel members of a tile object (FUN_141b5fb80).</summary>
    public void Members(IReadOnlyList<Line> lines, Dictionary<string, object> o)
    {
        o["quest"] = lines.Select(l => (object)l.Text).ToArray();
        o["questType"] = lines.Select(l => (object)l.Kind).ToArray();
        o["questLevel"] = lines.Select(l => (object)LevelLine(l)).ToArray();
    }
}
