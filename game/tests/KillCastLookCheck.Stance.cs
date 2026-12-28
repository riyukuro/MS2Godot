using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>The stance gauge beside its movie's, in the files that have one: coming, running down, at each step, with a new time and
/// going; and what a frame of it costs.</summary>
public partial class KillCastLookDriver
{
    MovieDialog StanceDialog => (MovieDialog)Get(hud, "stanceBar");

    /// <summary>One stance in both forms; ours first, then the movie with its loops run on until they stand as ours do.</summary>
    /// <param name="then">What happens to it, by the frame.</param>
    async Task Stance(string name, (int At, Action<StanceBarController> Do)[] then, int loops = 60, params int[] at)
    {
        if (!Asked("stance-" + name) || StanceDialog == null) return;
        foreach (int f in at)
        {
            void Play(bool classic)
            {
                hud.StanceBar.StopStance();
                Mode(classic);
                Step(60);
                int now = 0;
                foreach (var (when, what) in then)
                {
                    if (when > f) break;
                    Step(when - now);
                    now = when;
                    Begin(() => what(hud.StanceBar));
                }
                Step(Math.Max(1, f - now));
            }
            Play(false);
            using var ours = await Drawn(StanceDialog, NativeStanceBar.Room, 3);
            var bar = hud.StanceBar.Bar;
            string stands = $"frame {bar.Frame}, inner {bar.Inner}, fill {bar.Share * 184:0.##}";
            Play(true);
            // its own timelines stand, the loops inside them run on
            var main = (AsMovieClip)StanceDialog.Host.FindNamed("m_main");
            var mask = (AsDisplayObject)StanceDialog.Host.FindNamed("m_mask");
            Say($"stance-{name} {f}: ours {stands}; the movie {((AsMovieClip)StanceDialog.Host.Entity).currentFrame - 1}, {main.currentFrame - 1}, {190 - mask.x:0.##}");
            StanceDialog.Host.Invoke(StanceDialog.Host.Entity, "stop");
            StanceDialog.Host.Invoke(main, "stop");
            Image nearest = null;
            int least = int.MaxValue;
            byte[] want = ours.GetData();
            for (int i = 0; i < loops && least > 0; i++)
            {
                var movie = await Drawn(StanceDialog, NativeStanceBar.Room, i == 0 ? 3 : 1);
                var (apart, lines) = movie.GetSize() == ours.GetSize() ? Differ(movie.GetData(), want, null) : (int.MaxValue - 1, 0);
                if (apart + lines < least) { nearest?.Dispose(); (nearest, least) = (movie, apart + lines); }
                else movie.Dispose();
                StanceDialog.Player.Advance(Frame, 1);
            }
            Judge($"stance-{name}-{f:000}", nearest, ours, least > 0 && f > 4 && name != "stop");      // alike but for a glow too faint to tell where it ends
            nearest.Dispose();
        }
    }

    async Task Stances()
    {
        if (StanceDialog == null) { Say("these files have no stance gauge"); return; }
        (int, Action<StanceBarController>) start = (0, c => c.StartStance(4000, 4000));
        await Stance("start", [start], at: [2, 6, 12, 25, 60, 90, 239, 260]);
        await Stance("step2", [start, (30, c => c.UpdateStep(2))], 480, [31, 34, 36, 37, 38, 39, 41, 45, 60, 100, 200]);
        await Stance("step3", [start, (30, c => c.UpdateStep(3))], 480, [31, 35, 40, 50, 80, 150]);
        await Stance("time", [start, (60, c => c.UpdateTime(3000)), (90, c => c.UpdateTime(8000))], at: [65, 100, 330]);
        await Stance("stop", [start, (60, c => c.StopStance())], at: [62, 66, 70, 80, 95]);
        await StanceSwitch();
        await StanceCost();
    }

    async Task StanceSwitch()
    {
        if (!Asked("stance-switch")) return;
        Mode(false);
        Begin(() => hud.StanceBar.StartStance(8000, 10000));
        Step(60);
        hud.StanceBar.UpdateTime(6000);
        hud.StanceBar.UpdateStep(2);
        Step(60);
        foreach (bool classic in new[] { true, false })
        {
            Mode(classic);
            Step(30);
            double fill = classic ? (190 - ((AsDisplayObject)StanceDialog.Host.FindNamed("m_mask")).x) / 184 : hud.StanceBar.Bar.Share;
            bool second = classic ? ((AsDisplayObject)StanceDialog.Host.FindNamed("m_step2")).visible : hud.StanceBar.Bar.StepShown == 2;
            double left = classic ? 4.5 : 4;
            // full is the time the stance began with
            if (Math.Abs(fill - left / 8) > .01 || !second) Fail($"stance switch: {fill:0.000} of it filled with {left} of 8 s left, second step {second} (original {classic})");
        }
        hud.StanceBar.StopStance();
        Step(60);
        await Frames(3);
        if (StanceDialog.View.FindChild("StanceBar", true, false) is { } own && own.IsProcessing()) Fail("the ended gauge runs every frame");
    }

    async Task StanceCost()
    {
        if (!Asked("stance-cost")) return;
        Mode(false);
        Begin(() => hud.StanceBar.StartStance(60_000, 60_000));
        Step(120);
        await Frames(5);
        var canvas = StanceDialog.View.FindChild("StanceBar", true, false);
        if (canvas == null) { Fail("the gauge's own canvas is not there"); return; }
        foreach (string what in new[] { "warming up", "running", "at rest" })
        {
            if (what == "at rest") { hud.StanceBar.StopStance(); Step(60); await Frames(3); }
            long b0 = GC.GetAllocatedBytesForCurrentThread(), t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int i = 0; i < 300; i++)
            {
                tick += Frame;
                hud.StanceBar.Process();
                if (canvas.IsProcessing()) canvas._Process(Frame / 1000);
            }
            double us = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMicroseconds / 300;
            long bytes = (GC.GetAllocatedBytesForCurrentThread() - b0) / 300;
            Say($"stance {what}: {us:0.0} us and {bytes} bytes a frame");
            if (what != "warming up" && bytes > 0) Fail($"stance {what}: {bytes} bytes a frame");
        }
    }
}
