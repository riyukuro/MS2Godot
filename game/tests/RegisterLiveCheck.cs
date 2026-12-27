using System;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Options;
using Ms2.Ui.Hud;
using Ms2.Ui.Launch;
using Ms2Godot.Flow;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Live check on a login server of one's own (res://tests/register_live.tscn, with the launcher's --ip and --port after `--`): accounts made
/// from the login screen, as a player does it. --steps WORD:ID,WORD:ID is what is done, one after the other:
/// <list type="bullet">
/// <item>made, taken, notallowed, limited, closed, failed: the window is filled in with the id and sent, and that answer has to come. After
/// made the login form holds the id.</item>
/// <item>nobutton: the server is asked, and no button comes.</item>
/// <item>login: the form is sent with the id and the password, and the character select has to come (the last step). login-ask: the question about
/// the password comes first; it is answered with its first button, then once more with its second. login-yes:
/// with its second only. login-moved:ID@HOST: as login-ask, and the question names that other https host.</item>
/// <item>made-ask: the same two answers in the window for a new account.</item>
/// <item>wait: a file NAME.wait is made in --shot-dir, and the check goes on when it is gone (a script changes the servers meanwhile).</item>
/// </list>
/// --shot-dir DIR takes a picture of each step, --phone draws the phone's look. No password is in a picture or a log. Quits with 0 when all steps held.
/// </summary>
public partial class RegisterLiveCheck : Node
{
    public override void _Ready()
    {
        TouchDisplay.TestDevice = Array.IndexOf(OS.GetCmdlineUserArgs(), "--phone") >= 0;
        if (TouchDisplay.TestDevice && !OS.HasEnvironment("MS2_TOUCH_DPI")) System.Environment.SetEnvironmentVariable("MS2_TOUCH_DPI", "400");
        var a = Net.LiveSession.LaunchArgs();
        if (a.Problem == null && a.HasAddress) Net.LiveSession.UseServer(a.Host, a.Port);
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new RegisterLiveDriver());
        GameFlow.Start(GetTree());
    }
}

/// <summary>The check's driver, at the tree root so it outlives the scene changes.</summary>
public partial class RegisterLiveDriver : Node
{
    const string Password = "four words";
    int failures, done;
    string shots;

