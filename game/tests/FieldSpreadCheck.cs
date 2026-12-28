using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// How even the frames of a standing field are and what a slow one has more of (res://tests/field_spread.tscn, in a window,
/// uncapped: --disable-vsync; Linux). Opens field.tscn with the field's own --field, waits until it stands, then measures in
/// turn, --rounds times (default 3), --seconds each (default 10), the first --parts of (default 4):
/// - all: the field as it is; - stopped: no script of ours runs a frame, the picture goes on; - no 3D: stopped, and the world
/// is not drawn; - empty: stopped, and nothing at all is drawn but the clear colour.
/// Printed for each: average, median, mean of the worst 1 % and 0.1 % of the frames in ms, and for the frames round the
/// median and the worst 1 % the main and the render thread's time on a core, ready but without a core (another program or
/// thread had it), and waiting (for each other, the driver or the card). A slow frame with the same time on a core is a wait.
/// MS2_SPREAD_OUT=file writes every frame with the card's time of a frame some frames before it (from the engine's time
/// stamps; with --gpu-profile each pass of it too), to see what the slow ones line up with; the reading costs a little.
/// Not a check of a limit: quits with 0 once everything was measured.
/// </summary>
public partial class FieldSpreadCheck : Node
{
    const int LoadFrames = 60 * 300;
    static readonly string[] Parts = { "all", "stopped", "no 3D", "empty" };
    /// <summary>--parts: how many of <see cref="Parts"/> are measured, from the first.</summary>
    int parts = Parts.Length;
    readonly record struct Row(float Wall, float MainCpu, float MainReady, float RenderCpu, float RenderReady);

    /// <summary>A thread's schedstat: nanoseconds on a core, nanoseconds ready for one.</summary>
    sealed class Sched(int tid)
    {
        readonly FileStream file = new($"/proc/self/task/{tid}/schedstat", FileMode.Open, System.IO.FileAccess.Read, FileShare.ReadWrite, 1);
        readonly byte[] text = new byte[96];
        public long Cpu, Ready;

        public void Read()
        {
            file.Position = 0;
            int n = file.Read(text, 0, text.Length), i = 0;
            Cpu = Number(ref i, n);
            Ready = Number(ref i, n);
        }

        long Number(ref int i, int n)
        {
            long v = 0;
            while (i < n && text[i] is >= (byte)'0' and <= (byte)'9') v = v * 10 + (text[i++] - '0');
            i++;
            return v;
        }
    }

    readonly List<Row>[] rows = Parts.Select(_ => new List<Row>(1 << 17)).ToArray();
    readonly List<CanvasLayer> layers = new();
    Field field;
    Sched main, render;
    int frames, rounds = 3, round, part = -1;
    double seconds = 10, wait = 20;
    long last, partStart, mainCpu, mainReady, renderCpu, renderReady;

    readonly string outFile = System.Environment.GetEnvironmentVariable("MS2_SPREAD_OUT");
    readonly List<string> lines = new();
    /// <summary>The frames that asked for <see cref="ReadGpu"/>, in order.</summary>
    readonly List<int> asks = new();
    /// <summary>The card's part of a line, written by the render thread and taken by the main one.</summary>
    volatile string gpu = "";
    /// <summary>When the render thread came to a frame of ours (it draws it next): the frame and the time, Stopwatch's.</summary>
    readonly System.Collections.Concurrent.ConcurrentQueue<(int Frame, long At)> drawn = new();
    int asked;
    Callable readGpu;

    /// <summary>Render thread: the last frame whose time stamps are in: its number, its begin and length on the card, its passes.</summary>
    void ReadGpu()
    {
        drawn.Enqueue((++asked, Stopwatch.GetTimestamp()));
        var rd = RenderingServer.GetRenderingDevice();
        uint n = rd.GetCapturedTimestampsCount();
        if (n < 2) { gpu = ""; return; }
        ulong first = rd.GetCapturedTimestampGpuTime(0), end = rd.GetCapturedTimestampGpuTime(n - 1);
        var text = new System.Text.StringBuilder(F($"{rd.GetCapturedTimestampsFrame()}\t{first / 1e6:0.0000}\t{(end - first) / 1e6:0.0000}\t"));
        ulong at = first;
        for (uint i = 0; i + 1 < n; i++)
        {
            ulong next = rd.GetCapturedTimestampGpuTime(i + 1);
            if (next > at + 5000) text.Append(F($"{rd.GetCapturedTimestampName(i)}={(next - at) / 1e6:0.000};"));
            at = next;
        }
        gpu = text.ToString();
    }

