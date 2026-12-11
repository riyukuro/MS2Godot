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
        GcRecorder.Start();                                             // diagnostic, off unless MS2_GCLOG is set
        if (MemProbe.Enabled) AddChild(new MemProbe());                 // diagnostic, off unless MS2_MEMPROBE is set
    }

    /// <summary>The shaders' TIME as the main thread sees it: the scaled process steps summed from start-up and wrapped at the
    /// one-hour rollover (rendering/limits/time/time_rollover_secs' default), as the renderer sums the same step per drawn
    /// frame (RendererCompositorRD::begin_frame) and the field shaders run their controllers on it (field_uv's anim_time).
    /// A frame the engine skips drawing (a minimised window) moves TIME no further, so the two can part by those frames.</summary>
    public static float ShaderTime => (float)shaderTime;
    static double shaderTime;

    public override void _Process(double delta)
    {
        shaderTime = (shaderTime + delta) % ModelBuilder.TimeRollover;
        FrameRateMeter.Process.Tick(Time.GetTicksUsec() / 1_000_000.0);
        GcRecorder.Tick();
    }
}
