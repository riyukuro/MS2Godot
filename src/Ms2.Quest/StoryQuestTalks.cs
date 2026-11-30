namespace Ms2.Quest;

/// <summary>
/// The story quest's "talk ready" flag CStoryQuest::m_78 and the three places that read it: the remote complete's cinematic talk that
/// opens without an npc once the quest can be completed from where the player stands (the dungeon clear quests 10003060 / 61 / 65:
/// useRemote="cinematic", requireDungeonClear).
/// <list type="bullet">
/// <item>m_78 = 1 from the constructor (stringtable.cpp:164: <see cref="Created"/>) and at every field fade-in (FUN_140d73950, called
/// for each quest by CQuestManager::FUN_1416ca670 @0x1416ca670: <see cref="FadeIn"/>). It is a member of the quest object, so a
/// replaced or reloaded quest (OnQuest mode 2 and the list loads create a new one) starts at 1 again and a removed one is gone.</item>
/// <item>m_78 = 0 only in FUN_140d73970 (@0x14180fa70, stringtable.cpp:276-288), just before the talk is asked for.</item>
/// <item>Readers: FUN_140d73970 itself (<see cref="TryBegin"/>), reached from FUN_1416d3430 (@0x1416d3430, questmanager_2.cpp:2218)
/// once a second in CQuestManager::UpdateQuests (:676-678) and once at the fade-in through FUN_1416d3220 (:2185), both only while the
/// sub scene is 0x620001d (<see cref="Poll"/>), and from FUN_140d738e0 (@0x14180fbb0, stringtable.cpp:291), the button path (CQuestManager::
/// FUN_1416cf870, questmanager_2.cpp:1472): m_78 = 1, then FUN_140d73970 (<see cref="Button"/>).</item>
/// </list>
/// FUN_140d73970 answers 1 once m_78 was cleared, whether or not UITalkManager::BeginTalkWithoutNpc then opened a talk (it refuses while
/// a talk is open), so the quest is not asked again until the next fade-in or the button. The quest list stays a small closed set: only the
/// story quests whose remote complete is kind 1 can ever pass FUN_140d738c0, so only they are kept (in quest id order, the m_quests20 walk).
/// The poll runs once a second and reads no record until the field and the dungeon clear mark say the quest is ready (<see cref="QuestCommon.StoryRemoteFieldReady"/>),
/// so a quest waiting for its clear costs a few reads and no allocation.
/// </summary>
public sealed class StoryQuestTalks
{
    /// <summary>The script id of the remote complete's talk: FindQuestTalk(quest, 300) (stringtable.cpp:280).</summary>
    public const int CompleteTalk = 300;

    /// <summary>The poll period: CQuestManager::m_counter198.Check(1000) (questmanager_2.cpp:675).</summary>
    public const int PollMilliseconds = 1000;

    struct Entry { public int Id; public bool Ready; }

    readonly List<Entry> quests = new();                      // m_quests20's story quests with remoteComplete kind 1, by quest id
    uint lastPoll;
    bool polled;

    /// <summary>The quest's data (CQuestData).</summary>
    public Func<int, QuestData> Data = _ => null;
    /// <summary>The character's quest records (vfunc_o10_3). Asked only for a quest that passed every other test.</summary>
    public Func<IQuestState> State = () => null;
    /// <summary>The inputs the remote complete reads (the field, the home convenience, the dungeon clear mark). Asked once a second for a
    /// quest that is waiting, so it must not allocate.</summary>
    public Func<QuestButtonInputs> Inputs = () => new QuestButtonInputs();
    /// <summary>FindQuestTalk(quest, step) != null.</summary>
    public Func<int, int, bool> HasTalk = (_, _) => false;
    /// <summary>UITalkManager::BeginTalkWithoutNpc (@0x141b213f0, uitalkcinematic.cpp:1798) with the quest's talk of that step, the npc it
    /// shows (m_data->m_2ec, the complete npc), flags 4: the quest, the npc and the talk step. Reports whether a talk opened.</summary>
    public Func<int, int, int, bool> BeginTalk = (_, _, _) => false;

    /// <summary>The number of quests kept, for the tests.</summary>
    public int Count => quests.Count;

    /// <summary>Whether the quest is kept and its m_78 is set.</summary>
    public bool IsReady(int id) => Find(id) is var i && i >= 0 && quests[i].Ready;

    /// <summary>Whether the quest is one the poll can ever open a talk for: a story quest whose remote complete is kind 1.</summary>
    public bool IsCandidate(int id) => Data(id) is { } d && QuestCommon.IsStory(d.Type) && d.RemoteComplete == 1;

