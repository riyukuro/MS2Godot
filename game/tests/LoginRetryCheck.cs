using Godot;
using Ms2Godot.Flow;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Live check on a login server (res://tests/login_retry.tscn, with the launcher's --ip and --port after `--`): the login
/// dialog's own fields and the Enter key, as a player logs in. MS2_RETRY_ACCOUNT=user:password is the account.
/// <list type="bullet">
/// <item>--case password: a wrong password, the refusal's box answered, then the right password: the second try must reach
/// character select.</item>
/// <item>--case hold: log in, Start the selected character, and once in the game end the process at once (the connection
/// drops without a quit, as a crash or a closed window does); with --stay N it stays in the game N seconds instead, then
/// quits normally.</item>
/// <item>--case already: log in; each refusal's box is answered 15 s later. An AlreadyLogin box's OK must log in again by
/// itself; after any other refusal the login is tried again with Enter. Up to --tries N refusals (default 12). Passes when a
/// try reaches character select; prints the refusals it got.</item>
/// <item>--case again: log in, back to the login from character select, log in a second time.</item>
/// <item>--case kicked: log in, Start, and wait in the game until another client's login with the account ends it (up to
/// --stay N seconds, default 90): the login screen must come back, empty of the password, and take the login again.</item>
/// </list>
/// --size WxH is the window's size (default 1280x720), --phone draws the phone's form. With --fade-shots DIR (not --shots: the login scene reads that one and quits after its own frames) each login's Enter and
/// each refusal save frames of the login scene (DIR/&lt;tag&gt;_&lt;frame&gt;.png) and print the scene movie's alpha and the
/// dialog's label with the ms since then: the Login button's fade (UISceneLogin::FUN_141acfad0) and the refusal's fade back
/// in (FUN_141acf470).
/// Quits with 0 when the case holds, else 1.
/// </summary>
public partial class LoginRetryCheck : Node
{
    public override void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        TouchDisplay.TestDevice = System.Array.IndexOf(args, "--phone") >= 0;
        if (TouchDisplay.TestDevice && !OS.HasEnvironment("MS2_TOUCH_DPI")) System.Environment.SetEnvironmentVariable("MS2_TOUCH_DPI", "400");
        // the --ip/--port server as the in-client launcher's pick (LiveSession.UseServer): the live mode with the typed id and
        // password (MS2_LIVE_ACCOUNT would replace them, and the address alone starts the offline mode)
        var a = Net.LiveSession.LaunchArgs();
        if (a.Problem == null && a.HasAddress) Net.LiveSession.UseServer(a.Host, a.Port);
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new LoginRetryDriver());
        GameFlow.Start(GetTree());
    }
}

/// <summary>The check's driver, at the tree root so it outlives the scene changes.</summary>
public partial class LoginRetryDriver : Node
{
    string mode = "password", user = "", pass = "", shotDir;
    string shotTag;
    int shotFrame, logins;
    ulong shotStartUs;
    static readonly int[] ShotFrames = { 0, 3, 6, 9, 12, 15, 18, 21, 24, 27, 30, 36, 48 };

    /// <summary>Frames of the login scene from now on, named by <paramref name="tag"/> (with --fade-shots).</summary>
    void StartShots(string tag)
    {
        if (shotDir == null) return;
        shotTag = tag;
        shotFrame = 0;
        shotStartUs = Time.GetTicksUsec();
    }

