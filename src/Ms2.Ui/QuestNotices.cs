using Ms2.Net.Packets;
using Ms2.Quest;

namespace Ms2.Ui;

/// <summary>
/// The texts and sounds the client's quest objects show when the server's quest packet (CQuestManager::OnQuest, @0x1416cbd90)
/// changes a quest: CQuest::DecodeStart / DecodeProgress / Complete / ShowExpired (questmanager_1.cpp:389-430) and their
/// overrides in the story quest (CStoryQuest, stringtable.cpp:174-245) and the mission classes
/// (unnamed/unit_140d72a60_questmissionclasses.cpp), and CQuestManager::ShowQuestErrorMessage (@0x1416cde50). The HUD gives the
/// banner, the main player info's message feed, the sounds, the chat lines and the notices through the members; the logic here
/// has no scene in it.
/// <list type="bullet">
/// <item>mode 2 (accept): the accept sound; the story quest's chapter book and redirect notice are STILL-OPEN.</item>
/// <item>mode 3 (progress): each changed counted condition's line in the message feed, then the progress sound (the complete
/// sound once every condition is met).</item>
/// <item>mode 4 (complete): the story quest's UIMassiveEvent banner of its notify effect, then the reward sound.</item>
/// <item>mode 6 (give up): nothing is shown (OnQuest :1058).</item>
/// <item>mode 7 (expired): the expired notice.</item>
/// <item>mode 0 (error): the message box or notice of the error code.</item>
/// </list>
/// STILL-OPEN: ShowRewards (CQuest::ShowRewards @0x1416c7310, the exp, meso and item toasts and the event bonus line), the
/// chapter book's prologue and epilogue pages, the story quest's redirect notices, the daily mission's mission point line, the
/// stamp event's toast, the wedding mission's exp toast, and the talk window's mode 0 reset after an error.
/// </summary>
public sealed class QuestNotices
{
    /// <summary>CreateQuestByType's classes by quest type (questmanager_2.cpp:803-831): the story quest's types.</summary>
    public static bool IsStoryQuest(int type) => type is 0 or 1 or 2 or 6 or 8 or 9;

    /// <summary>The banner's duration, in milliseconds (CStoryQuest::Complete passes 3000).</summary>
    public const int BannerDuration = 3000;
    /// <summary>The system sounds' keys (questmanager_1.cpp:30-33).</summary>
    public const string AcceptSound = "quest_accept", CompleteSound = "quest_complete", ProgressSound = "quest_progress", RewardSound = "quest_reward";
    /// <summary>The message feed's categories (CQuest::ShowProgress).</summary>
    public const string QuestCategory = "quest", GuideCategory = "guide", WeddingCategory = "wedding";
    /// <summary>The chat line kind of FUN_1412751b0(text, 0x14).</summary>
    public const int SystemLine = 0x14;

    readonly QuestTable table;
    readonly QuestBook book;
    readonly Func<IQuestState> state;

    public QuestNotices(QuestTable table, QuestBook book, Func<IQuestState> state)
    {
        this.table = table;
        this.book = book;
        this.state = state;
    }

    /// <summary>FindMassiveEvent(0x4e4c)->FUN_1419f6a70(subType, text, duration) (@0x1419f6a70): the panel without sounds.</summary>
    public Action<int, string, int> Banner = (_, _, _) => { };
    /// <summary>PlaySystemSound(key, "").</summary>
    public Action<string> Sound = _ => { };
    /// <summary>FindMainPlayerInfo(0x4e5f)->AppendMessage(text, category) (@0x1419f0ef0).</summary>
    public Action<string, string> AppendMessage = (_, _) => { };
    /// <summary>FindMainPlayerInfo(0x4e5f) is not null.</summary>
    public Func<bool> HasPlayerInfo = () => true;
    /// <summary>FUN_1412751b0(text, kind): a line of the chat log.</summary>
    public Action<string, int> Line = (_, _) => { };
    /// <summary>ShowSystemNotice(text, kind, 1).</summary>
    public Action<string, int> Notice = (_, _) => { };
    /// <summary>ShowMessageBox(text, 0, 0, ""): a message box.</summary>
    public Action<string> MessageBox = _ => { };
    /// <summary>GetStringCommon(id): the common string table by id.</summary>
    public Func<int, string> CommonById = _ => "";
    /// <summary>The name of the alliance quest ticket item (item tag 0xd1, CStringTable::FUN_141811980(1, id)), null when unknown.</summary>
    public Func<string> TicketItemName = () => null;

