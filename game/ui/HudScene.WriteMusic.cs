using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Ui;

/// <summary>
/// UIWriteMusicDialog (0x4eed, <see cref="WriteMusicDialogController"/>): the score editor. A score item's use (invenslot.cpp:800-850) opens it
/// for a blank score (BeginWriteWithItem) or asks the server for the text of a written one (ViewScore); the manager's ScoreMade, ComposeResult
/// and ScoreTextShown answers reach <see cref="WriteMusicSession"/>.
/// STILL-OPEN: the account content shutdown flag (content 5) and the blocked action 0x10 checks of the use.
/// </summary>
public partial class HudScene
{
    WriteMusicSession writeMusic;
    WriteMusicDialogController writeMusicDialog;
    MovieDialog writeMusicMovie;

    bool WriteMusicOpen => writeMusicDialog != null && !writeMusicDialog.IsClosed;

    WriteMusicSession EnsureWriteMusic(Ms2Godot.Net.LiveSession live)
    {
        if (writeMusic != null) return writeMusic;
        var mgr = EnsureInstrumentManager(live);
        var tables = hudModel.Tables;
        writeMusic = new WriteMusicSession
        {
            LocalName = () => hudModel.HasLocalPlayer ? hudModel.Player.Name : "",
            Notice = text => SystemNoticeText(text),
            Common = key => tables.Common(key) ?? "",
            CommonById = id => tables.Common(id) ?? "",
            ItemName = it => tables.ItemName(it.Data.Id) ?? "",
            TextColor = tables.Items.TextColor,
        };
        writeMusic.Attach(mgr);
        writeMusic.OpenDialog = () => OpenWriteMusicDialog(live, mgr);
        return writeMusic;
    }

    /// <summary>The score item's use: the checks of invenslot.cpp:800-850, then the dialog or the viewer.</summary>
    void OpenMusicScoreItem(Item item)
    {
        if (Ms2Godot.Net.LiveSession.Instance is not { } live) { GD.Print("write music: needs the live session"); return; }
        var mgr = EnsureInstrumentManager(live);
        var session = EnsureWriteMusic(live);
        if (!mgr.FeatureEnabled(10)) return;
        if (InstrumentOpen) { mgr.Notice("s_play_instrument_cant_while_play_instrument"); return; }
        if (mgr.HasOtherFlags(1)) { mgr.Notice("s_play_instrument_cant_while_pre_listening"); return; }
        if (item.Record is not { HasMusic: true } r) return;
        if (string.IsNullOrEmpty(r.MusicWriter))
        {
            // invenslot.cpp:836-839: OpenDialog(0x4eed) then BeginWriteWithItem, the movie loading after both; a refused begin (a score
            // being viewed) still opens the dialog. The load here is synchronous, so the item is set first.
            session.BeginWriteWithItem(item);
            if (!WriteMusicOpen) session.OpenDialog();
        }
        else session.ViewScore(item);
    }

    void OpenWriteMusicDialog(Ms2Godot.Net.LiveSession live, InstrumentManager mgr)
    {
        if (WriteMusicOpen) return;
        CloseWriteMusic();
        var c = new WriteMusicDialogController { Session = writeMusic, Table = hudModel.Tables.Instruments };
        c.Unloaded += () => { writeMusicMovie?.Host.Unload(); writeMusicMovie?.QueueFree(); writeMusicMovie = null; };
        writeMusicDialog = c;
        writeMusicMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        uiRoot.AddChild(writeMusicMovie);
    }

    void CloseWriteMusic()
    {
        if (WriteMusicOpen) writeMusicDialog.Close();
        if (writeMusicMovie != null) { writeMusicMovie.Host.Unload(); writeMusicMovie.QueueFree(); writeMusicMovie = null; }
    }

    /// <summary>UIWriteMusicDialog::vfunc_72, per frame while the dialog lives.</summary>
    void WriteMusicTick()
    {
        if (WriteMusicOpen) writeMusicDialog.Update();
    }

    internal bool WriteMusicIsOpen => WriteMusicOpen;
}
