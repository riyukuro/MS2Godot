using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>The quest postbox drawn by the engine in place of its movie, and when the movie is shown instead: with the option "Original
/// windows", or when the player's UI packs lack a part.</summary>
public partial class HudScene
{
    readonly MailPictures questPostArt = new(Native.QuestPostCanvas.Movie, Native.QuestPostCanvas.Ask);

    void PrepareQuestPostArt() => questPostArt.Prepare(assets);

    MovieDialog NewQuestPostView(QuestPostBoxDialogController c)
    {
        c.Native = null;
        var art = questPostArt.Finish(assets);
        var native = art == null ? null : new QuestPostHost(c);
        if (native != null) native.Window.Fingers = PhoneHelps;
        var m = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()), native: native);
        if (m.View != null && native != null)
            m.View.ShowNative(new Native.QuestPostCanvas(native, assets, art, m.View.ResolveImage, what =>
            {
                questPostArt.Refuse(what);
                if (questPostBoxMovie == m && IsInsideTree()) ReplaceQuestPost();
            }));
        return m;
    }

    void ReplaceQuestPost() => questPostBoxMovie = questPostBoxMovie.ReplacedBy(() => NewQuestPostView(questPostBox));

    /// <summary>The open window in the form that is chosen now.</summary>
    void ShowQuestPostWindow()
    {
        if (QuestPostBoxOpen && questPostArt.Finish(assets) != null != (questPostBox.Native != null)) ReplaceQuestPost();
    }
}
