namespace Ms2.Quest;

/// <summary>
/// CQuestManager::m_field180, the mark that a dungeon or minigame result window was closed since the field faded in. It is read by
/// CStoryQuest::FUN_14180fc80 (stringtable.cpp:342-345, through CQuestManager::FUN_1416d0760 @0x1416d0760) for a quest whose
/// remoteComplete has requireDungeonClear (m_32c.m_8): without the mark the story quest's remote complete is not ready
/// (<see cref="QuestButtonInputs.DungeonClearMarked"/>). It is the one field the quest manager keeps for the client's life.
/// </summary>
public sealed class DungeonClearMark
{
    /// <summary>m_field180 != 0.</summary>
    public bool Marked { get; private set; }

    /// <summary>CQuestManager::MarkField180 (@0x1416d0740, questmanager_2.cpp:1664): m_field180 = 1, the last call of
    /// UIDungeonRewardDialog::vfunc_67 (@0x140e21b30, uidungeonrewarddialog.cpp:341), the result window's close.</summary>
    public void Mark() => Marked = true;

    /// <summary>The first line of CQuestManager::FUN_1416ca670 (@0x1416ca670, questmanager_2.cpp:717): m_field180 = 0. Its caller
    /// is UISceneGamePlay::vfunc_58 (@0x141aca570, uiscenegame.cpp:1163), the game scene's field fade-in.</summary>
    public void ClearAtFieldFadeIn() => Marked = false;
}
