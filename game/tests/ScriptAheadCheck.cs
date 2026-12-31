using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/script_ahead.tscn, no game data) that a fight's classes are read once: after
/// <see cref="ScriptsAhead.Steps"/> an object of a class none of whose objects is left makes the engine read nothing again (the
/// bytes a first object allocates; without the kept scripts 12 to 140 KB each time). Prints what the steps cost.
/// Quits with 0 when it holds, else 1.
/// </summary>
public partial class ScriptAheadCheck : Node
{
    static string F(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    public override void _Ready()
    {
        var fails = new List<string>();
        var classes = new (string Name, Func<GodotObject> Make)[]
        {
            ("bone node", static () => new Net.EffectBoneNode3D()), ("dummy node", static () => new Net.EffectDummyNode3D()),
            ("separate node", static () => new Ui.SeparateNode3D()), ("effect pool", static () => new Net.EffectPool()),
        };
        bool off = System.Environment.GetEnvironmentVariable("MS2_SCRIPTS_AHEAD") == "0";   // the cost without them
        long t0 = Stopwatch.GetTimestamp(), b0 = GC.GetAllocatedBytesForCurrentThread();
        int steps = 0;
        double worst = 0;
        long last = t0;
        if (!off)
            foreach (var _ in ScriptsAhead.Steps(false))
            {
                steps++;
                worst = Math.Max(worst, Stopwatch.GetElapsedTime(last).TotalMilliseconds);
                last = Stopwatch.GetTimestamp();
            }
        GD.Print(F($"scripts ahead: {steps} steps, {ScriptsAhead.Kept.Count} kept, {Stopwatch.GetElapsedTime(t0).TotalMilliseconds:0} ms, the longest {worst:0.0} ms, {(GC.GetAllocatedBytesForCurrentThread() - b0) / 1024} KB"));
        for (int round = 0; round < 3; round++)
            foreach (var (name, make) in classes)
            {
                long t = Stopwatch.GetTimestamp(), b = GC.GetAllocatedBytesForCurrentThread();
                var o = make();
                long bytes = GC.GetAllocatedBytesForCurrentThread() - b;
                double ms = Stopwatch.GetElapsedTime(t).TotalMilliseconds;
                if (o is Node n) n.Free(); else o.Dispose();
                GD.Print(F($"  round {round} {name}: {ms:0.000} ms, {bytes} B"));
                if (round > 0 && bytes > 4096) fails.Add($"round {round}: a {name} read its class again ({bytes} B)");
            }
        if (!off && ScriptsAhead.Kept.Count != steps) fails.Add($"{steps} steps kept {ScriptsAhead.Kept.Count} scripts");
        foreach (string f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "script ahead: ALL OK" : $"script ahead: {fails.Count} FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
