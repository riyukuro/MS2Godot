using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// The quest packet's texts and sounds (<see cref="QuestNotices"/>): the story quest's completion banner on the massive event
/// pane, the progress lines of the main player info, the quest sounds, the expired notice and the error boxes.
/// </summary>
public partial class HudScene
{
    QuestNotices questNotices;

    /// <summary>The quest packet's notices for this HUD; null when the client's quest data does not load.</summary>
    QuestNotices QuestNoticesFor(Ms2Godot.Net.LiveSession session)
    {
        var book = session.Quests;
        Ms2.Quest.QuestTable table;
        try { table = World.NpcTalk.ClientQuests(assets.Packs); }
        catch (Exception) { return null; }
        if (table == null) return null;
        bool live = Ms2Godot.Net.LiveSession.LiveCheck;
        Ms2Godot.Net.LiveQuestState countState = null;     // the count suffix of a progress line reads the character's records
        var n = new QuestNotices(table, book, () => countState ??= new Ms2Godot.Net.LiveQuestState(book, table, session.GameSession,
            session.CharacterId, hudModel.Player.Level, session.FieldId, _ => null)
        {
            LevelSource = () => session.Me.User?.Level ?? hudModel.Player.Level,
            JobSource = () => session.Me.User?.JobCode,
        })
        {
            Banner = (type, text, ms) =>
            {
                MassiveEventPane();
                massiveEvent?.SetPanel(type, text, ms);
                if (live) GD.Print($"live: quest banner {type} {ms} {text}");
            },
            Sound = key =>
            {
                if (FieldAudio.Instance?.PlayUi(key) != true) NotApplied.Print($"quest: system sound {key} is not played");
                if (live) GD.Print($"live: quest sound {key}");
            },
            AppendMessage = (text, category) =>
            {
                playerInfo?.AppendMessage(text, category);
                if (live) GD.Print($"live: quest progress {category} {text}");
            },
            HasPlayerInfo = () => playerInfo != null,
            Line = (text, kind) => ChatLog.AddSystemLine(text, kind),
            Notice = (text, kind) =>
            {
                SystemNoticeText(text);
                if (live) GD.Print($"live: quest notice {kind} {text}");
            },
            MessageBox = text =>
            {
                MessageBoxQueue.ShowMessageBox(text, 0, null, "");
                if (live) GD.Print($"live: quest message box {text}");
            },
            CommonById = id => hudModel.Tables.Common(id),
        };
        return n;
    }
}
