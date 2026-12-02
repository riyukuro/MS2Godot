using Ms2.Net.Packets;
using Ms2.Ui.Guide;
using Ms2.Ui.Hud;

namespace Ms2.Ui;

/// <summary>
/// What CQuestManager::UpdateQuestProgress (@0x1416cef90, questmanager_2.cpp:1418-1425) shows after a recount with silent 0
/// raised a condition's count (<see cref="QuestBook.ProgressRecounted"/>), in the client's order: quest-&gt;ShowProgress(i)
/// (<see cref="QuestNotices.Recounted"/>), the progress or complete sound (<see cref="QuestSounds.Recounted"/>), then the guide
/// trigger 0x1d with the quest id and the new count (<see cref="GuideQuests.OnRecount"/>).
/// </summary>
public static class QuestRecountShow
{
    /// <summary>Watches the book's recount rises; returns the call that stops watching. A null part is skipped.</summary>
    public static Action Watch(QuestBook book, QuestNotices notices, QuestSounds sounds, Func<GuideManager> guide)
    {
        Action<int, int> rise = (id, index) =>
        {
            notices?.Recounted(id, index);
            sounds?.Recounted(id);
            GuideQuests.OnRecount(guide?.Invoke(), book, id, index);
        };
        book.ProgressRecounted += rise;
        return () => book.ProgressRecounted -= rise;
    }
}
