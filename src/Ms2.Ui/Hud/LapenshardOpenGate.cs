namespace Ms2.Ui.Hud;

/// <summary>
/// The opening condition of the lapenshard window, UILapenshardSystemDialog::vfunc_73 (@0x140c62000,
/// uilapenshardsystemdialog.cpp:2060). Behind the base dialog's condition and the content shutdown flag 0x5b (notice 0x2f7), the
/// constant LapenShardOpenQuestID must hold exactly two quest ids (the client names them nNewbie then nQuest; in the data the first is the epic quest 20002391); the window opens when
/// the input handler is in debug mode or either quest is rewarded. Otherwise it refuses with a system notice naming a quest:
/// s_lapenshard_open_newbie_quest_message with the second quest's name for job group 1, s_lapenshard_open_quest_message with
/// the first quest's name for any other job group.
/// The GMS2 constant holds a single quest (the epic one); there that quest alone decides. STILL-OPEN: CContentShutdown 0x5b is not kept (see LapenshardData), so it reads as off.
/// </summary>
public static class LapenshardOpenGate
{
    /// <summary>The newbie notice's common-string key (job group 1).</summary>
    public const string NewbieNoticeKey = "s_lapenshard_open_newbie_quest_message";
    /// <summary>The notice's common-string key for every other job group.</summary>
    public const string NoticeKey = "s_lapenshard_open_quest_message";

    /// <summary>The verdict: <see cref="Open"/>, or a refusal with its notice (null key: refused without a notice).</summary>
    public readonly record struct Verdict(bool Open, string NoticeKey, int QuestId);

    /// <summary>The quests list is the constant's values; <paramref name="isRewarded"/> is CQuestManagerCommon::IsQuestRewarded.</summary>
    public static Verdict Check(IReadOnlyList<int> quests, Func<int, bool> isRewarded, int jobGroup, bool debugMode)
    {
        // The GMS2 constant holds the one quest and no newbie one (no client binary of it to cite): that quest gates both groups.
        if (quests is { Count: 1 }) quests = new[] { quests[0], quests[0] };
        if (quests == null || quests.Count != 2) return new Verdict(false, null, 0);
        if (debugMode) return new Verdict(true, null, 0);
        foreach (int id in quests)
            if (isRewarded(id)) return new Verdict(true, null, 0);
        return jobGroup == 1 ? new Verdict(false, NewbieNoticeKey, quests[1]) : new Verdict(false, NoticeKey, quests[0]);
    }
}