    string Common(string key) => table.Common(key) ?? "";

    /// <summary>The quest's data, null for a quest the table does not have (CreateQuestByType makes no object for it).</summary>
    QuestData Data(int id) => table.Quest(id);

    /// <summary>CQuest::IsComplete (@0x1416c63b0): in progress with every count at its goal.</summary>
    public bool IsComplete(int id)
    {
        var rec = book.Get(id);
        var d = Data(id);
        if (rec == null || d == null || rec.State != 1) return false;
        for (int i = 0; i < d.Conditions.Count; i++)
        {
            long have = i < rec.Progress.Length ? rec.Progress[i] : 0;
            if (have < d.Conditions[i].Goal) return false;
        }
        return true;
    }

    /// <summary>IsConditionTypeCounted (@0x14029f3b0): types 3, 4, 0x49 and 0xad keep no count.</summary>
    public static bool IsConditionTypeCounted(int type) => type is not (3 or 4 or 0x49 or 0xad);

    /// <summary>The quest types whose classes make no system sounds: CDailyMission and CEventMission.</summary>
    static bool Silent(int type) => type is 3 or 5;

    // ---- mode 2 ------------------------------------------------------------------------------------------------------

    /// <summary>CQuest::DecodeStart's PlayAcceptSound (@0x1416c7130): the quest's own accept sound, else quest_accept.</summary>
    public void Started(int id)
    {
        if (Data(id) is not { } d || Silent(d.Type)) return;
        Sound(d.AcceptSoundKey.Length != 0 ? d.AcceptSoundKey : AcceptSound);
    }

    // ---- mode 3 ------------------------------------------------------------------------------------------------------

    /// <summary>
    /// CQuest::DecodeProgress (@0x1416c7a60): ShowProgress for each counted condition whose count changed, then
    /// PlayProgressSound (@0x1416c71d0). <paramref name="before"/> is what the quest held before the packet.
    /// </summary>
    public void ProgressDecoded(int id, long[] before)
    {
        if (Data(id) is not { } d || book.Get(id) is not { } rec) return;
        int count = Math.Min(rec.Progress.Length, d.Conditions.Count);
        for (int i = 0; i < count; i++)
        {
            if (!IsConditionTypeCounted(d.Conditions[i].Type)) continue;
            long was = i < before.Length ? before[i] : 0;
            if (rec.Progress[i] != was) ShowProgress(d, i);
        }
        if (!Silent(d.Type)) Sound(IsComplete(id) ? CompleteSound : ProgressSound);
    }

    /// <summary>
    /// CQuest::ShowProgress (@0x1416c6ec0) and its overrides: the condition's text (the mission summary for a guide or wedding
    /// quest), its tags stripped, the first line to the main player info's message feed. CDailyMission adds a chat line once the
    /// quest is complete; CEventMission shows only the level package notice.
    /// </summary>
    void ShowProgress(QuestData d, int index)
    {
        if (d.Type == 5)
        {
            if (d.EventMission == 1 && IsComplete(d.Id)) Notice(Common("s_event_mission_levelpackage_complete"), 3);
            return;
        }
        if (index >= d.Conditions.Count) return;
        string category = d.Type switch { 3 => GuideCategory, 10 => WeddingCategory, _ => QuestCategory };
        string text = d.Type is 3 or 10 ? table.QuestSummary(d.Id, index, state()) : table.ConditionText(d.Id, index, state());
        text = Ms2.Formats.World.ReservedWords.StripTags(text);
        if (HasPlayerInfo() && FirstLine(text) is { } first) AppendMessage(first, category);
        if (d.Type == 3 && IsComplete(d.Id))
        {
            string key = d.GuideType switch
            {
                1 or 2 => "s_recommend_contents_reward_notify_levelup",
                3 or 4 or 5 => "s_recommend_contents_reward_notify_dailymission",
                _ => "",
            };
            if (key.Length != 0 && Common(key) is { Length: > 0 } line) Line(line, SystemLine);
        }
    }

