using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>The own drawing of the key guide (<see cref="Native.KeyboardGuideCanvas"/>), and when the movie's window opens instead.</summary>
public partial class HudScene
{
    /// <summary>Of the sheets shown so far; each device has its own.</summary>
    readonly Dictionary<string, MailPictures> keyboardGuideArts = [];

    MailPictures KeyboardGuideArt(string sheet)
    {
        if (!keyboardGuideArts.TryGetValue(sheet, out var art))
            keyboardGuideArts[sheet] = art = new(Native.KeyboardGuideCanvas.Movie, Native.KeyboardGuideCanvas.AskOf(sheet));
        return art;
    }

    /// <summary>The sheet of the device in use; another one is read when it is opened first.</summary>
    void PrepareKeyboardGuideArt() => KeyboardGuideArt(KeySheet.Of(GameOptionHost.InputDeviceName(assets?.Packs))).Prepare(assets);

    MovieDialog NewKeyboardGuideView(KeyboardGuideDialogController c)
    {
        c.Native = null;
        string sheet = KeySheet.Of(c.DeviceName());
        var pictures = KeyboardGuideArt(sheet);
        var art = pictures.Finish(assets);
        var native = art == null ? null : new KeyboardGuideWindowHost(c, sheet);
        var m = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()), native: native);
        if (m.View != null && native != null)
            m.View.ShowNative(new Native.KeyboardGuideCanvas(native, assets, art, m.View.ResolveImage, what =>
            {
                pictures.Refuse(what);
                if (keyboardGuideMovie == m && IsInsideTree()) ReplaceKeyboardGuide();
            }, sheet));
        return m;
    }

    /// <summary>The open window in the form that is chosen now.</summary>
    void ShowKeyboardGuide()
    {
        if (KeyboardGuideOpen && (KeyboardGuideArt(KeySheet.Of(keyboardGuide.DeviceName())).Finish(assets) != null) != (keyboardGuide.Native != null)) ReplaceKeyboardGuide();
    }

    void ReplaceKeyboardGuide() => keyboardGuideMovie = keyboardGuideMovie.ReplacedBy(() => NewKeyboardGuideView(keyboardGuide));
}
