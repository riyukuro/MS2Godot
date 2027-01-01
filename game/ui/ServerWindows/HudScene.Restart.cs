using Godot;
using Ms2.Ui.Launch;
using Ms2.Ui.ServerWindows;

namespace Ms2Godot.Ui;

/// <summary>Ours: an announced restart of the server in the field's display (docs/planned-restarts.md): its line that counts down, and its words in the chat.</summary>
public partial class HudScene
{
    static RestartCount offlineRestart;
    /// <summary>The announced restart; without a session one of our own, which the offline shots fill.</summary>
    static RestartCount RestartNow => Net.LiveSession.Instance?.Restart ?? offlineRestart;

    void EnterRestart()
    {
        if (RestartNow is not { } count) return;
        count.Say = SayRestart;
        count.SayHeld();
    }

    /// <summary>No chat until the next field: what comes now is said there.</summary>
    static void LeaveRestart()
    {
        if (RestartNow is { } count) count.Say = null;
    }

    static void SayRestart(RestartSay what)
    {
        if (RestartNow is { } count) ChatLog.ShowSystemNotice?.Invoke(RestartWords.Of(what, count, UiAssets.OwnText, RestartWords.TimeOfDay), 1, true);
    }

    void TickRestartNotice()
    {
        if (!TickLine(restartLine, RestartNow is { Shown: true }) || restartLine.Stands) return;
        LoadLine(restartLine, new RestartNoticeController { Count = RestartNow, Words = UiAssets.OwnText, Above = () => TickerShown ? 1 : 0 });
    }

    void RestartNoticeShot()
    {
        offlineRestart ??= new();
        offlineRestart.Say = SayRestart;
        offlineRestart.Take(new Ms2.Net.Packets.RestartPlanned(new byte[16], 598_000, 600, 20, "New maps and a fix for the harbour"));
    }
}
