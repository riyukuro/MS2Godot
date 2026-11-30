namespace Ms2.Quest;

/// <summary>
/// The remote accept talk: CQuestManager::FUN_1416d3510 (@0x1416d3510, questmanager_2.cpp:2248-2266) opens, without an npc, the accept
/// talk (script 100) of the first quest the character may take from where it stands whose remoteAccept is kind 1 (useRemote="cinematic").
/// <list type="bullet">
/// <item>The list is QuestDataTable::GetRemoteAcceptQuestIds (m_1d8, quest id order: <see cref="QuestTable.RemoteAcceptQuestIds"/>).
/// For each id, in order: the quest's data (GetQuestData, skipped when missing), m_320.m_0 == 1, the field (m_320.m_4: 0 any field,
/// else WorldService::GetFieldId() must be it), the own home (m_320.m_4 == 62000000 needs FUN_1418fd280, the own account owns the
/// house), CQuestManager::vfunc_1(id, 0) (the start rules, <see cref="QuestRules.CanStart(int)"/>), FindQuestTalk(id, 100). The first
/// quest that passes all of them gets UITalkManager::BeginTalkWithoutNpc(script, m_2e8 the start npc, 4, 0) and the walk ends with 1,
/// whether or not the talk manager opened it (it refuses while a talk is open). One talk per run.</item>
/// <item>Two callers. The field fade-in: FUN_1416ca670 -> FUN_1416d3220 (:2185-2189) runs it when the remote complete poll
/// (FUN_1416d3430, <see cref="StoryQuestTalks"/>) opened nothing; there is no sub scene test of its own (<see cref="FadeIn"/>).
/// CQuestManager::UpdateQuests (:684-689): m_levelDirty, set by NotifyChangeMyLevel (MarkLevelAndAvailableDirty :727-731) and by the quest
/// complete packet (OnQuest mode 4, :1045), is cleared and the walk run only while the sub scene is 0x620001d; elsewhere the flag waits
/// (<see cref="Tick"/>). The flag is 0 from the constructor (:350).</item>
/// </list>
/// The walk reads the rules only for the quests of this field (and the any-field ones), and runs only at a fade-in, a level change or a
/// quest completion: nothing per frame but the flag's test.
/// </summary>
public sealed class RemoteAcceptTalks
{
    /// <summary>The script id of the accept talk: FindQuestTalk(quest, 100) (questmanager_2.cpp:2260).</summary>
    public const int AcceptTalk = 100;

    /// <summary>The field id the own home test is for (questmanager_2.cpp:2258).</summary>
    public const int HomeField = 62000000;

    /// <summary>GetRemoteAcceptQuestIds: m_1d8, the kind 1 remote accept quests in quest id order.</summary>
    public Func<IReadOnlyList<uint>> Ids = () => Array.Empty<uint>();
    /// <summary>GetQuestData: the quest's data, null when the table has none.</summary>
    public Func<int, QuestData> Data = _ => null;
    /// <summary>The field (WorldService::GetFieldId) and the own home (FUN_1418fd280, <see cref="QuestButtonInputs.HomeConvenience"/>).</summary>
    public Func<QuestButtonInputs> Inputs = () => new QuestButtonInputs();
    /// <summary>CQuestManager::vfunc_1(id, 0): the character may take the quest now. An unknown input answers false.</summary>
    public Func<int, bool> CanStart = _ => false;
    /// <summary>FindQuestTalk(quest, step) != null.</summary>
    public Func<int, int, bool> HasTalk = (_, _) => false;
    /// <summary>UITalkManager::BeginTalkWithoutNpc with the quest's talk of that step, the npc it shows (m_2e8, the start npc), flags 4,
    /// sound 0: the quest, the npc and the talk step. Reports whether a talk opened (the walk does not read it).</summary>
    public Func<int, int, int, bool> BeginTalk = (_, _, _) => false;

    bool levelDirty;

    /// <summary>CQuestManager::m_levelDirty: a level change or a quest completion waits for the game sub scene.</summary>
    public bool LevelDirty => levelDirty;

    /// <summary>MarkLevelAndAvailableDirty (NotifyChangeMyLevel, questmanager_2.cpp:727-731) and OnQuest mode 4 (:1045): m_levelDirty = 1.</summary>
    public void MarkLevelDirty() => levelDirty = true;

    /// <summary>
    /// CQuestManager::UpdateQuests' m_levelDirty part (questmanager_2.cpp:684-689): while the sub scene is 0x620001d
    /// (<paramref name="inGame"/>) the flag is cleared and the walk runs; otherwise the flag stays. True when the walk asked for a talk.
    /// </summary>
    public bool Tick(bool inGame)
    {
        if (!levelDirty || !inGame) return false;
        levelDirty = false;
        return Run();
    }

    /// <summary>FUN_1416d3220 (questmanager_2.cpp:2185-2189), the fade-in's half: the walk runs when the remote complete poll
    /// (<paramref name="storyTalkBegun"/>, FUN_1416d3430's answer) opened nothing. True when the walk asked for a talk.</summary>
    public bool FadeIn(bool storyTalkBegun) => !storyTalkBegun && Run();

    /// <summary>CQuestManager::FUN_1416d3510 (@0x1416d3510): the walk. True when it asked for a quest's accept talk (one at most).</summary>
    public bool Run()
    {
        var ids = Ids();
        if (ids == null || ids.Count == 0) return false;
        var live = Inputs();
        int map = live.FieldId;                                       // WorldService::GetFieldId()
        for (int i = 0; i < ids.Count; i++)
        {
            int id = (int)ids[i];
            var d = Data(id);
            if (d == null) continue;
            if (d.RemoteAccept != 1) continue;                        // m_320.m_0
            int field = d.RemoteRequireField;                         // m_320.m_4
            if (field != 0 && field != map) continue;
            if (field == HomeField && !live.HomeConvenience) continue;   // FUN_1418fd280
            if (!CanStart(id)) continue;                              // vfunc_1(id, 0)
            if (!HasTalk(id, AcceptTalk)) continue;                   // FindQuestTalk(id, 100)
            BeginTalk(id, d.StartNpc, AcceptTalk);
            return true;
        }
        return false;
    }
}
