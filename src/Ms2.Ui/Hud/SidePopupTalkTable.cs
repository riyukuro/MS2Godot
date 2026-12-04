using System.Xml.Linq;
using Ms2.Formats.World;

namespace Ms2.Ui.Hud;

/// <summary>
/// CSidePopupTalkTable (client/ms2/uisidepopuptalk_3.cpp, uisidepopuptalk.h): the side popups Table/SidePopupTalk.xml keys by
/// event kind and key (the quest or the npc). Init (@0x140e8e020) reads the &lt;popup&gt; rows FUN_14028faa0 picks by "id"
/// and keeps the rows whose eventType names a condition class (CSidePopupCondition{eventType}).
/// </summary>
public sealed class SidePopupTalkTable
{
    /// <summary>eSidePopupEvent: the condition classes' m_eKind.</summary>
    public const int QuestAccept = 1, QuestProgress = 2, QuestSatisfied = 3, QuestComplete = 4, BossRegen = 5;

    /// <summary>One row (PopupData): its popup (the table's SidePopupTalkParam with its scripts), the map (m_nMapId, 0 any)
    /// and QuestProgress's args (CSidePopupConditionQuestProgress m_args).</summary>
    public sealed record Row(int Kind, uint Key, SidePopupTalkParam Param, int Map, IReadOnlyList<int> Args);

    readonly SortedDictionary<(int Kind, uint Key), Row> rows = new();   // m_popups, a std::map on (kind, key)

    public static readonly SidePopupTalkTable Empty = new(null);

    public IEnumerable<Row> Rows => rows.Values;

    /// <summary>
    /// Init: per row eventType -> the kind (the condition class's constructor), "key" (CSidePopupCondition::vfunc_2) and for
    /// QuestProgress its "args" (vfunc_2 @0x140e8de10); uiType by Parse_14021abf0 (talk 0, movie 1, cutin 2, talkbottom 3,
    /// else 0), usm the movie name, illust the icon, script the string ids (XmlTokenList), duration (m_nNpcId), voice
    /// (m_strSound), sound (m_strScript) and map. A later row with the same kind and key replaces the earlier.
    /// </summary>
    public SidePopupTalkTable(IEnumerable<XElement> picked)
    {
        if (picked == null) return;
        foreach (var e in picked)
        {
            int kind = KindOf((string)e.Attribute("eventType"));
            if (kind < 0) continue;
            uint key = unchecked((uint)ReservedWords.Atoi((string)e.Attribute("key") ?? ""));
            var scripts = Tokens(e, "script").Select(ReservedWords.Atoi).ToArray();
            var args = kind == QuestProgress ? Tokens(e, "args").Select(ReservedWords.Atoi).ToArray() : Array.Empty<int>();
            var param = new SidePopupTalkParam(UiType((string)e.Attribute("uiType")), (string)e.Attribute("usm") ?? "",
                (string)e.Attribute("illust") ?? "", ReservedWords.Atoi((string)e.Attribute("duration") ?? ""),
                (string)e.Attribute("voice") ?? "", (string)e.Attribute("sound") ?? "", "") { Scripts = scripts };
            int map = ReservedWords.Atoi((string)e.Attribute("map") ?? "");
            rows[(kind, key)] = new Row(kind, key, param, map, args);
        }
    }

    /// <summary>The condition class CreateClassObject makes of "CSidePopupCondition{eventType}" (uisidepopuptalk_3.cpp:296-310
    /// registrars); -1 for a name with no class (the row is skipped). The base class (an empty eventType) has kind 0.</summary>
    static int KindOf(string type) => (type ?? "") switch
    {
        "" => 0,
        "QuestAccept" => QuestAccept,
        "QuestProgress" => QuestProgress,
        "QuestSatisfied" => QuestSatisfied,
        "QuestComplete" => QuestComplete,
        "BossRegen" => BossRegen,
        _ => -1,
    };

    /// <summary>Parse_14021abf0 (commonenum.cpp:851): the side popup ui type of a name, case-insensitive; 0 otherwise.</summary>
    static int UiType(string s) =>
        string.Equals(s, "movie", StringComparison.OrdinalIgnoreCase) ? 1
        : string.Equals(s, "cutin", StringComparison.OrdinalIgnoreCase) ? 2
        : string.Equals(s, "talkbottom", StringComparison.OrdinalIgnoreCase) ? 3 : 0;

    /// <summary>XmlTokenList: CString::Tokenize on ",", no empty token.</summary>
    static string[] Tokens(XElement e, string name) =>
        ((string)e.Attribute(name) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// Find (@0x140e8e5b0): the row of the kind and key whose condition holds now (vfunc_3: 1 for every class but
    /// QuestProgress, whose quest must have every progress counter equal to its args, <paramref name="questProgress"/>) and
    /// whose map is 0 or <paramref name="fieldId"/> (WorldService::GetFieldId); null otherwise.
    /// </summary>
    public Row Find(int kind, uint key, int fieldId, Func<uint, IReadOnlyList<int>, bool> questProgress = null)
    {
        if (!rows.TryGetValue((kind, key), out var r)) return null;
        if (kind == QuestProgress && questProgress?.Invoke(key, r.Args) != true) return null;
        if (r.Map != 0 && r.Map != fieldId) return null;
        return r;
    }

    /// <summary>
    /// FindByMap (@0x140e8e7a0): the first row in (kind, key) order that names the map (m_nMapId not 0, equal to
    /// <paramref name="mapId"/>) and whose vfunc_4 holds. vfunc_4 is 0 for the base class (QuestAccept, QuestComplete and
    /// BossRegen keep it), the quest being complete for QuestSatisfied (<paramref name="questComplete"/>) and the same
    /// every-counter-equals-args check as <see cref="Find"/> for QuestProgress (<paramref name="questProgress"/>).
    /// </summary>
    public Row FindByMap(int mapId, Func<uint, IReadOnlyList<int>, bool> questProgress, Func<uint, bool> questComplete)
    {
        foreach (var r in rows.Values)
        {
            if (r.Map == 0 || r.Map != mapId) continue;
            bool holds = r.Kind switch
            {
                QuestSatisfied => questComplete?.Invoke(r.Key) == true,
                QuestProgress => questProgress?.Invoke(r.Key, r.Args) == true,
                _ => false,
            };
            if (holds) return r;
        }
        return null;
    }
}
