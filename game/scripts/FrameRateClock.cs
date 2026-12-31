using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot;

/// <summary>
/// Ticks the process frame rate meter (<see cref="FrameRateMeter.Process"/>) every frame from start-up (autoload), as
/// CMainSystem::OnTick counts frames whatever the scene (mainsystem.cpp:540-561). It lives across scene changes, so the
/// frame rate dialog opened at game entry shows the rate already counted at login and through the load. It runs while
/// paused and first in the frame, before the scene reads the rate.
/// </summary>
public partial class FrameRateClock : Node
{
    public override void _Ready()
    {
        UiCode.ApplyGcLatency();                                        // first, before the game allocates much
        GD.Print(StartupDisplay.Read(GetWindow()));               // the window the engine opened, before anything changed it
        ScreenMode.FirstWindow();
        ProcessMode = ProcessModeEnum.Always;
        ProcessPriority = int.MinValue;
        if (StallRecorder.Enabled) AddChild(new StallRecorder());     // diagnostic, off unless MS2_STALL is set
        if (FirstUseCensus.Enabled) AddChild(new FirstUseCensus());     // diagnostic, off unless MS2_FIRSTUSE is set
        if (OperatingSystem.IsWindows() && DisplayServer.GetName() != "headless")
        {
            var screens = new Godot.Timer { WaitTime = 1, Autostart = true, IgnoreTimeScale = true };
            screens.Timeout += ScreenMode.FollowScreen;                 // nothing else tells the game that a monitor changed
            AddChild(screens);
        }
        GcRecorder.Start();                                             // diagnostic, off unless MS2_GCLOG is set
        if (TestHooks.Env(Hook.LOADTRACE) is { Length: > 0 } trace) Ms2.Formats.Cache.LoadTrace.Start(trace);   // diagnostic, off unless MS2_LOADTRACE is set
        if (SpeedProbe.Enabled) AddChild(new SpeedProbe());             // diagnostic, off unless MS2_SPEEDPROBE is set
        if (MemProbe.Enabled) AddChild(new MemProbe());                 // diagnostic, off unless MS2_MEMPROBE is set
    }

    // here and not in a scene's own node, so the start page and every scene have it
    public override void _Notification(int what)
    {
        bool comes = what is (int)NotificationApplicationFocusIn or (int)NotificationWMWindowFocusIn;
        if (!comes && what is not ((int)NotificationApplicationFocusOut or (int)NotificationWMWindowFocusOut)) return;
        StuckKeys.FocusChanged();
        ExclusiveScreen.Changes(comes);
        ScreenMode.FollowFocus();
    }

    /// <summary>The scene time the field and character shaders run their controllers on: the client's game clock
    /// (<see cref="SceneClock"/>), the scaled process steps summed from start-up, each cut to 0.25 s and never wrapped, handed
    /// to the shaders as the ms2_scene_time global every process frame, as a float as the client's scene update reads it.
    /// The shaders read it instead of TIME, which moves only on frames the renderer draws (a minimised window draws none),
    /// so the C# side reading this value (the traced signal lamps) stays in phase with the lens it follows.</summary>
    public static float ShaderTime => (float)shaderTime;
    static double shaderTime;
    /// <summary>The time the renderer plays the slices of a canvas item at, for what begins now: given as their offset. It has the
    /// whole length of every frame it draws, where the process step is cut after a long one; a minimised window draws none, and its
    /// clock stands. It starts again after the project's rollover time.</summary>
    public static double RenderTime { get; private set; }
    static readonly double rollover = (double)ProjectSettings.GetSetting("rendering/limits/time/time_rollover_secs", 3600.0);
    double ticked = -1;
    const double CutStep = 0.1;     // the engine gives the scene no more than its eight physics steps, 0.13 s
    static readonly StringName SceneTime = "ms2_scene_time";

    public override void _Process(double delta)
    {
        StuckKeys.Frame();
        double now = Time.GetTicksUsec() / 1_000_000.0;
        // a short step is the renderer's own too, and the only right one in a run with a fixed frame rate
        double step = ticked < 0 || delta < CutStep ? delta : Math.Max(delta, (now - ticked) * Engine.TimeScale);
        if (DisplayServer.WindowCanDraw()) RenderTime = (RenderTime + step) % rollover;
        ticked = now;
        ScreenMode.FollowSize();
        ExclusiveScreen.Drawn();
        shaderTime = SceneClock.Advance(shaderTime, delta);
        RenderingServer.GlobalShaderParameterSet(SceneTime, (float)shaderTime);
        FrameRateMeter.Process.Tick(now);
        GcRecorder.Tick();
    }
}
