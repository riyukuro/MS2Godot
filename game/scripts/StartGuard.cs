using System;
using System.Runtime.InteropServices;
using Godot;
using Ms2.Ui;

namespace Ms2Godot;

/// <summary>
/// Android: the engine notes each start until the game says that it is up, and leaves the code compiled ahead of time out after a
/// start that did not get there (project setting dotnet/android/guard_compiled_code, godot_mono_start_finished). A build whose compiled
/// code is broken would else die at every start, before the launcher can offer the version that corrects it. This is the net under a
/// crash, not its end: a start that goes without the compiled code says so in the log, and the bug report names it from then on
/// (<see cref="FailedStarts"/>).
/// </summary>
static class StartGuard
{
    [DllImport("godot_android", EntryPoint = "godot_mono_start_finished")]
    static extern void Finished();

    /// <summary>The failed starts in a row that this start leaves the compiled code out for, 0 when it has it.</summary>
    [DllImport("godot_android", EntryPoint = "godot_mono_failed_starts")]
    static extern int Failed();

    static bool said = !OperatingSystem.IsAndroid();

    /// <summary>Early in the start, so that one that dies again has told it before.</summary>
    public static void Begin()
    {
        if (!OperatingSystem.IsAndroid()) return;
        try { Tell(Failed(), ProjectSettings.GlobalizePath("user://")); }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException) { }     // an engine without the note
    }

    /// <summary>One line in the log and the same text kept in <paramref name="dir"/> for the bug report; nothing for a start that has its code.</summary>
    internal static void Tell(int failed, string dir)
    {
        if (failed <= 0) return;
        string text = FailedStarts.Text(failed, CrashReport.BuildCommit, OS.GetModelName(), OS.GetName() + " " + OS.GetVersion(), DateTime.UtcNow);
        GD.Print("failed starts: " + text);
        FailedStarts.Keep(dir, text);
    }

    /// <summary>The first page is there, or one that waits for the player: up once it was drawn. Every call after the first does nothing.</summary>
    public static void PageShown(SceneTree tree)
    {
        if (!said) DrawnFrame.After(tree, _ => Up());
    }

    static void Up()
    {
        if (said) return;
        said = true;
        try { Finished(); }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException) { }     // an engine without the note
    }
}
