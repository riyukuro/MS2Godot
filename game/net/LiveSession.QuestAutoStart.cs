using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Quest;

namespace Ms2Godot.Net;

/// <summary>
/// CQuestManager's auto start (questmanager_2.cpp): m_availableDirty, set by NotifyChangeMyLevel (MarkLevelAndAvailableDirty
/// :727), NotifyChangeMyJob (FUN_1416ca760 :735), NotifyClearAchieve (FUN_1416ca780 :742), NotifyCompleteMyPC (FUN_1416ca7a0
/// :749), NotifyGameEventChanged (OnNotifyGameEventChanged :756, ignoring remove type 1) and the quest complete packet
/// (OnQuest mode 4, :1045-1046), is cleared by UpdateQuests (:694-696) before FUN_1416d3250 sends Quest mode 8 with the auto
/// start quests the character may take (<see cref="QuestRules.AutoStartQuests"/>). The flag is 0 from the ctor (:369).
/// NotifyCompleteMyPC is the own FieldAddUser (the MyPC built, its level known), not the field answer, which comes first.
/// </summary>
public partial class LiveSession
{
    bool questAvailableDirty;
    bool questAutoStartWatched;

    /// <summary>The notifies that set m_availableDirty: the own level (NotifyChangeMyLevel), the own job change
    /// (NotifyChangeMyJob), the own pc loaded (NotifyCompleteMyPC).</summary>
    void MarkQuestAvailableDirty() => questAvailableDirty = true;

    /// <summary>OnQuest mode 4 (:1045-1046), NotifyClearAchieve (:354, :742) and NotifyGameEventChanged (:356, :756) set
    /// m_availableDirty: watched from the first field entry on.</summary>
    void WatchQuestAutoStart()
    {
        if (questAutoStartWatched) return;
        questAutoStartWatched = true;
        Quests.Rewarded += _ => questAvailableDirty = true;
        Achieves.Cleared += _ => questAvailableDirty = true;
        EventStates.Changed += (_, _, type) =>
        {
            if (Ms2.Ui.GameEventStates.MarksQuestAvailableDirty(type)) questAvailableDirty = true;
        };
    }

    /// <summary>UpdateQuests' m_availableDirty part (questmanager_2.cpp:694-696), then FUN_1416d3250 (@0x1416d3250): only in
    /// the game scene (scene 0x620000c, the game link here); nothing is sent when no quest passes.</summary>
    void TickQuestAutoStart()
    {
        if (!questAvailableDirty) return;
        questAvailableDirty = false;
        if (game == null || FieldId is not int field || Me.User == null) return;   // vfunc_o10_4: no level yet, every start check is unknown
        System.Collections.Generic.List<int> ids;
        try
        {
            var packs = PackSet.Shared(Settings.DataDir);
            var table = Ms2Godot.World.NpcTalk.ClientQuests(packs);
            ids = new QuestRules(table, QuestStartState(packs, table, field)).AutoStartQuests(field);
        }
        catch (System.Exception e) { GD.PushWarning($"live: quest auto start skipped ({e.Message})"); return; }
        if (ids.Count == 0) return;
        Send(new QuestAutoStartRequest(ids));
        GD.Print($"live: quest auto start sent {string.Join(" ", ids)}");
    }

    /// <summary>The start rules' inputs (CQuestManager::vfunc_1) as the session knows them now, on <paramref name="field"/>: the level, the
    /// job, the sub job, the fame grades, the dungeon helper rewards and the parent fields (the field mission test). The caller checks
    /// that the own user is known (<see cref="CanAskQuestStart"/>).</summary>
    public LiveQuestState QuestStartState(PackSet packs, QuestTable table, int field)
    {
        var meta = QuestMapGraph.SharedMeta(packs);
        return new LiveQuestState(Quests, table, GameSession, CharacterId, Me.User.Level, field,
                                  f => meta.ParentFields.TryGetValue(f, out int p) ? p : null)
        {
            JobGroup = Me.User.JobCode, SubJobSource = () => Me.User?.Job,
            FameGradeSource = a => Ms2.Ui.GameTables.Shared(packs, GameOptions.StringLanguage).Fame.GetGradeByPoint(a, Fame.GetFamePoints(a)),
            MasteryGradeSource = t => MasteryGradeOf(t),
            HelperRewardSource = DungeonRecords.HelperRewardFlag, DungeonEnterStateSource = QuestDungeonEnterState,
            AchievementDoneSource = id => Achieves.Find((int)id)?.State == 3,
            AchievementGradeClearedSource = (id, g) => Achieves.IsGradeCleared((int)id, g),
            StampSource = HasStamp, EquipmentSource = WearsAny,
        };
    }

    /// <summary>The start rules can be asked: in the game, on a field, with the own user (its level) known (vfunc_o10_4).</summary>
    public bool CanAskQuestStart => game != null && FieldId is int && Me.User != null;
}
