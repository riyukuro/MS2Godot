using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The login click's fade on the scene's and the dialog's own movies (uiscenelogin, uilogindialog; needs MS2_DATA), with
/// the dialog bound to the scene as the login scene binds it (<see cref="SceneLoginController.BindLoginDialog"/>):
/// UILoginDialog::OnConnect -> UISceneLogin::FUN_141acfad0 (uiscenelogin.cpp:428-441) hides the scene's movie
/// (SceneLogin.hide: alpha to 0 over 300 ms, linear) and pops the dialog down (LobbyDialog.popdown: the login_dialog
/// symbol's frames 10 to 35); the popdown's last frame sends OnEndPopdown, the connect (uilogindialog.cpp:190-201).
/// A refused login (UISceneLogin::FUN_141acf470) brings both back: the dialog's failConnect and popup, the scene's
/// failConnect (alpha back to 1 over 300 ms).
/// </summary>
public class LoginFadeTests
{
    const double HideMs = 300;          // SceneLogin.hide / failConnect: new Tween(300, this, {alpha})
    const int PopdownFrames = 25;       // login_dialog: label "popdown" at frame 10, frame 35 stops and sends END_POPDOWN

    sealed class Pair
    {
        public SceneLoginController Scene;
        public UiHost SceneHost;
        public Player ScenePlayer;
        public LoginDialogController Dialog;
        public UiHost DialogHost;
        public Player DialogPlayer;
        public Runtime SceneRt, DialogRt;
        public int Connects, SceneEnds;

        public double SceneAlpha => Convert.ToDouble(SceneHost.Get(SceneHost.Entity, "alpha"));
        public string DialogLabel => DialogHost.Get(DialogHost.Entity, "currentLabel") as string;
        public bool DialogTakesMouse => DialogHost.Get(DialogHost.Entity, "mouseChildren") is true;

        /// <summary>One game frame: the scene's vfunc_15, then both movies.</summary>
        public void Frame()
        {
            Scene.Tick();
            ScenePlayer.Tick();
            DialogPlayer.Tick();
        }
    }

    static PackSet Packs()
    {
        var d = Environment.GetEnvironmentVariable("MS2_DATA");
        if (string.IsNullOrEmpty(d) || !Directory.Exists(d)) Assert.Ignore("MS2_DATA is not set");
        return TestData.Packs(d);
    }

    static Pair Open()
    {
        var packs = Packs();
        var src = TestData.Movies(packs);
        var model = new UiModel(new GameTables(packs, "en"));
        var x = new Pair { Scene = new SceneLoginController(), Dialog = new LoginDialogController() };
        x.Scene.EndPopdown += () => x.SceneEnds++;
        x.Scene.BindLoginDialog(x.Dialog, () => x.Connects++);

        (x.SceneRt, x.ScenePlayer) = src.Open(x.Scene.Movie, r => r.Budget = 20_000_000);
        x.ScenePlayer.StageW = 1280; x.ScenePlayer.StageH = 720;
        x.ScenePlayer.Translate = k => k.TrimStart('$');
        x.SceneHost = new UiHost(x.ScenePlayer, x.Scene, model);
        x.Scene.Enter();
        x.Scene.BackgroundLoaded();
        Assert.That(x.SceneHost.Load(), Is.True, "scene load: " + string.Join("; ", x.SceneRt.Errors));
        x.Scene.SceneShown();

        (x.DialogRt, x.DialogPlayer) = src.Open(x.Dialog.Movie, r => r.Budget = 20_000_000);
        x.DialogPlayer.StageW = 1280; x.DialogPlayer.StageH = 720;
        x.DialogPlayer.Translate = k => k.TrimStart('$');
        x.DialogHost = new UiHost(x.DialogPlayer, x.Dialog, model);
        Assert.That(x.DialogHost.Load(), Is.True, "dialog load: " + string.Join("; ", x.DialogRt.Errors));

        // the scene's show tweens (buttons, bar: 500 ms) and the dialog's popup play out
        for (int i = 0; i < 60; i++) x.Frame();
        Assert.That(x.Scene.Shown, Is.True);
        Assert.That(x.SceneAlpha, Is.EqualTo(1).Within(1e-6), "the scene's movie is up before the login");
        Assert.That(x.DialogTakesMouse, Is.True);
        return x;
    }

    /// <summary>The id and password typed, then Enter (onEnterKey -> onConnect -> OnConnect), the Login button's path.</summary>
    static void TypeAndLogin(Pair x)
    {
        foreach (var ch in "user") { x.DialogPlayer.Key(0, ch, true, true); x.DialogPlayer.Key(0, 0, false, true); }
        x.Dialog.TabKey(); x.Frame();
        foreach (var ch in "pw") { x.DialogPlayer.Key(0, ch, true, true); x.DialogPlayer.Key(0, 0, false, true); }
        x.Dialog.EnterKey();
    }

