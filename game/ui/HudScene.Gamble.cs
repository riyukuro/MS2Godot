using Godot;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// UIGambleDialog (0x4e98) on the HUD: the talk actions OpenGambleDialog (queued), StartGambleDialog (Gamble 0) and CloseGambleDialog
/// (uitalkcinematic.cpp:1142-1154), the Gamble answer that fills it from the talk's reward list.
/// </summary>
public partial class HudScene
{
    GambleDialogController gamble;
    MovieDialog gambleMovie;
    Action unwatchGamble;

    bool GambleOpen => gamble != null && !gamble.IsClosed;
    public bool GambleOpenScripted => GambleOpen;

    void OpenGambleDialog()
    {
        if (GambleOpen || Ms2Godot.Net.LiveSession.Instance is not { } live) return;
        var c = new GambleDialogController
        {
            LowerCutGlobalY = () => Ms2Godot.World.NpcTalk.Current?.LowerCutGlobalY ?? -1,
            RewardItems = () => (IReadOnlyList<Ms2.Ui.Items.Item>)(Ms2Godot.World.NpcTalk.Current?.TalkRewardData?.Items ?? new List<Ms2.Ui.Items.Item>()),
            ClearReward = () => Ms2Godot.World.NpcTalk.Current?.TalkRewardData?.Clear(),
            SendTalkNext = () => live.SendTalk(new NpcTalkNextRequest(0)),     // SendNpcTalkMode2(0)
        };
        ShowGamble(c);
        Action<GambleMessage> answer = m => gamble?.OnGamble(m.Result);
        live.GambleReceived += answer;
        unwatchGamble = () => live.GambleReceived -= answer;
        if (Ms2Godot.World.NpcTalk.Current is { } talk) talk.GambleDialogOpen = () => GambleOpen;
        GD.Print($"gamble: load={gambleMovie.Loaded}");
    }

    void ShowGamble(GambleDialogController c)
    {
        CloseGambleMovie();
        c.Unloaded += CloseGambleMovie;
        gamble = c;
        uiRoot.AddChild(gambleMovie = NewGambleView());
    }

    /// <summary>StartGambleDialog: Gamble mode 0 (uitalkcinematic.cpp:1146).</summary>
    void StartGamble() => Ms2Godot.Net.LiveSession.Instance?.SendTalk(new GambleRequest(0));

    /// <summary>CloseGambleDialog: CloseDialog(0x4e98) (:1152).</summary>
    void CloseGambleDialog() { if (GambleOpen) gamble.Close(); }

    void CloseGambleMovie()
    {
        unwatchGamble?.Invoke();
        unwatchGamble = null;
        if (gambleMovie == null) return;
        var m = gambleMovie;
        gambleMovie = null;
        gamble = null;
        m.Host.Unload();
        m.QueueFree();
    }

    public string GambleText() => !GambleOpen
        ? "closed"
        : $"open load={gambleMovie?.Loaded} binds={gamble.Binds.Count} opened={gamble.Opened} answers={gamble.ResultAnswers}";
}