    static string F(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "--rounds") rounds = int.Parse(args[i + 1], CultureInfo.InvariantCulture);
            if (args[i] == "--parts") parts = int.Parse(args[i + 1], CultureInfo.InvariantCulture);
            if (args[i] == "--seconds") seconds = double.Parse(args[i + 1], CultureInfo.InvariantCulture);
        }
        ThreadCost.FindRenderThread();
        CallDeferred(MethodName.Move);
    }

    void Move()
    {
        var root = GetTree().Root;
        GetParent().RemoveChild(this);
        root.AddChild(this);
        GetTree().ChangeSceneToFile("res://field.tscn");
    }

    public override void _Process(double delta)
    {
        frames++;
        if (field == null)
        {
            if (Field.LoadComplete && GetTree().CurrentScene is Field f) field = f;
            else if (frames > LoadFrames) { GD.Print("field spread: FAIL the field did not load"); GetTree().Quit(2); }
            return;
        }
        if ((wait -= delta) > 0) return;
        long now = Stopwatch.GetTimestamp();
        if (main == null)
        {
            main = new Sched(System.Environment.ProcessId);
            render = new Sched(ThreadCost.RenderTid);
            GC.Collect();
            readGpu = Callable.From(ReadGpu);
            RenderingServer.ViewportSetMeasureRenderTime(GetTree().Root.GetViewportRid(), true);
        }
        if (part >= 0 && last != 0)
        {
            long mc = main.Cpu, mr = main.Ready, rc = render.Cpu, rr = render.Ready;
            main.Read(); render.Read();
            if (mc != 0)
                rows[part].Add(new Row((float)((now - last) * 1000.0 / Stopwatch.Frequency), (main.Cpu - mc) / 1e6f, (main.Ready - mr) / 1e6f, (render.Cpu - rc) / 1e6f, (render.Ready - rr) / 1e6f));
        }
        if (outFile != null)
        {
            if (part >= 0 && last != 0 && rows[part].Count > 0)
            {
                var x = rows[part][^1];
                lines.Add(F($"{Parts[part]}\t{frames}\t{now * 1000.0 / Stopwatch.Frequency:0.0000}\t{x.Wall:0.0000}\t{x.MainCpu:0.000}\t{x.MainReady:0.000}\t{x.RenderCpu:0.000}\t{x.RenderReady:0.000}\t{gpu}"));
            }
            asks.Add(frames);
            RenderingServer.CallOnRenderThread(readGpu);
        }
        last = now;
        if (part < 0 || Stopwatch.GetElapsedTime(partStart, now).TotalSeconds >= seconds) Next();
    }

    void Next()
    {
        part++;
        if (part == parts) { part = 0; round++; }
        if (round == rounds) { Print(); GetTree().Quit(); part = -1; wait = 1e9; return; }
        field.ProcessMode = part == 0 ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
        var root = GetTree().Root;
        root.Disable3D = part >= 2;
        if (part == 3)
        {
            foreach (var n in root.FindChildren("*", "CanvasLayer", true, false))
                if (n is CanvasLayer { Visible: true } l) { l.Visible = false; layers.Add(l); }
        }
        else
        {
            foreach (var l in layers) if (IsInstanceValid(l)) l.Visible = true;
            layers.Clear();
        }
        // a second for the change to pass; the frames until then are not kept
        wait = 1; last = 0; main.Cpu = 0;
        partStart = Stopwatch.GetTimestamp() + Stopwatch.Frequency;
    }

    void Print()
    {
        // file.draw: when the render thread began with each frame, to join a list of presents to the frames
        if (outFile != null) File.WriteAllLines(outFile + ".draw", drawn.Where(d => d.Frame <= asks.Count).Select(d => F($"{asks[d.Frame - 1]}\t{d.At * 1000.0 / Stopwatch.Frequency:0.0000}")).Prepend("frame\tdraw_ms"));
        if (outFile != null) File.WriteAllLines(outFile, lines.Prepend("part\tframe\tat_ms\twall\tmain\tmain_ready\trender\trender_ready\tgpu_frame\tgpu_begin\tgpu_ms\tpasses"));
        for (int p = 0; p < parts; p++)
        {
            var r = rows[p];
            if (r.Count < 1000) { GD.Print($"field spread: {Parts[p]}: only {r.Count} frames"); continue; }
            r.Sort(static (a, b) => a.Wall.CompareTo(b.Wall));
            int n = r.Count, one = n / 100, tenth = Math.Max(1, n / 1000);
            string Mean(int from, int count)
            {
                double w = 0, mc = 0, mr = 0, rc = 0, rr = 0;
                for (int i = from; i < from + count; i++) { var x = r[i]; w += x.Wall; mc += x.MainCpu; mr += x.MainReady; rc += x.RenderCpu; rr += x.RenderReady; }
                return F($"{w / count:0.000} ms = main {mc / count:0.000} on, {mr / count:0.000} ready, {(w - mc - mr) / count:0.000} waiting; render {rc / count:0.000} on, {rr / count:0.000} ready, {(w - rc - rr) / count:0.000} waiting");
            }
            GD.Print(F($"field spread: {Parts[p]}: {n} frames, average {r.Average(static x => x.Wall):0.000}, median {r[n / 2].Wall:0.000}, worst 1 % {r.Skip(n - one).Average(static x => x.Wall):0.000}, worst 0.1 % {r.Skip(n - tenth).Average(static x => x.Wall):0.000}"));
            GD.Print("    round the median " + Mean(n / 2 - one / 2, one));
            GD.Print("    the worst 1 %    " + Mean(n - one, one));
        }
    }
}
