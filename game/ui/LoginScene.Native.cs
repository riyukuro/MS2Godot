using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>The login screen's own drawing, and when its movies open instead: with the option "Original windows", for the screen reader,
/// or when the player's UI packs lack a part.</summary>
public partial class LoginScene
{
    /// <summary>The pictures of one movie of this screen, begun on a worker while the screen is built.</summary>
    sealed class DrawnArt(string movie, Action<Native.NativePictures> ask)
    {
        System.Threading.Tasks.Task<Native.NativeWindowArt> started;
        Native.NativeWindowArt art;
        bool broken;

        public void Start(UiAssets assets)
        {
            if (!broken && art == null && started == null) started = Native.NativeWindowArt.StartPage(assets, movie, ask);
        }

        /// <summary>Null when the movie is to open.</summary>
        public Native.NativeWindowArt Take(UiAssets assets)
        {
            if (OptionArt.MovieChosen || broken) return null;
            try { art ??= Native.NativeWindowArt.Finish(started, assets, movie, ask); }
            catch (Exception e) { Refuse(e.Message); }
            started = null;
            if (art?.Pictures.Broken is { } what) Refuse(what);
            return art;
        }

        public void Refuse(string what)
        {
            GD.PushWarning($"{movie}: the original window opens, the UI packs lack a part of the new one ({what})");
            art?.EndReads();
            art = null;
            broken = true;
        }
    }

    readonly DrawnArt dialogArt = new(Native.LoginCanvas.Movie, Native.LoginCanvas.Ask);
    bool phoneBroken;

    /// <summary>What the screen draws itself is begun before anything else is built, so that the form can be used as soon as it stands.</summary>
    void StartArts()
    {
        if (OptionArt.MovieChosen) return;
        dialogArt.Start(assets);
        if (PhoneChosen) PhoneUi.Start(assets, GetWindow(), PhoneLoginWindow.LayoutWidth);
    }

    bool PhoneChosen => !phoneBroken && !OptionArt.MovieChosen && PhoneUi.Chosen(GetWindow());

    /// <summary>The code of the movies, read when the first of them opens: a screen drawn here needs none of it.</summary>
    void NeedMovieCode()
    {
        if (!UiCode.Load(Settings.DataDir)) GD.PushWarning("UI code is not built for this data: the login movies run interpreted");
    }

    /// <summary>The login form in the look that is chosen: for fingers, drawn here, or the movie.</summary>
    MovieDialog NewLoginDialog()
    {
        Controller.Native = null;
        MovieDialog m = null;
        if (PhoneChosen && PhoneUi.For(assets, GetWindow(), PhoneLoginWindow.LayoutWidth) is { } set)
        {
            var phone = new PhoneLoginHost(Controller, new PhoneLoginWindow(set.Kit()));
            m = new MovieDialog(assets, Controller, model, window, native: phone);
            m.View?.ShowNative(new Native.PhonePageCanvas(Native.LoginCanvas.Movie, phone, phone.Window, assets, set, m.View.ResolveImage, what =>
            {
                GD.PushWarning($"login: the desktop's form opens, the UI packs lack a part of the phone's ({what})");
                phoneBroken = true;
                if (dialog == m && IsInsideTree()) ReplaceLoginDialog();
            }));
            return m;
        }
        if (dialogArt.Take(assets) is not { } art)
        {
            NeedMovieCode();
            return new MovieDialog(assets, Controller, model, window);
        }
        var native = new LoginWindowHost(Controller);
        m = new MovieDialog(assets, Controller, model, window, native: native);
        m.View?.ShowNative(new Native.LoginCanvas(native, assets, art, m.View.ResolveImage, what =>
        {
            dialogArt.Refuse(what);
            if (dialog == m && IsInsideTree()) ReplaceLoginDialog();
        }));
        return m;
    }

    /// <summary>The form for fingers while it is open.</summary>
    internal PhoneLoginWindow PhoneForm => (dialog?.View?.Native as Native.PhonePageCanvas)?.Page as PhoneLoginWindow;

    /// <summary>The open form in the look that is chosen now, with what was written. One that is logging in stays as it is.</summary>
    void ReplaceLoginDialog()
    {
        if (dialog == null || Controller.Connecting) return;
        Controller.Kept = Controller.Typed();
        dialog = dialog.ReplacedBy(NewLoginDialog);
    }

    /// <summary>"Original windows" or the screen reader was switched: the screen changes at once.</summary>
    internal void DrawingChanged() => Callable.From(() =>
    {
        if (!IsInsideTree()) return;
        StartArts();
        if (dialog != null && (Controller.Native == null) != OptionArt.MovieChosen) ReplaceLoginDialog();
    }).CallDeferred();

    /// <summary>The keyboard covers the lower part of a phone's screen: the form stands above it.</summary>
    void FollowKeyboard()
    {
        if (PhoneForm is { } page) page.Keyboard = (int)TouchDisplay.Keyboard(GetViewport());
    }

    /// <summary>A phone that was turned gets the form for its new screen.</summary>
    void RelayoutPhone()
    {
        if (PhoneForm is { } page && PhoneUi.ScreenOf(GetWindow()).Layout != page.M.Screen.Layout) ReplaceLoginDialog();
    }
}
