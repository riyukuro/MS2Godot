using System.IO;
using Godot;
using Ms2.Formats.Options;
using Ms2.Ui;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Check (res://tests/quick_setup.tscn, on a display larger than 1024 x 768, in a user folder of its own, no data folder needed):
/// the display page of a first start's quick setup. It opens before the game has made its window from the options, with no
/// options file. The page shows the full window of the desktop's size that start is about to use; Next without a change saves
/// nothing, so the first start is still one; a window that is not kept goes back to that full window, on the screen and in the
/// saved file. Quits 0 when the checks hold.
/// </summary>
public partial class QuickSetupCheck : Node
{
    int failures;

    public override void _Ready() => Run();

    async void Run()
    {
        if (string.IsNullOrEmpty(OS.GetEnvironment("XDG_DATA_HOME"))) { End("needs a user folder of its own: set XDG_DATA_HOME"); return; }
        if (DisplayServer.GetName() == "headless") { End("needs a display"); return; }
        System.Environment.SetEnvironmentVariable("MS2_DATA", null);
        if (File.Exists(GameOptions.FilePath)) File.Delete(GameOptions.FilePath);
        GameOptions.Load();
        await Frames(3);
        var desk = DisplayServer.ScreenGetSize(ScreenMode.Screen);
        if (desk == new Vector2I(1024, 768)) { End("the screen is 1024 x 768, the default's size: nothing to tell apart"); return; }
        if (!GameOptions.FromDefault || ScreenMode.Current != null) { End("not a first start"); return; }

        var q = QuickSetup.Open();
        await Frames(3);
        var g = GameOptions.Current.GraphicOption;
        Want("the option", (g.ScreenMode, g.Width, g.Height), (2, desk.X, desk.Y));
        Want("the mode shown", q.Picked("Mode"), QuickSetupPlan.IndexOfScreenMode(2, false));
        var shown = QuickSetupPlan.Sizes(ScreenMode.Modes.Modes)[q.Picked("Size")];
        Want("the size shown", (shown.Width, shown.Height), (desk.X, desk.Y));
        q.PressNext();
        await Frames(2);
        Want("the page after Next without a change", (q.Page, q.AskingKeep), (1, false));
        Want("still a first start", (GameOptions.FromDefault, File.Exists(GameOptions.FilePath)), (true, false));

        q.PressBack();
        q.Pick("Mode", QuickSetupPlan.IndexOfScreenMode(1, false));
        q.PressNext();
        await Frames(10);
        Want("a window asks to be kept", q.AskingKeep, true);
        Want("the window", ScreenMode.Current is { } r ? ScreenModes.ModeOf(r) : -1, 1);
        q.RevertDisplay();
        await Frames(10);
        Want("put back", ScreenMode.Current, new WindowRequest(true, true, desk.X, desk.Y));
        Want("the window's size put back", GetWindow().Size, desk);
        Want("the option put back", (g.ScreenMode, g.Width, g.Height), (2, desk.X, desk.Y));
        GameOptions.Load();
        g = GameOptions.Current.GraphicOption;
        Want("the saved file", (GameOptions.FromDefault, g.ScreenMode, g.Width, g.Height), (false, 2, desk.X, desk.Y));
        End(null);
    }

    void Want<T>(string what, T got, T want)
    {
        if (System.Collections.Generic.EqualityComparer<T>.Default.Equals(got, want)) { GD.Print($"quick setup: {what}: {got}"); return; }
        failures++;
        GD.PrintErr($"FAIL {what}: {got}, want {want}");
    }

    async System.Threading.Tasks.Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    void End(string refused)
    {
        if (refused != null) { failures++; GD.PrintErr("FAIL " + refused); }
        GD.Print(failures == 0 ? "quick setup check: OK" : $"quick setup check: {failures} failed");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }
}
