using Godot;
using Ms2.Formats.Options;

namespace Ms2Godot.Tests;

/// <summary>
/// Check (res://tests/startup_display.tscn, on a display, in a user folder of its own): the first window of a run is the saved
/// one. Two runs share the user folder.
/// --set w1280x720 (window w, full screen f, full window m, of w x h): applies that mode, saves the options as the options
/// dialog does and quits; the save writes the startup window file the engine reads before it creates its window.
/// --verify w1280x720: the window the engine opened (the first script's reading of it, <see cref="StartupDisplay.First"/>) is that
/// mode and size, and is still the same window after the game's own startup apply (ScreenMode.ApplyAtStartup, which must not
/// change it). --shot file takes a whole-screen shot of the settled window. Quits 0 when the checks hold.
/// Both also check that the project names the startup file the game writes.
/// </summary>
public partial class StartupDisplayCheck : Node
{
    string set, verify, shot;
    int failures, frames;
    ulong due;

    public override void _Ready()
    {
        var a = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < a.Length; i++)
        {
            if (a[i] == "--set") set = a[i + 1];
            if (a[i] == "--verify") verify = a[i + 1];
            if (a[i] == "--shot") shot = a[i + 1];
        }
        if (set == null && verify == null) { Refuse("usage: -- --set w1280x720 (then, in the same user folder) --verify w1280x720 [--shot file]"); return; }
        // --set saves the options and the startup file of the user folder in use: never the developer's own
        if (set != null && string.IsNullOrEmpty(OS.GetEnvironment("XDG_DATA_HOME"))) { Refuse("--set needs a user folder of its own: set XDG_DATA_HOME"); return; }
        var named = (string)ProjectSettings.GetSetting("application/config/project_settings_override", "");
        if (named != StartupDisplay.File) Fail($"project names '{named}', the game writes '{StartupDisplay.File}'");
        if (set != null)
        {
            GameOptions.Load();
            ScreenMode.ApplyRequest(Parse(set));
            GameOptions.Save();
            GD.Print($"startup display: saved {set}, file {(System.IO.File.Exists(ProjectSettings.GlobalizePath(StartupDisplay.File)) ? "written" : "MISSING")}");
            if (!System.IO.File.Exists(ProjectSettings.GlobalizePath(StartupDisplay.File))) Fail("no startup file after the save");
            Finish();
            return;
        }
        // what the engine opened, then the game's own startup apply, as GameFlow does it
        var first = StartupDisplay.First ?? StartupDisplay.Read(GetWindow());
        GD.Print($"startup display: first frame {first}");
        var asked = Parse(verify);
        var (aw, ah) = ScreenMode.Modes.Available(asked.Width, asked.Height);   // the size a start uses for a stored one
        var want = asked with { Width = aw, Height = ah };
        var screen = DisplayServer.ScreenGetSize(DisplayServer.GetPrimaryScreen());
        var plan = ScreenModes.Plan(want, screen.X, screen.Y);
        if (want.Borderless)
        {
            if (first.Mode != Window.ModeEnum.Fullscreen && !OperatingSystem.IsWindows()) Fail($"first window is {first.Mode}, not full screen");
            if (first.Size != new Vector2I(plan.Width, plan.Height) && !OperatingSystem.IsWindows()) Fail($"first window is {first.Size}, not the screen {screen}");
        }
        else
        {
            if (first.Mode != Window.ModeEnum.Windowed || first.Borderless) Fail($"first window is {first.Mode} borderless {first.Borderless}, not a framed window");
            if (first.Size != new Vector2I(plan.Width, plan.Height)) Fail($"first window is {first.Size}, not {plan.Width}x{plan.Height}");
        }
        GameOptions.Load();
        ScreenMode.ApplyAtStartup();
        due = Time.GetTicksMsec() + 1500;
    }

    public override void _Process(double delta)
    {
        if (set != null || Time.GetTicksMsec() < due) return;
        var w = GetWindow();
        var first = StartupDisplay.First!.Value;
        GD.Print($"startup display: settled {w.Mode} borderless={w.Borderless} at {w.Position} size {w.Size}");
        if (w.Mode != first.Mode || w.Size != first.Size || w.Borderless != first.Borderless)
            Fail($"the startup apply changed the window: {first.Mode} {first.Size} -> {w.Mode} {w.Size}");
        if (shot != null && ++frames == 1) { OS.Execute("import", new[] { "-window", "root", shot }); }
        SetProcess(false);
        Finish();
    }

    static WindowRequest Parse(string t)
    {
        var d = t.Substring(1).Split('x');
        return new WindowRequest(t[0] == 'f', t[0] == 'm', int.Parse(d[0]), int.Parse(d[1]));
    }

    void Refuse(string why) { GD.Print("startup display: " + why); SetProcess(false); GetTree().Quit(1); }

    void Fail(string why) { failures++; GD.Print($"startup display: FAIL {why}"); }

    void Finish()
    {
        GD.Print($"startup display: {(failures == 0 ? "ok" : "FAIL")}, {failures} failures");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }
}
