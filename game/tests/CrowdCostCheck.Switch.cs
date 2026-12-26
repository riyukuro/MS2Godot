using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Options;

namespace Ms2Godot.Tests;

/// <summary>The part of the crowd check that crosses the count: the materials of a crowd go to the shared tables and back
/// (<see cref="CrowdTables"/>) while it is drawn. MS2_DRAW_TABLES=2 MS2_CROWD_SWITCH=1, at least <see cref="CrowdSwitch.From"/> players.</summary>
public partial class CrowdCostCheck
{
    // a frame of the change may take this much longer than the dearest ordinary one: less than one frame at 60 a second
    const double SwitchMayTake = 12;
    // a frame that takes longer is printed with what the change did in it
    const double LongFrame = 20;

    /// <summary>A frame that took longer by the clock is printed too, whatever the program did in it: a wait for a lock costs no processor time.</summary>
    const double LongWait = 50;

    async Task Switch(string name, string state, Crowd c)
    {
        if (DrawTables.Mode != DrawTablesChoice.Mode.Crowds) { fails.Add("MS2_CROWD_SWITCH without MS2_DRAW_TABLES=2 and the patched engine"); return; }
        int cap = Engine.MaxFps;
        Engine.MaxFps = 0;
        double before = await Stretch(name, state, "none in the tables", c, null, 4);
        if (CrowdTables.Moved > 0) fails.Add($"{name} {state}: {CrowdTables.Moved} materials in the tables before the crowd counts");
        for (int turn = 0; turn < 2; turn++)
        {
            CrowdTables.Counts = true;
            // once, the field is left while a form is in the making: its hidden piece goes, and the change still comes to its end
            bool leave = turn == 0 && CrowdTables.Forms == 0, left = false;
            var quiet = Quiet(true);
            double there = await Stretch(name, state, $"to the tables {turn}", c, () =>
            {
                if (leave && !left && CrowdTables.HasPiece)
                {
                    CrowdTables.Leave();
                    left = true;
                    if (CrowdTables.HasPiece) fails.Add($"{name} {state}: a hidden piece stays when the field is left");
                }
                return quiet();
            }, 1);
            if (leave && !left) fails.Add($"{name} {state}: no form was in the making");
            double inside = await Stretch(name, state, "in the tables", c, null, 4);
            if (CrowdTables.Moved == 0) fails.Add($"{name} {state}: no material went to the tables");
            await SwitchedPictures(name, $"{state}-switch{turn}", c);
            CrowdTables.Counts = false;
            double again = await Stretch(name, state, $"back {turn}", c, Quiet(false), 1);
            double after = await Stretch(name, state, "none in the tables", c, null, 4);
            if (CrowdTables.Moved > 0) fails.Add($"{name} {state}: {CrowdTables.Moved} materials stay in the tables without a crowd");
            double usual = Math.Max(Math.Max(before, after), inside);
            if (Math.Max(there, again) > usual + SwitchMayTake) fails.Add(F($"{name} {state}: a frame of the change takes {Math.Max(there, again):F1} ms, the dearest other one {usual:F1}"));
        }
        Engine.MaxFps = cap;
    }

    [System.Runtime.InteropServices.DllImport("libc")] static extern int clock_gettime(int clock, [System.Runtime.InteropServices.Out] long[] at);

    /// <summary>What all threads of the program and the two of the picture have used so far in ms, and the garbage collections.</summary>
    static (double All, double Main, double Render, int Collections) Used()
    {
        static double Of(int tid) { string s = System.IO.File.ReadAllText($"/proc/self/task/{tid}/schedstat"); return long.Parse(s.AsSpan(0, s.IndexOf(' ')), System.Globalization.CultureInfo.InvariantCulture) / 1e6; }
        var all = new long[2];
        clock_gettime(2, all);   // seconds and nanoseconds of the program's processor time
        return (all[0] * 1e3 + all[1] / 1e6, Of(System.Environment.ProcessId), Of(Clock.RenderTid), GC.CollectionCount(2));
    }

    /// <summary>Whether the change is through: nothing waits, and no material has moved for longer than a body is looked at again.</summary>
    static Func<bool> Quiet(bool crowded)
    {
        int moved = -1;
        long since = 0;
        return () =>
        {
            if (CrowdTables.Moved != moved || CrowdTables.Waiting > 0 || CrowdTables.Crowded != crowded) { moved = CrowdTables.Moved; since = Stopwatch.GetTimestamp(); }
            return Stopwatch.GetElapsedTime(since).TotalSeconds > 2.5;
        };
    }

