using System;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// Waits of the scripted live drives (MS2_LIVE_AUTO, the proof runs, the launcher shots). The drives were written with frame
/// counts that assume one frame per 1/60 s, which holds with vsync on; with the saved vsync off (applied at startup) frames
/// run uncapped and a count of 600 frames gave up in well under a second, before the server had answered. Every wait here is
/// bounded in wall-clock time, so a drive behaves the same at any frame rate.
/// </summary>
public static class LiveWait
{
    /// <summary>The frame rate the drives' frame counts were written for: n frames are n / this seconds.</summary>
    public const double ReferenceFps = 60;

    static ulong Ms(int frames) => (ulong)Math.Ceiling(frames * 1000.0 / ReferenceFps);

    /// <summary>One frame (SceneTree.process_frame).</summary>
    public static async Task Frame(SceneTree tree) => await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);

    /// <summary>A settle of <paramref name="n"/> frames that also lasts at least n / <see cref="ReferenceFps"/> seconds: at a higher
    /// frame rate the frames are added until that much wall-clock time has passed (the physics tick and the server answers run in time).</summary>
    public static async Task Frames(SceneTree tree, int n)
    {
        ulong until = Time.GetTicksMsec() + Ms(n);
        for (int i = 0; i < n; i++) await Frame(tree);
        while (Time.GetTicksMsec() < until) await Frame(tree);
    }

    /// <summary>Waits until <paramref name="done"/> holds, at most <paramref name="maxFrames"/> / <see cref="ReferenceFps"/> seconds
    /// of wall-clock time; checked once a frame. Returns whether it held.</summary>
    public static async Task<bool> Until(SceneTree tree, Func<bool> done, int maxFrames)
    {
        ulong until = Time.GetTicksMsec() + Ms(maxFrames);
        while (!done())
        {
            if (Time.GetTicksMsec() >= until) return false;
            await Frame(tree);
        }
        return true;
    }
}
