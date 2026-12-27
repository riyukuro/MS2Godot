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
        if (MemProbe.Enabled) AddChild(new MemProbe());                 // diagnostic, off unless MS2_MEMPROBE is set
    }

    // here and not in a scene's own node, so the start page and every scene have it
    public override void _Notification(int what)
    {
        if (what is (int)NotificationApplicationFocusIn or (int)NotificationApplicationFocusOut
            or (int)NotificationWMWindowFocusIn or (int)NotificationWMWindowFocusOut) ScreenMode.FollowFocus();
    }

    /// <summary>The scene time the field and character shaders run their controllers on: the client's game clock
    /// (<see cref="SceneClock"/>), the scaled process steps summed from start-up, each cut to 0.25 s and never wrapped, handed
    /// to the shaders as the ms2_scene_time global every process frame, as a float as the client's scene update reads it.
    /// The shaders read it instead of TIME, which moves only on frames the renderer draws (a minimised window draws none),
    /// so the C# side reading this value (the traced signal lamps) stays in phase with the lens it follows.</summary>
    public static float ShaderTime => (float)shaderTime;
    static double shaderTime;
    /// <summary>About the renderer's own time, which animation slices run on: the whole length of every frame, where the process
    /// step is cut after a long one. It is for where a slice begins; the renderer counts drawn frames only and starts again after the project's rollover time.</summary>
    public static double RenderTime { get; private set; }
    static readonly double rollover = (double)ProjectSettings.GetSetting("rendering/limits/time/time_rollover_secs", 3600.0);
    double ticked = -1;
    static readonly StringName SceneTime = "ms2_scene_time";

    public override void _Process(double delta)
    {
        double now = Time.GetTicksUsec() / 1_000_000.0;
        RenderTime = (RenderTime + (ticked < 0 ? delta : (now - ticked) * Engine.TimeScale)) % rollover;
        ticked = now;
        ScreenMode.FollowSize();
        shaderTime = SceneClock.Advance(shaderTime, delta);
        RenderingServer.GlobalShaderParameterSet(SceneTime, (float)shaderTime);
        FrameRateMeter.Process.Tick(now);
        GcRecorder.Tick();
    }
}