    int Find(int id)
    {
        int lo = 0, hi = quests.Count - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1, v = quests[mid].Id;
            if (v == id) return mid;
            if (v < id) lo = mid + 1; else hi = mid - 1;
        }
        return ~lo;
    }

    /// <summary>The constructor's m_78 = 1 (stringtable.cpp:164): a quest object was created (a start, a list load) or replaced.</summary>
    public void Created(int id)
    {
        int i = Find(id);
        if (!IsCandidate(id))
        {
            if (i >= 0) quests.RemoveAt(i);
            return;
        }
        var e = new Entry { Id = id, Ready = true };
        if (i >= 0) quests[i] = e; else quests.Insert(~i, e);
    }

    /// <summary>The quest object is gone (RemoveQuest, a dropped or expired quest): its m_78 with it.</summary>
    public void Removed(int id)
    {
        int i = Find(id);
        if (i >= 0) quests.RemoveAt(i);
    }

    /// <summary>The whole list was loaded again: every object is new, so every m_78 is 1.</summary>
    public void Reload(IEnumerable<int> ids)
    {
        quests.Clear();
        foreach (int id in ids) Created(id);
    }

    /// <summary>FUN_140d73950 on every quest (FUN_1416ca670, the field fade-in): m_78 = 1.</summary>
    public void FadeIn()
    {
        for (int i = 0; i < quests.Count; i++) quests[i] = new Entry { Id = quests[i].Id, Ready = true };
    }

    /// <summary>
    /// CQuestManager::FUN_1416d3430: while the sub scene is the game's, FUN_140d73970 on each quest in order until one answers 1. True
    /// when one did (the quest's talk was asked for; see <see cref="TryBegin"/>).
    /// </summary>
    public bool Poll(bool inGame)
    {
        if (!inGame) return false;
        for (int i = 0; i < quests.Count; i++)
            if (quests[i].Ready && TryBegin(i)) return true;
        return false;
    }

    /// <summary>
    /// The one-second counter of CQuestManager::UpdateQuests (m_counter198.Check(1000)): <see cref="Poll"/> when the period passed since
    /// the last run. <paramref name="now"/> is a millisecond clock. The first call runs at once, as the first Check of a new counter does.
    /// </summary>
    public bool Tick(uint now, bool inGame)
    {
        if (polled && now - lastPoll < PollMilliseconds) return false;
        polled = true;
        lastPoll = now;
        return Poll(inGame);
    }

    /// <summary>FUN_1416d3220 (questmanager_2.cpp:2185), the poll at the fade-in: the poll once, now, with the period restarted.</summary>
    public bool PollNow(uint now, bool inGame)
    {
        polled = true;
        lastPoll = now;
        return Poll(inGame);
    }

    /// <summary>
    /// CStoryQuest::FUN_140d738e0 (@0x14180fbb0, stringtable.cpp:291), the button path: m_78 = 1, then FUN_140d73970. True when the quest
    /// answered 1: its talk was asked for. A quest the poll cannot know (no kind 1 remote complete) answers 0.
    /// </summary>
    public bool Button(int id)
    {
        int i = Find(id);
        if (i < 0)
        {
            Created(id);                                      // an object the lists did not tell of: it has m_78 = 1 all the same
            i = Find(id);
            if (i < 0) return false;
        }
        quests[i] = new Entry { Id = id, Ready = true };
        return TryBegin(i);
    }

    /// <summary>
    /// CStoryQuest::FUN_140d73970 on the quest at <paramref name="i"/>: m_78 != 0, FUN_140d738c0 (the story remote complete is ready and
    /// kind 1: <see cref="QuestCommon.Dispatch738c0"/>), FindQuestTalk(id, 300); then m_78 = 0 and BeginTalkWithoutNpc. It answers 1 even when
    /// BeginTalkWithoutNpc refuses, because m_78 is cleared first.
    /// </summary>
    bool TryBegin(int i)
    {
        var e = quests[i];
        if (!e.Ready) return false;
        var d = Data(e.Id);
        if (d == null || !QuestCommon.IsStory(d.Type) || d.RemoteComplete != 1) return false;
        // the tests that read no record come first (every one is a pure read, so the order changes nothing but the cost)
        if (!QuestCommon.StoryRemoteFieldReady(d, Inputs())) return false;
        if (!HasTalk(e.Id, CompleteTalk)) return false;
        var r = State()?.Get(e.Id);
        if (r == null || !QuestCommon.Dispatch738c0(d, r, Inputs())) return false;
        e.Ready = false;                                      // m_78 = 0
        quests[i] = e;
        BeginTalk(e.Id, d.CompleteNpc, CompleteTalk);
        return true;
    }
}