    /// <summary>The scene's alpha by frame after the click until its hide ends, with the ms each frame reads.</summary>
    static List<(double Ms, double Alpha)> SceneFade(Pair x, Func<bool> done, int max = 120)
    {
        var at = new List<(double, double)>();
        double frameMs = 1000.0 / x.ScenePlayer.FrameRate, ms = 0;
        for (int i = 0; i < max && !done(); i++)
        {
            x.Frame();
            ms += frameMs;
            at.Add((ms, x.SceneAlpha));
        }
        return at;
    }

    static void AssertLinear(List<(double Ms, double Alpha)> fade, double from, double to, double frameMs)
    {
        Assert.That(fade, Is.Not.Empty);
        foreach (var (ms, a) in fade)
        {
            // Tween.tick moves by getTimer's whole ms since the last frame; no ease: alpha follows the time
            double t = Math.Clamp(ms / HideMs, 0, 1);
            Assert.That(a, Is.EqualTo(from + (to - from) * t).Within(2 / HideMs), $"alpha at {ms:0.#} ms");
        }
        Assert.That(fade[^1].Alpha, Is.EqualTo(to).Within(1e-6));
        double reached = fade.First(f => Math.Abs(f.Alpha - to) < 1e-6).Ms;
        Assert.That(reached, Is.InRange(HideMs, HideMs + frameMs), $"{to} reached at {reached:0.#} ms");
    }

    [Test]
    public void TheLoginClickFadesTheSceneOutAndPopsTheDialogDownBeforeItConnects()
    {
        var x = Open();
        TypeAndLogin(x);
        Assert.That(x.Connects, Is.EqualTo(0), "the click does not connect; the popdown's end does");
        Assert.That(x.DialogLabel, Is.EqualTo("popdown"), "FUN_141acfad0 pops the dialog down on the click");
        Assert.That(x.DialogTakesMouse, Is.False, "onConnect takes the mouse off the dialog");

        double frameMs = 1000.0 / x.ScenePlayer.FrameRate;
        var fade = SceneFade(x, () => x.SceneEnds > 0);
        AssertLinear(fade, 1, 0, frameMs);
        Assert.That(x.SceneEnds, Is.EqualTo(1), "the hide tween's end answers OnEndPopdown");
        Assert.That(x.Connects, Is.EqualTo(0), "the dialog's popdown is still playing");

        int frames = fade.Count;
        while (x.Connects == 0 && frames < 120) { x.Frame(); frames++; }
        Assert.That(x.Connects, Is.EqualTo(1), "the popdown's last frame connects once");
        Assert.That(x.DialogPlayer.FrameRate, Is.EqualTo(60), "uilogindialog runs at 60 fps");
        Assert.That(frames, Is.EqualTo(PopdownFrames), "the connect comes on the popdown's 25th frame, about 417 ms after the click");
        for (int i = 0; i < 30; i++) x.Frame();
        Assert.That(x.Connects, Is.EqualTo(1));
        Assert.That(x.SceneAlpha, Is.EqualTo(0), "the scene's movie stays faded while the login runs");
        Assert.That(x.SceneRt.Errors, Is.Empty);
        Assert.That(x.DialogRt.Errors, Is.Empty);
    }

    [Test]
    public void ARefusedLoginBringsTheSceneAndTheDialogBackAndTheNextClickFadesAgain()
    {
        var x = Open();
        TypeAndLogin(x);
        for (int i = 0; i < 60 && x.Connects == 0; i++) x.Frame();
        Assert.That(x.Connects, Is.EqualTo(1));
        Assert.That(x.SceneAlpha, Is.EqualTo(0), "the scene's movie is faded out while the login runs");
        Assert.That(x.DialogLabel, Is.EqualTo("popdown"), "the dialog is popped down while the login runs");

        // CNetworkService::OnLoginResult -> UISceneLogin::FUN_141acf470
        LoginConnectFailure.Run(x.Dialog.ShowConnectFailure, x.Scene.FailConnect);
        Assert.That(x.DialogLabel, Is.EqualTo("popup"), "the dialog pops up again");
        Assert.That(x.DialogTakesMouse, Is.True, "failConnect gives the dialog the mouse back");
        double frameMs = 1000.0 / x.ScenePlayer.FrameRate;
        var fade = SceneFade(x, () => x.SceneAlpha >= 1);
        AssertLinear(fade, 0, 1, frameMs);
        for (int i = 0; i < 30; i++) x.Frame();
        Assert.That(x.SceneAlpha, Is.EqualTo(1));
        Assert.That(x.Dialog.Id, Is.EqualTo("user"), "the id stays typed");

        x.Dialog.EnterKey();
        Assert.That(x.DialogLabel, Is.EqualTo("popdown"), "the next try pops the dialog down again");
        Assert.That(x.Connects, Is.EqualTo(1));
        for (int i = 0; i < 60 && x.Connects == 1; i++) x.Frame();
        Assert.That(x.Connects, Is.EqualTo(2), "and connects at its end");
        Assert.That(x.SceneAlpha, Is.EqualTo(0), "the scene's movie faded out again");
        Assert.That(x.SceneRt.Errors, Is.Empty);
        Assert.That(x.DialogRt.Errors, Is.Empty);
    }
}
