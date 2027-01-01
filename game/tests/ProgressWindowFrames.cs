using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>--frames N [--seconds S]: whole frames as fast as they come, with the window closed, with ours and with the movie in turn N times.
/// The name "rank" is the effect of a new job rank, which is no window.</summary>
public partial class ProgressDriver
{
    enum Form { Closed, Ours, Movie }
    const string Rank = "rank";
    /// <summary>The seconds after the opening that are told apart: the window makes what it needs in them.</summary>
    const double Begins = 1;
    static readonly string[] Figures = ["average", "median", "worst 1%", "worst 0.1%"];

    internal async Task WholeFrames(string[] names, int turns)
    {
        double seconds = double.Parse(ProgressWindowCheck.Arg("--seconds") ?? "4", System.Globalization.CultureInfo.InvariantCulture);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Engine.MaxFps = 0;
        var screen = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(screen, true);
        foreach (string name in names)
        {
            (it, windowName) = (name == Rank ? null : CaseOf(name), name);
            if (it != null) { it.D = this; it.Prepare(); }
            var all = Enum.GetValues<Form>().ToDictionary(f => f, _ => new List<double[]>());
            await FramesOf(Form.Ours, screen, 1);        // the files come from the disk once
            await FramesOf(Form.Movie, screen, 1);
            for (int turn = 0; turn < turns; turn++)
                for (int k = 0; k < all.Count; k++)
                {
                    var form = (Form)((k + turn) % all.Count);
                    all[form].Add(await FramesOf(form, screen, seconds));
                }
            foreach (var (form, runs) in all)
            {
                string Mid(int i, string how = "0.000")
                {
                    var of = runs.Select(r => r[i]).Order().ToArray();
                    return of[of.Length / 2].ToString(how, System.Globalization.CultureInfo.InvariantCulture)
                        + $" ({of[0].ToString(how, System.Globalization.CultureInfo.InvariantCulture)}-{of[^1].ToString(how, System.Globalization.CultureInfo.InvariantCulture)})";
                }
                GD.Print($"frames of {name} {form} x{turns}: ms " + string.Join(", ", Figures.Select((t, i) => $"{t} {Mid(i)}"))
                    + $"; the first second's longest {Mid(4)}; renderer {Mid(5)}, card {Mid(6)}; draw calls {Mid(7, "0")}, frames {Mid(8, "0")}");
            }
            it?.PutBack();
        }
    }

    const int AskEvery = 40;

    async Task<double[]> FramesOf(Form form, Rid screen, double seconds)
    {
        Settings.OriginalInventory = form == Form.Movie;
        await Seconds(0.3);
        GC.Collect();
        await Seconds(0.2);
        List<double> first = new(1 << 14), rest = new(1 << 16), cpu = new(1 << 12), gpu = new(1 << 12);
        int sinceAsked = 0;
        double clock = 0, calls = 0;
        bool begun = false;
        long last = Stopwatch.GetTimestamp();
        if (form != Form.Closed) { if (it != null) it.Open(); else Call("AskChangeJobEffect", 101); }
        while (clock < Begins + seconds)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            long at = Stopwatch.GetTimestamp();
            double ms = Stopwatch.GetElapsedTime(last, at).TotalMilliseconds;
            last = at;
            clock += ms / 1000;
            if (clock < Begins) { first.Add(ms); continue; }
            if (!begun)
            {
                begun = true;
                if (form != Form.Closed) { Check(it?.IsOpen ?? Field<object>("changeJobEffect") != null, $"{windowName}: {form} is open"); it?.Begin(); }
            }
            // asking the renderer holds the game up until it has drawn: seldom, and the frame that pays for it is not counted
            if (sinceAsked++ > 0) rest.Add(ms);
            if (sinceAsked < AskEvery) continue;
            sinceAsked = 0;
            cpu.Add(RenderingServer.ViewportGetMeasuredRenderTimeCpu(screen) + RenderingServer.GetFrameSetupTimeCpu());
            gpu.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(screen));
            calls += RenderingServer.ViewportGetRenderInfo(screen, RenderingServer.ViewportRenderInfoType.Canvas, RenderingServer.ViewportRenderInfo.DrawCallsInFrame);
        }
        if (form != Form.Closed) { if (it != null) Controller?.CloseAtOnce(); else Call("DropChangeJobEffect"); }
        await Seconds(0.2);
        if (rest.Count < 100) Check(false, $"{windowName}: only {rest.Count} frames");
        rest.Sort();
        cpu.Sort();
        gpu.Sort();
        double Worst(double part) => rest.TakeLast(Math.Max(1, (int)(rest.Count * part))).Average();
        return [rest.Average(), rest[rest.Count / 2], Worst(.01), Worst(.001), first.Max(), cpu[cpu.Count / 2], gpu[gpu.Count / 2], calls / cpu.Count, rest.Count];
    }
}