    /// <summary>FUN_14025a680(text, lines, "\n"): the tokens between line feeds; the first one, null when there is none.</summary>
    static string FirstLine(string text) =>
        (text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries) is { Length: > 0 } lines ? lines[0] : null;

    // ---- mode 4 ------------------------------------------------------------------------------------------------------

    /// <summary>
    /// CStoryQuest::Complete (@0x14180f2c0): the banner of the quest's notify effect with s_quest_complete_ui_effect and the
    /// chapter's name, for 3000 ms and without a sound, when the quest has an effect; then CQuest::Complete's PlayRewardSound
    /// (@0x1416c7270): the quest's own reward sound, else quest_reward.
    /// </summary>
    public void Rewarded(int id)
    {
        if (Data(id) is not { } d) return;
        if (IsStoryQuest(d.Type) && d.CompleteUiEffect != -1) Banner(d.CompleteUiEffect, BannerText(d), BannerDuration);
        if (!Silent(d.Type)) Sound(d.CompleteSoundKey.Length != 0 ? d.CompleteSoundKey : RewardSound);
    }

    /// <summary>The banner text: s_quest_complete_ui_effect with GetChapterName(chapterID).</summary>
    public string BannerText(QuestData d) =>
        ClientFormat.Format(Common("s_quest_complete_ui_effect"), table.ChapterText(d.Chapter)?.Name ?? "");

    // ---- mode 7 ------------------------------------------------------------------------------------------------------

    /// <summary>
    /// CQuest::ShowExpired (@0x1416c7c40): ShowSystemNotice(s_quest_expired_auto_giveup with the quest's name, 1, 1). The event
    /// and mentoring missions show none, and the level boost daily mission (guide type 2) none.
    /// </summary>
    public void Expired(int id)
    {
        if (Data(id) is not { } d || d.Type is 5 or 7 || (d.Type == 3 && d.GuideType == 2)) return;
        Notice(ClientFormat.Format(Common("s_quest_expired_auto_giveup"), table.QuestName(id)), 1);
    }

    // ---- mode 0 ------------------------------------------------------------------------------------------------------

    /// <summary>
    /// CQuestManager::ShowQuestErrorMessage (@0x1416cde50): codes 1 to 4 are the message boxes of common strings 0x5ee, 0x5ef,
    /// 0x5f0 and 0x5f2; 5 the message box s_quest_error_fail_complete_by_dead; 7 the notice
    /// s_alliance_quest_completion_ticket_error with the ticket item's name. Any other code shows nothing. Returns whether
    /// anything was shown.
    /// </summary>
    public bool Error(int code)
    {
        switch (code)
        {
            case 1: MessageBox(CommonById(0x5ee)); return true;
            case 2: MessageBox(CommonById(0x5ef)); return true;
            case 3: MessageBox(CommonById(0x5f0)); return true;
            case 4: MessageBox(CommonById(0x5f2)); return true;
            case 5: MessageBox(Common("s_quest_error_fail_complete_by_dead")); return true;
            case 7:
                Notice(ClientFormat.Format(Common("s_alliance_quest_completion_ticket_error"), TicketItemName() ?? ""), 1);
                return true;
            default: return false;
        }
    }
}
