using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// CSceneStateGame::OnDarkStream (@0x141734ca0, scenestategame.cpp:8120) and UIDarkStreamResultDialog (0x4ee5,
/// <see cref="DarkStreamResultDialogController"/>): mode 0 opens the score dialog 0x4ee4 with score 0, mode 1 sets its score (nothing
/// without the dialog), mode 2 closes 0x4ee4, opens 0x4ee5, SetMode(0) and reads the result. The score dialog is the one of the field
/// game score board (<see cref="OnShadowExpedition"/>'s FindScoreDialog). The result window stays until it is closed (its movie's OnOut, or
/// Esc closing every closable dialog); that close sends RequestMoveField mode 1 (vfunc_67). A field move does not close it here.
/// </summary>
public partial class HudScene
{
    DarkStreamResultDialogController darkStreamResult;
    MovieDialog darkStreamResultMovie;

    bool DarkStreamResultOpen => darkStreamResult != null && !darkStreamResult.IsClosed;

    void OnDarkStream(DarkStreamPacket packet)
    {
        switch (packet.Mode)
        {
            case DarkStreamPacket.Open:
            {
                if (!ScoreDialogOpen)
                {
                    scoreDialog = new DarkStreamScoreDialogController();
                    OpenScoreBoardDialog(scoreDialog);
                }
                if (ScoreDialogOpen) scoreDialog.SetCur(0);
                break;
            }
            case DarkStreamPacket.SetScore:
                if (ScoreDialogOpen) scoreDialog.SetCur(packet.Score);
                break;
            case DarkStreamPacket.ShowResult:
                ShowStreamResult(packet.Result, false);   // mode 2 (scenestategame.cpp:8136-8145) asks for no local player
                break;
        }
    }

    /// <summary>The result of a dark stream (SetMode(false), OnDarkStream mode 2) or an arcade game (SetMode(true), OnPlayArcade
    /// mode 2, scenestategame.cpp:8257-8266): the score dialog 0x4ee4 closes, the result dialog 0x4ee5 opens and reads it.</summary>
    void ShowStreamResult(DarkStreamResult result, bool arcade)
    {
        if (ScoreDialogOpen) scoreDialog.Close();
        if (!DarkStreamResultOpen) OpenDarkStreamResult();
        if (!DarkStreamResultOpen) return;
        darkStreamResult.SetMode(arcade);
        darkStreamResult.ReadResult(result);
        GD.Print($"{(arcade ? "arcade" : "dark stream")} result: {result.Value0},{result.Value1},{result.Value2},{result.Value3},{result.Value4} items {darkStreamResult.Items.Count}/{result.Items.Count} pending={darkStreamResult.Pending} load={darkStreamResultMovie?.Loaded}");
    }

    void OpenDarkStreamResult()
    {
        var c = new DarkStreamResultDialogController { FeatureEnabled = hudModel.IsFeatureEnabled };
        c.Send = p => { if (Ms2Godot.Net.LiveSession.Instance is { } s) s.SendDarkStream(p); else GD.Print($"dark stream: offline, not sent: {p}"); };
        c.RankingRequested += category => OpenGameRanking(category);   // OnViewRanking: SelectCategory(3, 0), OpenDialog(0x4f24)
        c.RankPageRequested += WebBrowser.Navigate;
        menuModel ??= NewModel();
        var m = new MovieDialog(assets, c, menuModel, ScreenMode.PixelSize(GetWindow()));
        c.Unloaded += () =>
        {
            m.Host.Unload();
            m.QueueFree();
            if (darkStreamResultMovie == m) { darkStreamResultMovie = null; darkStreamResult = null; }
        };
        darkStreamResult = c;
        darkStreamResultMovie = m;
        uiRoot.AddChild(m);
    }

    /// <summary>Scripted runs: the state of the result window, for the log.</summary>
    public string DarkStreamResultText() => !DarkStreamResultOpen ? "closed"
        : $"open {darkStreamResult.Result.Value0},{darkStreamResult.Result.Value1},{darkStreamResult.Result.Value2},{darkStreamResult.Result.Value3},{darkStreamResult.Result.Value4} items {darkStreamResult.Items.Count} load={darkStreamResultMovie?.Loaded}";
}
