using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// The game rule's event quests (CGameRule::m_5d8, a map of tag to EventQuestContext) which the QuestTag game event fills.
/// <para>GameEventQuestTag::OnStart (@0x1403be3f0, gameevent.cpp:1344-1355) adds the tag with the event's end time
/// (CGameRule::AddEventQuest, @0x140478fd0: the map is set by tag, a second event of the same tag replaces the first);
/// vfunc_6 (@0x1403be5c0, :1359) removes the tag (RemoveEventQuest, @0x140479070). The manager starts an event once per id
/// (GameEventManagerCli::Add, @0x140ceb730) and ends it when the id is removed (Packet2), updated (Packet3: the old one ends, the
/// new one starts, GameEvent::vfunc_7 @0x1402e2220) or the game scene is left (GameEventManagerCli::Clear, @0x140ceac00).</para>
/// <para>The global client asks this set where the Korean client asks the term tags (TermTagManagerCli): CubeSpawnObject::FUN_140a4f690
/// and the function cube's use check (functioncubeobject.cpp:2087) ask HasEventQuest of the NurturingQuestTag, and the quest rules
/// ask GetEventQuest of a quest's schedule tag (questdata.cpp, GetEndTime, vfunc_o10_21 and FUN_14074b210). The Korean client fills
/// the same set but never asks it, and the global server sends no TermTag packet, so <see cref="Runs"/> picks the set by protocol.</para>
/// </summary>
public sealed class EventQuestTags
{
    /// <summary>The name of the event class (gameevent.cpp:1289).</summary>
    public const string Name = "QuestTag";

    /// <summary>CGameRule::m_5d8 (the map by tag) and the events by id (GameEventManagerCli::m_events, as far as this class goes).</summary>
    readonly Dictionary<string, QuestTagEvent> byTag = new(StringComparer.Ordinal);
    readonly Dictionary<int, QuestTagEvent> byId = new();

    /// <summary>True once a login or add list of the event manager arrived (kind 0 or 1): before it the event quests are not known
    /// yet, so a scheduled quest is left undecided instead of refused (as <see cref="TermTagStore.Loaded"/> for the term tags).</summary>
    public bool Loaded { get; private set; }

    public int Count => byTag.Count;

    /// <summary>CGameRule::HasEventQuest (@0x140479100, gamerule.cpp:1420): GetEventQuest(tag) is not null.</summary>
    public bool Has(string tag) => tag != null && byTag.ContainsKey(tag);

    /// <summary>CGameRule::GetEventQuest (@0x1404791b0): the context of the tag, null when none runs.</summary>
    public QuestTagEvent Get(string tag) => tag != null && byTag.TryGetValue(tag, out var e) ? e : null;

    /// <summary>The check the global client makes where the Korean client asks CGameRule::HasTermTag: the event quest of the tag
    /// on the global protocol, the running term tag on the Korean one.</summary>
    public bool Runs(bool gms2, string tag) =>
        gms2 ? Has(tag) : tag != null && TermTagStore.Instance.Running(tag) != null;

    /// <summary>One GameEvent message: kinds 0 and 1 start an event the manager does not hold yet (the login list also marks the set
    /// as loaded), kind 2 ends a held one by id, kind 3 ends the event of the id and starts the new one.</summary>
    public void Apply(GameEventMessage m)
    {
        switch (m.Kind)
        {
            case 0:
            case 1:
                Loaded = true;
                foreach (var o in m.EventContexts)
                    if (o is QuestTagEvent e && !byId.ContainsKey(e.Id)) Start(e);
                break;
            case 2:
                foreach (int id in m.RemovedIds) Stop(id);
                break;
            case 3:
                foreach (var o in m.EventContexts)
                    if (o is QuestTagEvent e)
                    {
                        Stop(e.Id);
                        Start(e);
                    }
                break;
        }
    }

    /// <summary>OnStart: AddEventQuest(tag, context): the map is set by tag.</summary>
    void Start(QuestTagEvent e)
    {
        byId[e.Id] = e;
        byTag[e.Tag] = e;
    }

    /// <summary>vfunc_6: RemoveEventQuest(tag) takes the tag out, whichever event added it last.</summary>
    void Stop(int id)
    {
        if (!byId.Remove(id, out var e)) return;
        byTag.Remove(e.Tag);
    }

    /// <summary>GameEventManagerCli::Clear (@0x140ceac00): the scene is left, every event ends.</summary>
    public void Clear()
    {
        byTag.Clear();
        byId.Clear();
        Loaded = false;
    }
}
