using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// CSceneStateGame::OnDarkStream (@0x141734ca0, scenestategame.cpp:8120) and UIDarkStreamResultDialog (0x4ee5,
/// <see cref="DarkStreamResultDialogController"/>): mode 0 opens the score dialog 0x4ee4 with score 0, mode 1 sets its score (nothing
/// without the dialog), mode 2 closes 0x4ee4, opens 0x4ee5, SetMode(0) and reads the result. The score dialog is the one of the field
/// game score board (<see cref="OnShadowExpedition"/>'s FindScoreDialog); the result window closes with the other closable dialogs at the
/// scene leave, which sends its RequestMoveField like any close (vfunc_67).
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
            {
                if (ScoreDialogOpen) scoreDialog.Close();
                if (!hudModel.HasLocalPlayer) return;
                if (!DarkStreamResultOpen) OpenDarkStreamResult();
                if (!DarkStreamResultOpen) return;
                darkStreamResult.SetMode(false);
                darkStreamResult.ReadResult(packet.Result);
                GD.Print($"dark stream result: {packet.Result.Value0},{packet.Result.Value1},{packet.Result.Value2},{packet.Result.Value3},{packet.Result.Value4} items {darkStreamResult.Items.Count}/{packet.Result.Items.Count} pending={darkStreamResult.Pending} load={darkStreamResultMovie?.Loaded}");
                break;
            }
        }
    }

    void OpenDarkStreamResult()
    {
        var c = new DarkStreamResultDialogController { FeatureEnabled = hudModel.IsFeatureEnabled };
        c.Send = p => { if (Ms2Godot.Net.LiveSession.Instance is { } s) s.SendDarkStream(p); else GD.Print($"dark stream: offline, not sent: {p}"); };
        c.RankingRequested += category => GD.Print($"dark stream: the ranking dialog (0x4f24, category {category}) is not in this HUD");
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
