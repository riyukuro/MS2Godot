using System.Diagnostics;
using Godot;

namespace Ms2Godot.Net;

/// <summary>
/// The main thread's time this frame gave to what comes into play: players dressed, clothes changed, mounts got on, npc bodies built,
/// effects made ahead of their first play. They share one budget, <see cref="FrameMs"/>: what one of them used, the others leave to
/// later frames, so that ten players, their pets and their effects do not each take a share of the same frame. Main thread.
/// </summary>
static class ArrivalTime
{
    /// <summary>The share of one frame, in ms. Each of them still makes one step in its turn, so none waits for ever.</summary>
    public const double FrameMs = 3;

    /// <summary>Players whose files are here wait for their bodies: they come before what nobody sees yet (<see cref="EffectPreload"/>).</summary>
    public static bool PlayersWait;

    static ulong frame;
    static double ms;

    /// <summary>What this frame gave so far, in ms.</summary>
    public static double Ms { get { Turn(); return ms; } }

    /// <summary>The time since <paramref name="since"/> (a Stopwatch timestamp) went to it.</summary>
    public static void Add(long since) { Turn(); ms += Stopwatch.GetElapsedTime(since).TotalMilliseconds; }

    static void Turn()
    {
        ulong now = Engine.GetProcessFrames();
        if (now != frame) { frame = now; ms = 0; }
    }
}
