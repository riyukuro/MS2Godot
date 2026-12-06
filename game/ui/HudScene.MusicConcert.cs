using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// UIMusicConcertDialog (0x4f36, <see cref="MusicConcertDialogController"/>): open while the own pc is in the concert field
/// (<see cref="MusicConcertDialogController.OpensInField"/>: the scene open list, uiservice.cpp:770-772); the music concert property
/// (FieldPropertyMusicConcertCli kind 2: apply @0x140b27690 SetMusicConcert(owner, start), unapply @0x140b276d0 SetMusicConcert(0, 0)) only
/// feeds its countdown and owner label. STILL-OPEN: the camera switch of button 2 and the local emotion state (FUN_14166ed70).
/// </summary>
public partial class HudScene
{
    MusicConcertDialogController concertDialog;
    MovieDialog concertMovie;

    bool ConcertOpen => concertDialog != null && !concertDialog.IsClosed;

    void OpenConcertDialog(Ms2Godot.Net.LiveSession live)
    {
        if (ConcertOpen) return;
        CloseConcert();
        var c = new MusicConcertDialogController
        {
            Send = live.SendInstrument,
            Notice = key => SystemNoticeText(hudModel.Tables.Common(key) ?? ""),
            Concert = () => live.FieldProperties.MusicConcert,
            ServerTick = () => live.ServerTick,
            ClientTick = () => live.ClientTick,
            LocalCharacterId = () => live.CharacterId,
        };
        c.Unloaded += () => { concertMovie?.Host.Unload(); concertMovie?.QueueFree(); concertMovie = null; };
        concertDialog = c;
        concertMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        uiRoot.AddChild(concertMovie);
    }

    void CloseConcert()
    {
        if (ConcertOpen) concertDialog.Close();
        if (concertMovie != null) { concertMovie.Host.Unload(); concertMovie.QueueFree(); concertMovie = null; }
    }

    /// <summary>Per frame: the dialog follows the concert field (opened with the field, closed when the field changes), and its countdown
    /// text updates (FUN_140e6a290).</summary>
    void MusicConcertTick()
    {
        if (Ms2Godot.Net.LiveSession.Instance is not { } live) return;
        bool on = MusicConcertDialogController.OpensInField(live.CurrentMapId, hudModel.IsFeatureEnabled(0x60));
        if (on && !ConcertOpen) OpenConcertDialog(live);
        else if (!on && ConcertOpen) concertDialog.Close();
        if (ConcertOpen) concertDialog.Update();
    }
}
