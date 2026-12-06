using Ms2.Net.Packets;
using Ms2.Ui.Hud;

namespace Ms2Godot.Net;

/// <summary>
/// The dungeon enter answer (0x19, CSceneStateGame::OnFieldEntrance @0x14170fc70, scenestategame.cpp:2366): result 0 stores the
/// dungeon enter states (CMyCharacter::OnDungeonEnterStatePacket, notifydebugstate.cpp:244) and tells the guide
/// (NotifyDungeonEnterState, CGuideManager::OnDungeonEnterState); result 1 and 2 are system notices.
/// <para>The quest rules' EnterDungeon check (QuestRules, questmanager_2.cpp:527) reads the same table through
/// <see cref="LiveQuestState.DungeonEnterStateSource"/>.</para>
/// </summary>
public partial class LiveSession
{
    /// <summary>FUN_14093b970 (the achievement's name) for the limit 13 notice; set by the HUD (the trophy texts).</summary>
    public Func<int, string> LimitAchieveName;

    /// <summary>FUN_141812290(id, 1, "name") (the additional effect's name) for the limit 17 notice; set by the HUD.</summary>
    public Func<uint, string> LimitEffectName;

    /// <summary>CMyCharacter::m_states and its NotifyDungeonEnterState (<see cref="DungeonEnterStates.Changed"/>).</summary>
    public DungeonEnterStates DungeonEnterTable { get; } = new();

    /// <summary>CMyCharacter::GetDungeonEnterState (@0x140d9f880): the stored state, 0 for an id no packet named.</summary>
    public int DungeonEnterStateOf(int dungeonId) => DungeonEnterTable.StateOf(dungeonId);

    /// <summary>The quest rules' view of the table (CQuestManager::vfunc_o10_16, questmanager_2.cpp:527): the stored state of the dungeon, 0 when none was sent.</summary>
    public int? QuestDungeonEnterState(uint dungeon) => DungeonEnterStateOf((int)dungeon);

    /// <summary>True once an enter state packet arrived; before it the table is not known (a server that never sends it).</summary>
    public bool DungeonEnterStatesKnown => DungeonEnterTable.Known;

    /// <summary>The last FieldEntrance that was not result 0 (a refused entry: its result, limit type and id), for the scripted runs' log.</summary>
    public (int Result, int Type, int Id)? LastFieldEntranceRefusal { get; set; }

    void OnFieldEntrance(FieldEntrance m)
    {
        if (m.Result != 0) LastFieldEntranceRefusal = (m.Result, m.Type, m.Id);
        if (LiveCheck && m.Result != 0) Godot.GD.Print($"live: FieldEntrance result {m.Result} type {m.Type} id {m.Id}");
        switch (m.Result)
        {
            case 0:
                DungeonEnterTable.Apply(m.Entries);   // m_states[key] = state, then NotifyDungeonEnterState (the open room window refreshes)
                guide?.OnDungeonEnterState();
                break;
            case 1:
                SystemNoticeSink?.Invoke(MessageBoxData.Common(0x99d));
                break;
            case 2:
            {
                if (DungeonRoomOf == null) { ReadNotApplied("FieldEntrance", 2); break; }
                var text = EnterLimitNotice.Text(m.Type, DungeonRoomOf(m.Id), MessageBoxData.Common, k => MessageBoxData.CommonByKey(k) ?? "",
                    LimitAchieveName, LimitEffectName);
                if (text == null) ReadNotApplied("FieldEntrance", 2);
                else if (text.Length != 0) SystemNoticeSink?.Invoke(text);
                break;
            }
        }
    }
}
