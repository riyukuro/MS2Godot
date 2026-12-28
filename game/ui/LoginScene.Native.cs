using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>The login screen's own drawing, and when its movies open instead: with the option "Original windows", for the screen reader,
/// or when the player's UI packs lack a part.</summary>
public partial class LoginScene
{
    readonly Native.DrawnArt dialogArt = new(Native.LoginCanvas.Movie, Native.LoginCanvas.Ask), titleArt = new(Native.SceneTitleCanvas.Movie, Native.SceneTitleCanvas.Ask);
    bool phoneBroken;

    /// <summary>What the screen draws itself is begun before anything else is built, so that the form can be used as soon as it stands.</summary>
    void StartArts()
    {
        if (OptionArt.MovieChosen) return;
        titleArt.Start(assets);
        if (PhoneChosen) PhoneUi.Start(assets, GetWindow(), PhoneLoginWindow.LayoutWidth);
        else dialogArt.Start(assets);       // on a phone only when its form lacks a part (Take makes it)
    }

    static int told;
    /// <summary>With MS2_PERF: when the screen is made, when its form takes what is typed and when the frame with that is drawn, from the
    /// process's own start, for the first login of a run.</summary>
    void TellTime(string what)
    {
        if (!PerfLog.On || told > 1) return;
        told++;
        Say("ready");
        RenderingServer.Singleton.Connect(RenderingServer.SignalName.FramePostDraw, Callable.From(() => Say("drawn")), (uint)ConnectFlags.OneShot);
        void Say(string when)
        {
            using var self = System.Diagnostics.Process.GetCurrentProcess();
            GD.Print(FormattableString.Invariant($"login start: {what} {when} {(DateTime.Now - self.StartTime).TotalMilliseconds:0} ms after the program's start, {self.TotalProcessorTime.TotalMilliseconds:0} ms of work, {GC.GetTotalAllocatedBytes() / 1048576.0:0.0} MB made"));
        }
    }

    bool PhoneChosen => !phoneBroken && !OptionArt.MovieChosen && PhoneUi.Chosen(GetWindow());

    /// <summary>The code of the movies, read when the first of them opens: a screen drawn here needs none of it.</summary>
    void NeedMovieCode()
    {
        if (!UiCode.Load(Settings.DataDir)) GD.PushWarning("UI code is not built for this data: the login movies run interpreted");
    }

    /// <summary>The logo, the marks and the buttons beside the form, drawn here or by the movie.</summary>
    MovieDialog NewTitle()
    {
        Scene.Native = null;
        if (titleArt.Take(assets) is not { } art)
        {
            NeedMovieCode();
            return new MovieDialog(assets, Scene, model, window);
        }
        var native = new SceneTitleHost(Scene, TitleRoom());
        MovieDialog m = new(assets, Scene, model, window, native: native);
        m.View?.ShowNative(new Native.SceneTitleCanvas(native, assets, art, m.View.ResolveImage, what =>
        {
            titleArt.Refuse(what);
            if (sceneMovie == m && IsInsideTree()) ReplaceTitle();
        }));
        return m;
    }

    /// <summary>The screen of a phone, on which the buttons are as large as the form's; null on a PC.</summary>
    SceneTitleRoom? TitleRoom()
    {
        if (!PhoneChosen) return null;
        var m = PhoneUi.MetricsFor(GetWindow(), PhoneLoginWindow.LayoutWidth);
        return new SceneTitleRoom(Math.Max(1, m.Foot / SceneTitleWindow.ButtonHigh), m.SafeLeft, m.SafeTop, m.Screen.Width - m.SafeRight, m.Screen.Height - m.SafeBottom,
            PhoneLoginWindow.FormTop(m), PhoneLoginWindow.FormLeft(m));
    }

    /// <summary>The parts beside the form again in the look or for the screen of now, coming in as at the start; not while a login has
    /// sent them away.</summary>
    void ReplaceTitle()
    {
        if (sceneMovie == null || Controller.Connecting || ServerListOpen) return;
        sceneMovie = sceneMovie.ReplacedBy(NewTitle);
        Scene.ShowTitle();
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

    /// <summary>"Original windows" or the screen reader was switched, or the phone turned: the screen changes at once, and while a login is
    /// on its way as soon as that has failed.</summary>
    internal void DrawingChanged() => Callable.From(() =>
    {
        if (!IsInsideTree()) return;
        StartArts();
        if (sceneMovie != null && (Scene.Native == null) != OptionArt.MovieChosen) ReplaceTitle();
        if (dialog != null && (Controller.Native == null) != OptionArt.MovieChosen) ReplaceLoginDialog();
        RelayoutPhone();
        RelayoutRegister();
    }).CallDeferred();

    /// <summary>The keyboard covers the lower part of a phone's screen: the form stands above it, and the logo makes room.</summary>
    void FollowKeyboard()
    {
        if (PhoneForm is not { } page) return;
        page.Keyboard = (int)TouchDisplay.Keyboard(GetViewport());
        if (Title is { } title) title.FormAt = page.Card.Hidden ? null : page.Card.Box.Y;
    }

    internal SceneTitleWindow Title => (sceneMovie?.View?.Native as Native.SceneTitleCanvas)?.Drawn as SceneTitleWindow;

    /// <summary>A phone that was turned, or that tells its final screen late, gets the logo, the buttons and the form for it. The title may
    /// stand before the form does, so each is compared with the screen on its own.</summary>
    void RelayoutPhone()
    {
        if (Title is { } title && title.Room != TitleRoom()) ReplaceTitle();
        if (PhoneForm is { } page && PhoneUi.ScreenOf(GetWindow()).Layout != page.M.Screen.Layout) ReplaceLoginDialog();
    }
}
