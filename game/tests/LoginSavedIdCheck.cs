using Godot;
using Ms2Godot.Flow;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Live check on a login server (res://tests/login_saved_id.tscn, with the launcher's --ip and --port after `--`, and
/// --options-file for the run's own GameOption.xml): the login dialog's save id box across two starts.
/// MS2_RETRY_ACCOUNT=user:password is the account; --shot-dir DIR takes the picture of the dialog.
/// <list type="bullet">
/// <item>--case save: the id into the dialog's id field, the save id box (m_lock) on, a login to character select. The
/// options file then holds the id.</item>
/// <item>--case show: only looks at the dialog a start opens: prints the id field and the box. --expect ID (or --expect
/// empty) fails the run when the field differs, and the box must be on exactly when an id is expected.</item>
/// <item>--case unsave: the dialog opens with the id and the box on (as --case show), the box is turned off, a login to
/// character select. The options file then holds no id.</item>
/// </list>
/// Quits with 0 when the case holds, else 1.
/// </summary>
public partial class LoginSavedIdCheck : Node
{
    public override void _Ready()
    {
        GetTree().Root.Size = new Vector2I(1280, 720);
        // the --ip/--port server as the in-client launcher's pick, as LoginRetryCheck: the address alone starts the offline mode,
        // whose login stores no id
        var a = Net.LiveSession.LaunchArgs();
        if (a.Problem == null && a.HasAddress) Net.LiveSession.UseServer(a.Host, a.Port);
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new LoginSavedIdDriver());
        GameFlow.Start(GetTree());
    }
}

/// <summary>The check's driver, at the tree root so it outlives the scene changes.</summary>
public partial class LoginSavedIdDriver : Node
{
    string mode = "show", expect, shotDir, user = "", pass = "";
    int failures;

    void Fail(string what) { failures++; GD.Print("login saved id: FAIL " + what); }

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

    static bool LockOn(Ms2.Ui.LoginDialogController c) =>
        c.Native != null ? c.Native.SaveId : c.Host.Get(c.Host.Entity, "m_lock") is { } box && c.Host.Get(box, "selected") is true;

    static void SetLock(Ms2.Ui.LoginDialogController c, bool on)
    {
        if (c.Native != null) { if (c.Native.SaveId != on) c.Native.ToggleSaveId(); }
        else if (c.Host.Get(c.Host.Entity, "m_lock") is { } box) c.Host.Set(box, "selected", on);
    }

    void Shot(string name)
    {
        if (shotDir == null || DisplayServer.GetName() == "headless") return;
        GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(shotDir, name));
    }

    async System.Threading.Tasks.Task<bool> Login()
    {
        Key(Godot.Key.Enter);
        var live = Net.LiveSession.Instance;
        if (live == null) { Fail("no live session (no --ip/--port after `--`)"); return false; }
        // the scene fades and the dialog pops down first; the login goes out at their end
        await Until(() => live.Busy || Flow.Current == GameFlow.State.Lobby, 300);
        await Until(() => !live.Busy, 1800);
        return Flow.Current == GameFlow.State.Lobby || await Until(() => Flow.Current == GameFlow.State.Lobby, 60);
    }

    public override async void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "--case") mode = args[i + 1];
            if (args[i] == "--expect") expect = args[i + 1];
            if (args[i] == "--shot-dir") shotDir = args[i + 1];
        }
        var acct = (System.Environment.GetEnvironmentVariable("MS2_RETRY_ACCOUNT") ?? "").Split(':', 2);
        user = acct[0]; pass = acct.Length > 1 ? acct[1] : "";
        if (!await Until(() => Flow?.Current == GameFlow.State.Login && GetTree().CurrentScene is LoginScene, 3000)) { Done("no login scene"); return; }
        if (!await Until(() => GetTree().CurrentScene is LoginScene s && s.Controller.Host?.Entity != null && Ms2.Ui.Hud.MessageBoxQueue.IsIdle, 1200)) { Done("the login dialog is not up"); return; }
        await Frames(90);
        var c = ((LoginScene)GetTree().CurrentScene).Controller;
        string id = c.Id;
        bool on = LockOn(c);
        GD.Print($"login saved id ({mode}): the dialog opened with id \"{id}\", save id box {(on ? "on" : "off")}");
        Shot($"{mode}_opened.png");
        switch (mode)
        {
            case "show":
                if (expect == null) break;
                bool want = expect != "empty";
                if (id != (want ? expect : "")) Fail($"the id field holds \"{id}\", expected \"{(want ? expect : "")}\"");
                if (on != want) Fail($"the save id box is {(on ? "on" : "off")}, expected {(want ? "on" : "off")}");
                break;
            case "save":
                if (c.Host.Get(c.Host.Entity, "m_inputID") is { } input) c.Host.Set(input, "text", user);
                SetLock(c, true);
                await Frames(30);
                if (!LockOn(c)) Fail("the save id box did not turn on");
                Shot("save_typed.png");   // before the password goes in: the field shows it as typed
                if (c.Host.Get(c.Host.Entity, "m_inputPW") is { } pw) c.Host.Set(pw, "text", pass);
                if (!await Login()) Fail("the login did not reach character select");
                break;
            case "unsave":
                if (id != user || !on) Fail($"the dialog did not open with the stored id and the box on (id \"{id}\", box {(on ? "on" : "off")})");
                SetLock(c, false);
                await Frames(30);
                if (LockOn(c)) Fail("the save id box did not turn off");
                Shot("unsave_unchecked.png");
                if (c.Host.Get(c.Host.Entity, "m_inputPW") is { } pw2) c.Host.Set(pw2, "text", pass);
                if (!await Login()) Fail("the login did not reach character select");
                break;
            default: Done("unknown case " + mode); return;
        }
        Done(null);
    }

    void Done(string fail)
    {
        if (fail != null) Fail(fail);
        GD.Print($"login saved id ({mode}): {(failures == 0 ? "ok" : "FAIL")}, {failures} failures");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }
}
