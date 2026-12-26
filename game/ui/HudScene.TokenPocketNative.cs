using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>The own drawing of the token pocket (<see cref="Native.TokenPocketCanvas"/>, on a touch screen
/// <see cref="Native.PhoneTokenPocketCanvas"/>), and when the movie's window opens instead.</summary>
public partial class HudScene
{
    readonly MailPictures tokenPocketArt = new(Native.TokenPocketCanvas.Movie, Native.TokenPocketCanvas.Ask);
    bool tokenPocketPhoneBroken;

    bool TokenPocketPhoneChosen => !tokenPocketPhoneBroken && PhoneUi.Chosen(GetWindow());

    void PrepareTokenPocketArt()
    {
        if (!TokenPocketPhoneChosen) tokenPocketArt.Prepare(assets);
    }

    MovieDialog NewTokenPocketView(TokenPocketController c)
    {
        c.Native = null;
        if (OpenTokenPocketPhone(c) is { } phone) return phone;
        var art = tokenPocketArt.Finish(assets);
        var native = art == null ? null : new TokenPocketWindowHost(c);
        var m = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()), native: native);
        if (m.View != null && native != null)
            m.View.ShowNative(new Native.TokenPocketCanvas(native, assets, art, m.View.ResolveImage, what =>
            {
                tokenPocketArt.Refuse(what);
                if (tokenPocketMovie == m && IsInsideTree()) ReplaceTokenPocket();
            }));
        return m;
    }

    MovieDialog OpenTokenPocketPhone(TokenPocketController c)
    {
        if (!TokenPocketPhoneChosen || PhoneUi.For(assets, GetWindow(), PhoneTokenPocketWindow.LayoutWidth) is not { } set) return null;
        var host = new PhoneTokenPocketHost(c, new PhoneTokenPocketWindow(set.Kit()));
        var m = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()), native: host);
        m.View?.ShowNative(new Native.PhoneTokenPocketCanvas(host, assets, set, m.View.ResolveImage, what =>
        {
            GD.PushWarning($"token pocket: the desktop's window opens, the phone's lacks a picture ({what})");
            tokenPocketPhoneBroken = true;
            if (tokenPocketMovie == m && IsInsideTree()) ReplaceTokenPocket();
        }));
        return m;
    }

    /// <summary>The pocket for fingers while it is open.</summary>
    PhoneTokenPocketWindow PhoneTokenPocket =>
        TokenPocketOpen && IsInstanceValid(tokenPocketMovie) && tokenPocketMovie.View?.Native is Native.PhoneTokenPocketCanvas c ? c.Window : null;

    /// <summary>Another screen: laid out for it.</summary>
    void RelayoutPhoneTokenPocket()
    {
        if (PhoneTokenPocket != null) ReplaceTokenPocket();
    }

    /// <summary>The open window in the form that is chosen now.</summary>
    void ShowTokenPocket()
    {
        if (TokenPocketOpen && (TokenPocketPhoneChosen || tokenPocketArt.Finish(assets) != null) != (tokenPocket.Native != null)) ReplaceTokenPocket();
    }

    void ReplaceTokenPocket() => tokenPocketMovie = tokenPocketMovie.ReplacedBy(() => NewTokenPocketView(tokenPocket));
}
