using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>The own drawing of the control presets' window (<see cref="Native.KeySettingSelectCanvas"/>), and when the movie's opens instead.</summary>
public partial class HudScene
{
    readonly MailPictures keySettingSelectArt = new(Native.KeySettingSelectCanvas.Movie, Native.KeySettingSelectCanvas.Ask);

    void PrepareKeySettingSelectArt() => keySettingSelectArt.Prepare(assets);

    MovieDialog NewKeySettingSelectView(KeySettingSelectController c)
    {
        c.Native = null;
        var art = keySettingSelectArt.Finish(assets);
        var native = art == null ? null : new KeySettingSelectWindowHost(c);
        var m = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()), native: native);
        if (m.View != null && native != null)
            m.View.ShowNative(new Native.KeySettingSelectCanvas(native, assets, art, m.View.ResolveImage, what =>
            {
                keySettingSelectArt.Refuse(what);
                if (keySettingSelectMovie == m && IsInsideTree()) ReplaceKeySettingSelect();
            }));
        return m;
    }

    /// <summary>The open window in the form that is chosen now.</summary>
    void ShowKeySettingSelect()
    {
        if (KeySettingSelectOpen && (keySettingSelectArt.Finish(assets) != null) != (keySettingSelect.Native != null)) ReplaceKeySettingSelect();
    }

    void ReplaceKeySettingSelect() => keySettingSelectMovie = keySettingSelectMovie.ReplacedBy(() => NewKeySettingSelectView(keySettingSelect));
}