    void Check(bool ok, string what) { if (!ok) { failures++; GD.Print("register live: FAIL " + what); } }
    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);
    async Task<bool> Until(Func<bool> cond, double seconds)
    {
        for (ulong end = Time.GetTicksMsec() + (ulong)(seconds * 1000); Time.GetTicksMsec() < end;) { if (cond()) return true; await Frames(1); }
        return cond();
    }

    LoginScene Scene => GetTree().CurrentScene as LoginScene;
    RegisterForm Form => Scene?.AccountPage?.Form;
    GameFlow Flow => GetTree().Root.GetNodeOrNull<GameFlow>("GameFlow");

    static async Task Press(Rect2 box, Func<int, Task> frames)
    {
        foreach (bool down in new[] { true, false })
        {
            var at = box.GetCenter();
            if (TouchDisplay.TestDevice) Input.ParseInputEvent(new InputEventScreenTouch { Position = at, Pressed = down });
            else Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, ButtonMask = down ? MouseButtonMask.Left : 0, Pressed = down, Position = at, GlobalPosition = at });
            await frames(3);
        }
    }

    async Task Picture(string name)
    {
        if (shots == null) return;
        await Frames(6);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng($"{shots}/{++done:00}-{name}.png");
    }

    public override void _Ready() => _ = RunAll();

    async Task RunAll()
    {
        try
        {
            shots = MailWindowCheck.Arg("--shot-dir");
            if (shots != null) DirAccess.MakeDirRecursiveAbsolute(shots);
            Check(await Until(() => Scene is { DialogOpen: true }, 90), "no login screen");
            // the engine's own mouse is in the window's pixels: the screen has as many
            ScreenMode.ApplyRequest(new WindowRequest(false, false, 1280, 720));
            Scene.DrawingChanged();
            await Seconds(1);
            foreach (string step in (MailWindowCheck.Arg("--steps") ?? "").Split(','))
            {
                int before = failures;
                var at = Time.GetTicksMsec();
                await Step(step.Split(':')[0], step.Contains(':') ? step.Split(':')[1] : "");
                GD.Print($"register live: {step.Split(':')[0]} {(failures == before ? "ok" : "FAILED")}, {Time.GetTicksMsec() - at} ms");
                if (failures > before) break;
            }
        }
        catch (Exception e) { Check(false, e.ToString()); }
        GD.Print(failures == 0 ? "register live: ok" : $"register live: {failures} failures");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }

    async Task Step(string word, string id)
    {
        switch (word)
        {
            case "nobutton":
                await Seconds(6);
                Check(Scene.AccountEntry == null, "a button, and the server takes no accounts");
                await Picture(word);
                break;
            case "wait":
                string file = $"{shots}/{id}.wait";
                System.IO.File.WriteAllText(file, "");
                Check(await Until(() => !System.IO.File.Exists(file), 120), "nobody took the file away");
                break;
            case "login": await Login(id); await InGame(); break;
            // a yes is for one login or request: the next one asks again
            case "login-yes": await Login(id); await Answer(true, word); await InGame(); break;
            case "login-ask" or "login-moved":
                string host = id.Contains('@') ? id.Split('@')[1] : null;
                id = id.Split('@')[0];
                await Login(id);
                await Answer(false, word, host);
                var live = Net.LiveSession.Instance;
                Check(await Until(() => !live.Busy && !Scene.Controller.Connecting, 20), "the login does not end with the safe answer");
                Check(live.LastPasswordHeld && Flow.Current == GameFlow.State.Login, "the safe answer went on");
                await Seconds(1);
                await Picture(word + "-kept");
                await Login(id);
                await Answer(true, word, host);
                await InGame();
                break;
            default: await Make(word, id); break;
        }
    }

    async Task Open(string word, string id)
    {
        if (Scene.AccountPage == null)
        {
            Check(await Until(() => Scene.AccountEntry is { Visible: true }, 15), "no button");
            await Picture(word + "-button");
            if (Scene.AccountEntry == null) return;
            await Press(Scene.AccountEntry.Box, Frames);
            Check(await Until(() => Scene.AccountPage != null, 5), "no window");
        }
        if (Form == null) return;
        Form.Type(RegisterField.Id, id);
        Form.Type(RegisterField.Password, Password);
        Form.Type(RegisterField.Again, Password);
        Scene.AccountPage.Fields.Follow();
        Check(Form.Ready, "the window cannot be sent");
    }

    async Task Make(string word, string id)
    {
        await Open(word, id);
        if (Form == null) return;
        Form.Submit();
        if (word == "made-ask")
        {
            await Answer(false, word);
            Check(await Until(() => !Form.Busy, 10) && Form.Note == "" && Form.Ready, "after the safe answer the window is not as it was");
            await Picture(word + "-kept");
            Form.Submit();
            await Answer(true, word);
        }
        Check(await Until(() => !Form.Busy, 40), "no answer");
        await Seconds(0.3);
        await Picture(word);
        string key = word switch
        {
            "made" or "made-ask" => RegisterText.WasMade, "taken" => RegisterText.Taken, "limited" => RegisterText.Limited, "closed" => RegisterText.Closed,
            "failed" => RegisterText.Failed, _ => RegisterText.PasswordLength,
        };
        string want = LaunchText.Of(key, UiAssets.OwnText), note = Form.Note;
        GD.Print($"register live: {word}: \"{note}\"");
        Check(key == RegisterText.PasswordLength ? note.Length > 0 && note.StartsWith(want.Split('{')[0], StringComparison.Ordinal) : note == want, $"not the word for {word}");
        Check(Form.Done == (key == RegisterText.WasMade), "the window is done, or is not");
        if (!Form.Done) return;
        Scene.AccountPage.GoBack();
        await Seconds(0.5);
        Check(Scene.AccountPage == null && Scene.Controller.Id == id && Scene.Controller.Password == "" && !Scene.Controller.Connecting, "the login form does not hold the new id alone");
        await Picture(word + "-after");
    }

    async Task Login(string id)
    {
        if (Scene.AccountPage != null) { Scene.AccountPage.GoBack(); await Seconds(0.5); }
        var c = Scene.Controller;
        foreach (var (field, text) in new[] { ("m_inputID", id), ("m_inputPW", Password) }) c.Host.Set(c.Host.Get(c.Host.Entity, field), "text", text);
        c.Native?.Password.Focus(true);
        await Frames(5);
        foreach (bool down in new[] { true, false }) Input.ParseInputEvent(new InputEventKey { Keycode = Key.Enter, PhysicalKeycode = Key.Enter, Pressed = down });
        Check(await Until(() => Net.LiveSession.Instance is { Busy: true } || Flow.Current == GameFlow.State.Lobby, 10), "no login went out");
    }

    /// <summary>The question about the password: the box is there, and nothing goes on before it is answered.</summary>
    async Task Answer(bool yes, string word, string host = null)
    {
        string ask = Net.LiveSession.PasswordQuestion(host);
        if (!await Until(() => MessageBoxQueue.Current()?.Msg == ask, 20)) { Check(false, "no question before the password goes out"); return; }
        await Seconds(1);
        await Picture(word + (yes ? "-yes" : "-question"));
        if (yes) MessageBoxQueue.Layer.OnClick(1, MessageBoxQueue.Current().Id, "", null);
        else foreach (bool down in new[] { true, false }) Input.ParseInputEvent(new InputEventKey { Keycode = Key.Enter, PhysicalKeycode = Key.Enter, Pressed = down });
        Check(await Until(() => MessageBoxQueue.Current()?.Msg != ask, 5), "the question stays");
    }

    async Task InGame()
    {
        Check(await Until(() => Flow.Current == GameFlow.State.Lobby, 40), "the login does not get in");
        await Seconds(2);
    }
}
