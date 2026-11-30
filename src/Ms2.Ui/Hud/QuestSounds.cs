using Ms2.Net.Packets;
using Ms2.Quest;
using QuestRecord = Ms2.Net.Packets.QuestRecord;

namespace Ms2.Ui.Hud;

/// <summary>
/// The quest packet's system sounds (CQuestManager::OnQuest, questmanager_2.cpp:1004-1047), through
/// <see cref="UiSound.Play"/> (PlaySystemSound):
/// <list type="bullet">
/// <item>a start (mode 2): CQuest::DecodeStart ends with PlayAcceptSound (questmanager_1.cpp:389-400, :295-300), the row's
/// notify acceptSoundKey, else "quest_accept";</item>
/// <item>progress (mode 3): CQuest::DecodeProgress ends with PlayProgressSound (:403-417, :303-306), "quest_complete"
/// when the quest is complete (IsComplete, :106-113) and "quest_progress" while it is not. Every count packet plays it,
/// so an interact object, a kill or a talk that counts toward a quest sounds once the server sends its count;</item>
/// <item>a reward (mode 4): CQuest::Complete ends with PlayRewardSound (:419-425, :309-314), the row's notify
/// completeSoundKey, else "quest_reward".</item>
/// </list>
/// CQuestManager::CreateQuestByType (questmanager_2.cpp:803-827) makes a CDailyMission for quest type 3 and a CEventMission
/// for type 5, whose three sounds are empty (questmissionclasses.cpp:116-120, :209-213). A quest without data is never
/// made (CQuest::Init, :1010), so it plays nothing.
/// STILL-OPEN: CQuestManager::UpdateQuestProgress's own count recheck (questmanager_2.cpp:1411-1424) plays the same
/// progress sound when an item count rises; ours does not run that recheck.
/// </summary>
public sealed class QuestSounds
{
    public const string Accept = "quest_accept", Progressed = "quest_progress", Completed = "quest_complete", Reward = "quest_reward";

    /// <summary>The quest's data, null when the quest data lacks it.</summary>
    public Func<int, QuestData> Data = _ => null;
    /// <summary>The quest book's record after the packet applied (QuestBook.Get).</summary>
    public Func<int, QuestRecord> Record = _ => null;

    /// <summary>The quest types whose class plays no sound: CDailyMission (3) and CEventMission (5).</summary>
    public static bool Silent(int type) => type is 3 or 5;

    QuestData Sounding(int id) => Data(id) is { } d && !Silent(d.Type) ? d : null;

    public void Started(int id)
    {
        if (Sounding(id) is { } d) UiSound.Play(d.AcceptSound.Length > 0 ? d.AcceptSound : Accept);
    }

    public void Progress(int id)
    {
        if (Sounding(id) is not { } d) return;
        var r = Record(id);
        UiSound.Play(r != null && QuestRules.IsComplete(d, r.State, r.Progress) ? Completed : Progressed);
    }

    public void Rewarded(int id)
    {
        if (Sounding(id) is { } d) UiSound.Play(d.CompleteSound.Length > 0 ? d.CompleteSound : Reward);
    }
}
