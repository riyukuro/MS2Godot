using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// The local player's party spectate (<see cref="PartyObserving"/>, MyPC::StartObserving / StopObserving) and its dialog
/// UIObserveDialog (0x4e8a, <see cref="ObserveDialogController"/>).
/// </summary>
public partial class HudScene
{
    readonly PartyObserving observing = new();
    ObserveDialogController observeDialog;
    MovieDialog observeMovie;

    /// <summary>UIPartyDialog onCameraClick (uipartydialog.cpp:651-662): the member's pc by character id (FUN_141bd1530) and the
    /// local player; StartObserving when both are there.</summary>
    void ObserveMember(long characterId)
    {
        var live = Ms2Godot.Net.LiveSession.Instance;
        if (live == null || player == null) return;
        if (live.PcOfCharacter(characterId) is not { } target) return;
        WireObserving();
        observing.Start(target);
    }

    void WireObserving()
    {
        observing.Party = partyBook;
        observing.OpenDialog ??= OpenObserveDialog;
        observing.CloseDialog ??= CloseObserveDialog;
    }

    /// <summary>OpenDialog(0x4e8a): opens only a closed dialog; the movie loads and OnLoadComplete fills it from the kept fields.</summary>
    void OpenObserveDialog()
    {
        if (observeMovie != null && observeDialog?.IsClosed == false) return;
        if (observeMovie != null)
        {
            observeMovie.Host.Unload();
            observeMovie.QueueFree();
            observeMovie = null;
        }
        var c = observeDialog = new ObserveDialogController { State = observing.Dialog, StopObserving = observing.Stop };
        var m = observeMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        c.Unloaded += () =>
        {
            m.Host.Unload();
            m.QueueFree();
            if (observeMovie == m) observeMovie = null;
        };
        uiRoot.AddChild(m);
    }

    /// <summary>CloseDialog(0x4e8a).</summary>
    void CloseObserveDialog()
    {
        if (observeMovie != null && observeDialog?.IsClosed == false) observeDialog.Close();
    }
}