    public override void _Process(double delta)
    {
        if (shotTag == null) return;
        if (System.Array.IndexOf(ShotFrames, shotFrame) >= 0 && GetTree().CurrentScene is LoginScene s)
        {
            string file = $"{shotTag}_{shotFrame:00}.png";
            GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(shotDir, file));
            var sh = s.Scene.Host;
            var dh = s.Controller.Host;
            GD.Print($"login retry: shot {file} at {(Time.GetTicksUsec() - shotStartUs) / 1000.0:0} ms: scene alpha {sh?.Get(sh.Entity, "alpha")}, dialog {dh?.Get(dh.Entity, "currentLabel")} frame {dh?.Get(dh.Entity, "currentFrame")} mouse {dh?.Get(dh.Entity, "mouseChildren")}");
        }
        if (++shotFrame > ShotFrames[^1]) shotTag = null;
    }
    int tries = 12, stay, failures;

    void Fail(string what) { failures++; GD.Print("login retry: FAIL " + what); }

    async System.Threading.Tasks.Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async System.Threading.Tasks.Task<bool> Until(System.Func<bool> cond, int maxFrames)
    {
        for (int i = 0; i < maxFrames; i++) { if (cond()) return true; await Frames(1); }
        return cond();
    }
    GameFlow Flow => GetTree().Root.GetNodeOrNull<GameFlow>("GameFlow");

    static void Key(Key k)
    {
        Input.ParseInputEvent(new InputEventKey { Keycode = k, PhysicalKeycode = k, Pressed = true });
        Input.ParseInputEvent(new InputEventKey { Keycode = k, PhysicalKeycode = k, Pressed = false });
    }

    /// <summary>The id and password into the dialog's fields (m_inputID, m_inputPW), then Enter.</summary>
    async System.Threading.Tasks.Task<bool> TryLogin(string password)
    {
        if (!await Until(() => GetTree().CurrentScene is LoginScene s && s.Controller.Host?.Entity != null && Ms2.Ui.Hud.MessageBoxQueue.IsIdle, 1200))
        { Fail("the login dialog is not up"); return false; }
        var c = ((LoginScene)GetTree().CurrentScene).Controller;
        foreach (var (field, text) in new[] { ("m_inputID", user), ("m_inputPW", password) })
            if (c.Host.Get(c.Host.Entity, field) is { } input) c.Host.Set(input, "text", text);
        if (TouchDisplay.TestDevice)
        {
            var scene = (LoginScene)GetTree().CurrentScene;
            if (scene.PhoneForm is not { } form) Fail("a phone without the phone's form");
            else if (scene.Title?.Room?.FormLeft != Ms2.Ui.Hud.PhoneLoginWindow.FormLeft(form.M)) Fail("the logo and the buttons are laid out for another screen than the form");
        }
        c.Native?.Password.Focus(true);   // a player writes it last
        await Frames(5);
        Memory("the login screen");
        Key(Godot.Key.Enter);
        StartShots($"login{++logins}");
        // the scene's movie fades and the dialog pops down; the popdown's end connects (UILoginDialog::OnEndPopdown); then the answer
        var live = Net.LiveSession.Instance;
        if (live == null) { Fail("no live session (no --ip/--port after `--`)"); return false; }
        if (!await Until(() => live.Busy || Flow.Current == GameFlow.State.Lobby, 300)) { Fail("no login went out after Enter"); return false; }
        await Until(() => !live.Busy, 1800);
        if (Flow.Current == GameFlow.State.Login && live.LastLoginRefusal != null) StartShots($"refused{logins}");   // the refusal's fade back in
        if (!await Until(() => Flow.Current == GameFlow.State.Lobby, 60)) return false;
        if (await Until(() => GetTree().CurrentScene is CharacterListScene { ListReady: true }, 1800)) { await Frames(60); Memory("character select"); }
        return true;
    }

    /// <summary>What the pictures and the code's own things hold now.</summary>
    static void Memory(string where)
    {
        long own = System.GC.GetTotalMemory(true);
        GD.Print($"login retry: memory at {where}: pictures {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TextureMemUsed) >> 20} MB, buffers {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.BufferMemUsed) >> 20} MB, code {own >> 20} MB");
    }

    /// <summary>After a refusal: the box is up, the flow stays on the login, and the box is answered (OK).</summary>
    async System.Threading.Tasks.Task<bool> AnswerRefusal()
    {
        var r = Net.LiveSession.Instance?.LastLoginRefusal;
        if (r == null) { Fail("the login failed without a refusal (no server answer)"); return false; }
        GD.Print($"login retry: refused, state {r.State} ({r.Message})");
        if (!await Until(() => !Ms2.Ui.Hud.MessageBoxQueue.IsIdle, 120)) Fail("no box for the refusal");
        if (Flow.Current != GameFlow.State.Login) Fail($"the flow left the login: {Flow.Current}");
        await Frames(30);
        Key(Godot.Key.Enter);   // the box's OK, as a player answers it
        if (!await Until(() => Ms2.Ui.Hud.MessageBoxQueue.IsIdle, 60)) { GD.Print("login retry: NOTE Enter did not answer the box; closed with OK"); Ms2.Ui.Hud.MessageBoxQueue.Clear(0); }
        await Frames(30);
        if (TouchDisplay.TestDevice && (GetTree().CurrentScene as LoginScene)?.Controller.Native is { } phone && (phone.Id.Focused || phone.Password.Focused))
            Fail("a line has the keys on a phone before a finger touched it");
        // what was written last has the keys again, and what is typed next takes its place
        if ((GetTree().CurrentScene as LoginScene)?.Controller.Native?.Password is Ms2.Ui.Hud.NativeTextField line
            && !(line.Focused && line.Selected.From == 0 && line.Selected.To == line.Text.Length))
            Fail($"after the box the password has the keys: {line.Focused}, chosen {line.Selected.From} to {line.Selected.To}");
        if (shotDir != null && GetTree().CurrentScene is LoginScene s)
        {
            GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(shotDir, $"answered{logins}.png"));
            var sh = s.Scene.Host;
            var dh = s.Controller.Host;
            GD.Print($"login retry: shot answered{logins}.png: the box answered, scene alpha {sh?.Get(sh.Entity, "alpha")}, dialog {dh?.Get(dh.Entity, "currentLabel")} mouse {dh?.Get(dh.Entity, "mouseChildren")}");
        }
        return true;
    }

    public override async void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "--case") mode = args[i + 1];
            if (args[i] == "--tries") int.TryParse(args[i + 1], out tries);
            if (args[i] == "--stay") int.TryParse(args[i + 1], out stay);
            if (args[i] == "--fade-shots") { shotDir = args[i + 1]; DirAccess.MakeDirRecursiveAbsolute(shotDir); }
        }
        var acct = (System.Environment.GetEnvironmentVariable("MS2_RETRY_ACCOUNT") ?? "").Split(':', 2);
        user = acct[0]; pass = acct.Length > 1 ? acct[1] : "";
        if (!await Until(() => Flow?.Current == GameFlow.State.Login && GetTree().CurrentScene is LoginScene, 3000)) { Done("no login scene"); return; }
        // over the size of the options file, which the start applies
        var size = (MailWindowCheck.Arg("--size") ?? "1280x720").Split('x');
        var asked = new Vector2I(int.Parse(size[0]), int.Parse(size[1]));
        ScreenMode.ApplyRequest(new Ms2.Formats.Options.WindowRequest(false, false, asked.X, asked.Y));
        await Frames(120);
        if (GetViewport().GetTexture().GetSize() != asked) Fail($"the picture has {GetViewport().GetTexture().GetSize()}, not {asked}");
        switch (mode)
        {
            case "password":
                if (await TryLogin(pass + "x")) { Done("the wrong password logged in"); return; }
                if (!await AnswerRefusal()) { Done(null); return; }
                if (!await TryLogin(pass)) { Done("the second try with the right password did not reach character select"); return; }
                GD.Print("login retry: the second try reached character select");
                break;
            case "hold":
                if (!await IntoTheGame()) return;
                if (stay > 0)
                {
                    // the account stays in the game while another client logs in with it
                    GD.Print($"login retry: in the game, staying {stay} s");
                    await ToSignal(GetTree().CreateTimer(stay), SceneTreeTimer.SignalName.Timeout);
                    GD.Print($"login retry: still running after {stay} s (flow {Flow.Current})");
                    break;
                }
                GD.Print("login retry: in the game, the process ends without a quit");
                OS.Kill(OS.GetProcessId());
                return;
            case "again":
                if (!await TryLogin(pass)) { Done("the login did not reach character select"); return; }
                if (!await Until(() => GetTree().CurrentScene is CharacterListScene { ListReady: true }, 1800)) { Done("character select never took input"); return; }
                GameFlow.ReturnToLogin();
                if (!await LoginScreenAgain("logout")) return;
                if (!await TryLogin(pass)) { Done("the login after the way back did not reach character select"); return; }
                GD.Print("login retry: the second login reached character select");
                break;
            case "kicked":
                if (!await IntoTheGame()) return;
                GD.Print("login retry: in the game, waiting for the other login");
                if (!await Until(() => Flow.Current == GameFlow.State.Login || !Ms2.Ui.Hud.MessageBoxQueue.IsIdle, (stay > 0 ? stay : 90) * 60)) { Done("the other login did not end the game"); return; }
                await Frames(30);
                Picture("kicked");
                if (Flow.Current != GameFlow.State.Login) { Key(Godot.Key.Enter); await Frames(60); }
                if (!await LoginScreenAgain("kick")) return;
                if (!await TryLogin(pass))
                {
                    // the other client holds the account now, and the server may say so
                    if (!await AnswerRefusal()) { Done(null); return; }
                    GD.Print("login retry: the login after the kick was answered");
                }
                else GD.Print("login retry: the login after the kick reached character select");
                break;
            case "already":
            {
                // each refusal's box stays up 15 s, then its OK; an AlreadyLogin box's OK logs in again by itself
                // (HandleAlreadyReconnectButton: ConnectToConfiguredServer), any other refusal is tried again with Enter
                bool reached = await TryLogin(pass);
                int refused = 0;
                while (!reached)
                {
                    if (++refused > tries) { Done($"no try of {tries} reached character select"); return; }
                    var state = Net.LiveSession.Instance?.LastLoginRefusal?.State ?? 0;
                    await ToSignal(GetTree().CreateTimer(15), SceneTreeTimer.SignalName.Timeout);
                    if (!await AnswerRefusal()) { Done(null); return; }
                    var live = Net.LiveSession.Instance;
                    if (state is 4 or 5)
                    {
                        if (!await Until(() => live.Busy || Flow.Current == GameFlow.State.Lobby, 300)) { Done("the AlreadyLogin box's OK did not log in again"); return; }
                        GD.Print("login retry: the box's OK logged in again");
                        await Until(() => !live.Busy, 1800);
                        reached = Flow.Current == GameFlow.State.Lobby || await Until(() => Flow.Current == GameFlow.State.Lobby, 60);
                    }
                    else reached = await TryLogin(pass);
                }
                GD.Print($"login retry: character select reached after {refused} refusal(s)");
                if (refused == 0) GD.Print("login retry: NOTE the server did not refuse the first try");
                break;
            }
            default: Done("unknown case " + mode); return;
        }
        Done(null);
    }

    async System.Threading.Tasks.Task<bool> IntoTheGame()
    {
        if (!await TryLogin(pass)) { Done("the login did not reach character select"); return false; }
        if (!await Until(() => GetTree().CurrentScene is CharacterListScene { ListReady: true }, 1800)) { Done("character select never took input"); return false; }
        await Frames(30);
        Key(Godot.Key.Enter);
        if (!await Until(() => Flow.Current == GameFlow.State.Game, 3600)) { Done("the game state was never reached"); return false; }
        await Frames(120);
        return true;
    }

    /// <summary>The login screen's next showing: its form is there and holds no password.</summary>
    async System.Threading.Tasks.Task<bool> LoginScreenAgain(string after)
    {
        if (!await Until(() => GetTree().CurrentScene is LoginScene { DialogOpen: true, Controller.Host.Entity: not null }, 1800)) { Done($"no login form after the {after}"); return false; }
        await Frames(150);
        Picture("after " + after);
        if (!Ms2.Ui.Hud.MessageBoxQueue.IsIdle) { Key(Godot.Key.Enter); await Until(() => Ms2.Ui.Hud.MessageBoxQueue.IsIdle, 60); await Frames(30); }
        if (((LoginScene)GetTree().CurrentScene).Controller.Password.Length > 0) Fail($"the form after the {after} holds a password");
        return true;
    }

    void Picture(string name)
    {
        if (shotDir != null) GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(shotDir, name.Replace(' ', '-') + ".png"));
    }

    void Done(string fail)
    {
        if (fail != null) Fail(fail);
        GD.Print($"login retry ({mode}): {(failures == 0 ? "ok" : "FAIL")}, {failures} failures");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }
}