    /// <summary>Frames until <paramref name="done"/> (none: at once) and then for <paramref name="seconds"/> more; the dearest one in ms: how long it
    /// took without the time its two threads stood in the queue for a core, at most the processor time all threads of the program
    /// used in it. The rest is a wait for a core or a graphics card that other programs use too.</summary>
    async Task<double> Stretch(string name, string state, string what, Crowd c, Func<bool> done, double seconds)
    {
        var frames = new List<double>();
        var waits = new List<double>();
        long since = Stopwatch.GetTimestamp(), last = since;
        timedSteps = 0;
        double until = -1;
        while (true)
        {
            double at = Stopwatch.GetElapsedTime(since).TotalSeconds;
            if (until < 0 && (done == null || done())) until = at;
            if (until >= 0 && at > until + seconds) break;
            if (at > 60) { fails.Add($"{name} {state}: {what} does not come to an end ({CrowdTables.Moved} moved, {CrowdTables.Waiting} wait)"); break; }
            string doing = CrowdTables.Doing;
            var was = Used();
            double queued = Queued();
            await TimedStep(c, since);
            long now = Stopwatch.GetTimestamp();
            var used = Used();
            double took = (now - last) * 1000.0 / Stopwatch.Frequency;
            queued = Queued() - queued;
            frames.Add(Math.Min(took - queued, used.All - was.All));
            waits.Add(took - queued);
            last = now;
            if (frames[^1] > LongFrame || waits[^1] > LongWait) GD.Print(F($"crowd SWITCH [{name} {state}] {what}: a frame of {took:F1} ms, {queued:F1} of them queued for a core, after {at:F2} s: before {doing}; after {CrowdTables.Doing}; processor {used.All - was.All:F1} ms, main thread {used.Main - was.Main:F1}, render thread {used.Render - was.Render:F1}, {used.Collections - was.Collections} collections"));
        }
        var sorted = frames.OrderBy(x => x).ToList();
        GD.Print(F($"crowd SWITCH [{name} {state}] {what}: {frames.Count} frames, settled after {until:F2} s, median {sorted[sorted.Count / 2]:F2} p99 {sorted[sorted.Count * 99 / 100]:F2} dearest {string.Join(" ", sorted.TakeLast(5).Select(x => F($"{x:F1}")))} ms, by the clock {string.Join(" ", waits.OrderBy(x => x).TakeLast(3).Select(x => F($"{x:F1}")))}; {CrowdTables.Moved} materials in the tables, {CrowdTables.Forms} forms, load {Load()}"));
        return sorted[^1];
    }

    /// <summary>The crowd held still, as the change left it and with every material on its own again.</summary>
    async Task SwitchedPictures(string name, string state, Crowd c)
    {
        held = c;
        c.Still = true;
        Engine.TimeScale = 0;
        c.Layer.ProcessMode = ProcessModeEnum.Disabled;
        for (int i = 0; i < 4; i++) await Frame();
        var (over, calls, plainCalls) = SwitchedPicture(name, state);
        if (calls >= plainCalls) fails.Add($"{name} {state}: {calls} calls with the tables, {plainCalls} without");
        Judge(name, state, over, () => SwitchedPicture(name, state + "-ordered").Over);
        c.Layer.ProcessMode = ProcessModeEnum.Inherit;
        Engine.TimeScale = 1;
        c.Still = false;
        // every material moved at once for the picture: that is over before the next stretch
        for (int i = 0; i < 10; i++) await Frame();
    }

    /// <summary>One frame both ways: the pixels that differ and the draw calls with the tables and without.</summary>
    (int Over, double Calls, double Plain) SwitchedPicture(string name, string state)
    {
        using var tables = Held();
        double calls = Calls();
        CrowdTables.Show(false);
        using var plain = Held();
        double plainCalls = Calls();
        CrowdTables.Show(true);
        var (most, over) = Differ(tables, plain);
        GD.Print(F($"crowd SAME [{name} {state}] most {most} of 255, {over} pixels over {SameWithin}, {calls:F0} calls against {plainCalls:F0}"));
        if (Env("MS2_CROWD_SHOT", "") is { Length: > 0 } shot)
        {
            tables.SavePng($"{shot}-{name}-{state}-tables.png");
            plain.SavePng($"{shot}-{name}-{state}-plain.png");
        }
        return (over, calls, plainCalls);
    }
}
