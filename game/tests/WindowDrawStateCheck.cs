using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Check (res://tests/window_draw_state.tscn, on an X11 display with a window manager) of DisplayServer.WindowCanDraw, which the
/// engine asks twice a frame: with engine patch 0087 it keeps the window's last known state and asks the X server only after the state changed.
/// Through minimise, restore, full screen and maximise the answer is, at the end of every frame's wait, what the window's mode
/// (asked of the X server) says, and a still window writes nothing to the X server for it. MS2_WINDOW_SECONDS: afterwards the
/// comparison goes on that long, for changes from outside (another program minimises it, another desktop). Quits with 0 when it
/// holds, else 1; elsewhere it says so and quits with 0.
/// </summary>
public partial class WindowDrawStateCheck : Node
{
    readonly List<string> fails = new();
    int late, compared, hidden;

    public override void _Ready() => _ = Guarded();

    async Task Guarded()
    {
        if (DisplayServer.GetName() != "X11") { GD.Print("window draw state: no X11 window here, nothing checked"); GetTree().Quit(0); return; }
        try { await Run(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        foreach (var f in fails) GD.Print("window draw state: FAIL " + f);
        GD.Print($"window draw state: {(fails.Count == 0 ? "ok" : "FAIL")}, {compared} frames compared, {hidden} of them minimised");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

    /// <summary>The state may change between the two questions or an event be on its way: only the same difference in a third
    /// frame running is one.</summary>
    async Task Compare(int frames, string what)
    {
        for (int i = 0; i < frames; i++)
        {
            await Frame();
            bool can = DisplayServer.WindowCanDraw(), min = DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Minimized;
            compared++;
            if (min) hidden++;
            late = can == min ? late + 1 : 0;
            if (late == 3) fails.Add($"{what}: can draw {can}, minimised {min} for three frames");
        }
    }

    async Task To(Window.ModeEnum mode, string what)
    {
        GetWindow().Mode = mode;
        var want = (DisplayServer.WindowMode)mode;
        for (int i = 0; i < 120 && DisplayServer.WindowGetMode() != want; i++) await Compare(1, what);
        if (DisplayServer.WindowGetMode() != want) fails.Add($"{what}: the window manager did not do it, nothing is checked");
        await Compare(20, what);
    }

    async Task Run()
    {
        Engine.MaxFps = 60;
        await Compare(60, "opened");
        double still = await WritesPerFrame(120);
        GD.Print($"window draw state: {still:0.00} writes of the main thread a frame");
        if (still > 1) fails.Add($"{still:0.00} writes of the main thread a frame before a still window: the engine asks the X server for the state every frame (is patch 0087 in this build?)");
        await To(Window.ModeEnum.Minimized, "minimised");
        await To(Window.ModeEnum.Windowed, "restored");
        await To(Window.ModeEnum.Maximized, "maximised");
        await To(Window.ModeEnum.Minimized, "minimised from maximised");
        await To(Window.ModeEnum.Windowed, "restored again");
        await To(Window.ModeEnum.Fullscreen, "full screen");
        await To(Window.ModeEnum.Minimized, "minimised from full screen");
        await To(Window.ModeEnum.Fullscreen, "full screen again");
        await To(Window.ModeEnum.Windowed, "windowed");
        if (double.TryParse(System.Environment.GetEnvironmentVariable("MS2_WINDOW_SECONDS"), out double seconds))
        {
            GD.Print("window draw state: from outside");
            for (ulong end = Time.GetTicksMsec() + (ulong)(seconds * 1000); Time.GetTicksMsec() < end;) await Compare(1, "from outside");
        }
    }

    /// <summary>What the main thread writes to files and sockets a frame (the kernel's count): each question to the X server is one.</summary>
    async Task<double> WritesPerFrame(int frames)
    {
        long from = Writes();
        for (int i = 0; i < frames; i++) await Frame();
        return (Writes() - from) / (double)frames;
    }

    static long Writes()
    {
        foreach (var line in File.ReadAllLines("/proc/thread-self/io"))
            if (line.StartsWith("syscw: ", StringComparison.Ordinal)) return long.Parse(line.AsSpan(7));
        return 0;
    }
}
