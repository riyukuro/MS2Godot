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
/// Under the editor binary (godot-mono, every development run) the project reads no startup file and the game writes none
/// (project.godot's project_settings_override.editor is empty): --set then plants the file an exported run would have written, and
/// --verify checks that the first window is not the one the planted file asks for (use a full screen: the run's --resolution fixes a size). Only an exported build proves the file's own effect.
/// --editor-run w1024x768 (editor binary, run with -- --options-file of a saved file holding that window, a --resolution of
/// another size, and no data folder so the setup screen stays): the engine's first window is not that one; the main scene
/// (res://setup.tscn, added under the root) makes it that window before the setup screen's first frame (GitHub issue #84),
/// it stays so once the window manager has settled, and the game's startup apply after the setup screen leaves it.
/// </summary>
public partial class StartupDisplayCheck : Node
{
    string set, verify, shot, editorRun;
    int failures, frames;
    ulong due;
    Node setup;

    public override void _Ready()
    {
        var a = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < a.Length; i++)
        {
            if (a[i] == "--set") set = a[i + 1];
            if (a[i] == "--verify") verify = a[i + 1];
            if (a[i] == "--shot") shot = a[i + 1];
            if (a[i] == "--editor-run") editorRun = a[i + 1];
        }
        if (editorRun != null) { EditorRun(); return; }
        if (set == null && verify == null) { Refuse("usage: -- --set w1280x720 (then, in the same user folder) --verify w1280x720 [--shot file]"); return; }
        // --set saves the options and the startup file of the user folder in use: never the developer's own
        if (set != null && string.IsNullOrEmpty(OS.GetEnvironment("XDG_DATA_HOME"))) { Refuse("--set needs a user folder of its own: set XDG_DATA_HOME"); return; }
        var editor = OS.HasFeature("editor");
        if (editor)
        {
            // the engine resolves the feature-tag key before the script can read the plain one, so the project text is the witness
            var project = Godot.FileAccess.GetFileAsString("res://project.godot");
            if (!project.Contains($"config/project_settings_override=\"{StartupDisplay.File}\"")) Fail($"project does not name '{StartupDisplay.File}'");
            if (!project.Contains("config/project_settings_override.editor=\"\"")) Fail("project does not switch the startup file off under the editor binary");
        }
        else
        {
            var named = (string)ProjectSettings.GetSetting("application/config/project_settings_override", "");
            if (named != StartupDisplay.File) Fail($"project names '{named}', the game writes '{StartupDisplay.File}'");
        }
        var path = ProjectSettings.GlobalizePath(StartupDisplay.File);
        if (set != null)
        {
            GameOptions.Load();
            ScreenMode.ApplyRequest(Parse(set));
            GameOptions.Save();
            var written = System.IO.File.Exists(path);
            GD.Print($"startup display: saved {set}, file {(written ? "written" : "not written")}{(editor ? " (editor binary)" : "")}");
            if (editor)
            {
                if (written) Fail("a run of the editor binary wrote the startup file");
                var primary = DisplayServer.ScreenGetSize(DisplayServer.GetPrimaryScreen());
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
                System.IO.File.WriteAllText(path, StartupDisplay.Text(GameOptions.Current.GraphicOption, primary.X, primary.Y));   // what an exported run writes
            }
            else if (!written) Fail("no startup file after the save");
            Finish();
            return;
        }
        // what the engine opened, then the game's own startup apply, as GameFlow does it
        var first = StartupDisplay.First ?? StartupDisplay.Read(GetWindow());
        GD.Print($"startup display: first frame {first}");
        var asked = Parse(verify);
        if (editor)
        {
            if (!System.IO.File.Exists(path)) Fail("the planted startup file is missing");
            // the run's own --resolution decides the size of a window, so the mode is what shows the file was read: a full screen
            // (or full window) the file asks for would make the first window another mode, a framed window's size would be the file's
            bool read = first.Mode != Window.ModeEnum.Windowed || first.Borderless || (!asked.Borderless && first.Size == new Vector2I(asked.Width, asked.Height));
            if (read) Fail($"the first window is {first.Mode} borderless {first.Borderless} {first.Size}, the planted file's: the editor binary read the startup file");
            Finish();
            return;
        }
        var (aw, ah) = ScreenMode.Modes.Available(asked.Width, asked.Height);   // the size a start uses for a stored one
        var want = asked with { Width = aw, Height = ah };
        var screen = DisplayServer.ScreenGetSize(DisplayServer.GetPrimaryScreen());
        var plan = ScreenModes.Plan(want, screen.X, screen.Y, OperatingSystem.IsWindows());
        if (want.Borderless)
        {
            // On Windows the window is a borderless one over the screen, which the engine there calls exclusive full screen by its size
            bool full = plan.WmFullscreen ? first.Mode == Window.ModeEnum.Fullscreen : first.Mode is Window.ModeEnum.Windowed or Window.ModeEnum.ExclusiveFullscreen;
            if (!full || !first.Borderless) Fail($"first window is {first.Mode} borderless {first.Borderless}, not full screen");
            if (first.Size != new Vector2I(plan.Width, plan.Height)) Fail($"first window is {first.Size}, not the screen {screen}");
        }
        else
        {
            if (first.Mode != Window.ModeEnum.Windowed || first.Borderless) Fail($"first window is {first.Mode} borderless {first.Borderless}, not a framed window");
            // a window as large as the screen may start fitted to the work area with its frame (ScreenModes.FitFramed)
            bool fitted = OperatingSystem.IsWindows() && first.Size.X <= plan.Width && first.Size.Y <= plan.Height && first.Size.Y > plan.Height * 3 / 4;
            if (first.Size != new Vector2I(plan.Width, plan.Height) && !fitted) Fail($"first window is {first.Size}, not {plan.Width}x{plan.Height}");
        }
        var opened = GetWindow().Position;
        GameOptions.Load();
        ScreenMode.ApplyAtStartup();
        // on Windows the file holds the place too: the game's own apply must not move or resize the window (no jump at start)
        if (OperatingSystem.IsWindows() && (GetWindow().Position != opened || GetWindow().Size != first.Size))
            Fail($"the startup apply moved the window: {opened} {first.Size} -> {GetWindow().Position} {GetWindow().Size}");
        due = Time.GetTicksMsec() + 1500;
    }

    /// <summary>--editor-run: the first window, then the main scene under the root (its _Ready applies the saved window).</summary>
    void EditorRun()
    {
        if (!OS.HasFeature("editor")) { Refuse("--editor-run needs the editor binary"); return; }
        if (Settings.Ready) { Refuse("--editor-run needs a run without a data folder (unset MS2_DATA, own XDG_DATA_HOME): the setup screen must stay"); return; }
        var first = StartupDisplay.First ?? StartupDisplay.Read(GetWindow());
        GD.Print($"startup display: first frame {first}");
        var asked = Parse(editorRun);
        if (asked.Borderless) { Refuse("--editor-run takes a framed window (w)"); return; }
        if (first.Size == new Vector2I(asked.Width, asked.Height)) { Refuse("the run's --resolution must differ from the saved window"); return; }
        setup = GD.Load<PackedScene>("res://setup.tscn").Instantiate();
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, setup);   // the root is still adding this scene
        CallDeferred(nameof(AfterSetupReady));
    }

    void AfterSetupReady()
    {
        if (!setup.IsInsideTree()) { CallDeferred(nameof(AfterSetupReady)); return; }
        Expect("the setup screen's _Ready");
        due = Time.GetTicksMsec() + 1500;
    }

    void Expect(string when)
    {
        var w = GetWindow();
        var asked = Parse(editorRun);
        var screen = DisplayServer.ScreenGetSize(DisplayServer.GetPrimaryScreen());
        var (aw, ah) = ScreenMode.Modes.Available(asked.Width, asked.Height);
        var plan = ScreenModes.Plan(asked with { Width = aw, Height = ah }, screen.X, screen.Y);
        GD.Print($"startup display: after {when}: {w.Mode} borderless={w.Borderless} at {w.Position} size {w.Size}");
        if (w.Mode != Window.ModeEnum.Windowed || w.Borderless) Fail($"after {when} the window is {w.Mode} borderless {w.Borderless}, not a framed window");
        // the width is the saved one; the height may be clamped to the work area less the frame (ScreenModes.FitFramed)
        if (w.Size.X != plan.Width || w.Size.Y > plan.Height) Fail($"after {when} the window is {w.Size}, not the saved {plan.Width}x{plan.Height}");
    }

    public override void _Process(double delta)
    {
        if (editorRun != null)
        {
            if (due == 0 || Time.GetTicksMsec() < due) return;
            Expect("the window manager settled");
            var before = GetWindow().Size;
            ScreenMode.ApplyAtStartup();   // GameFlow's, after the setup screen
            if (GetWindow().Size != before) Fail($"the game's startup apply changed the window: {before} -> {GetWindow().Size}");
            SetProcess(false);
            Finish();
            return;
        }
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
