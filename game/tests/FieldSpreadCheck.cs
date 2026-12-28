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
/// stamps; with --gpu-profile each pass of it too) and the garbage collections in it, to see what the slow ones line up with;
/// the reading costs a little. Everything is kept in arrays made before the first part: half a million rows as text made the
/// managed heap grow all through the measurement, and with the collector asking for huge pages each fresh part of it could
/// stop the thread that touched it first for 10 to 400 ms while the kernel compacted memory.
/// (The names of the passes are still text, so with --gpu-profile some of that comes back.)
/// Not a check of a limit: quits with 0 once everything was measured.
/// </summary>
public partial class FieldSpreadCheck : Node
{
    const int LoadFrames = 60 * 300;
    static readonly string[] Parts = { "all", "stopped", "no 3D", "empty" };
    /// <summary>--parts: how many of <see cref="Parts"/> are measured, from the first.</summary>
    int parts = Parts.Length;
    readonly record struct Row(float Wall, float MainCpu, float MainReady, float RenderCpu, float RenderReady);
    /// <summary>A measured frame: when it ended, the collections since the one before and how long they held the program, and
    /// the card's newest answer then (an index of <see cref="cards"/>).</summary>
    struct Line { public Row Row; public byte Part, Gc0, Gc1, Gc2; public int Frame, Card; public long At; public float Pause; }
    struct Card { public ulong Frame; public double Begin, Ms; public long DrawAt; }
    /// <summary>More frames a second than these are not kept.</summary>
    const int MostFps = 5000;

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

    Line[] kept = [];
    int keptCount, gc0, gc1, gc2;
    TimeSpan pause;
    readonly List<CanvasLayer> layers = new();
    Field field;
    Sched main, render;
    int frames, rounds = 3, round, part = -1;
    double seconds = 10, wait = 20;
    long last, partStart, mainCpu, mainReady, renderCpu, renderReady;

    readonly string outFile = System.Environment.GetEnvironmentVariable("MS2_SPREAD_OUT");
    /// <summary>The frames that asked for <see cref="ReadGpu"/>, in order.</summary>
    int[] asks = [];
    int askCount;
    /// <summary>The card's answers, in the order of the asks; the render thread writes one, then counts it in
    /// <see cref="asked"/>. DrawAt is when it came to that frame (it draws it next), Stopwatch's.</summary>
    Card[] cards = [];
    /// <summary>With --gpu-profile: each answer's passes as text.</summary>
    string[] passes;
    volatile int asked;
    Callable readGpu;

    /// <summary>Render thread: the last frame whose time stamps are in: its number, its begin and length on the card, its passes.</summary>
    void ReadGpu()
    {
        int k = asked;
        if (k >= cards.Length) return;
        var c = new Card { DrawAt = Stopwatch.GetTimestamp() };
        var rd = RenderingServer.GetRenderingDevice();
        uint n = rd.GetCapturedTimestampsCount();
        if (n >= 2)
        {
            ulong first = rd.GetCapturedTimestampGpuTime(0), end = rd.GetCapturedTimestampGpuTime(n - 1);
            c.Frame = rd.GetCapturedTimestampsFrame(); c.Begin = first / 1e6; c.Ms = (end - first) / 1e6;
            if (passes != null) passes[k] = Passes(rd, n, first);
        }
        cards[k] = c;
        asked = k + 1;
    }

    static string Passes(RenderingDevice rd, uint n, ulong at)
    {
        var text = new System.Text.StringBuilder();
        for (uint i = 0; i + 1 < n; i++)
        {
            ulong next = rd.GetCapturedTimestampGpuTime(i + 1);
            if (next > at + 5000) text.Append(F($"{rd.GetCapturedTimestampName(i)}={(next - at) / 1e6:0.000};"));
            at = next;
        }
        return text.ToString();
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
            kept = new Line[(int)(rounds * parts * seconds * MostFps)];
            if (outFile != null)
            {
                asks = new int[kept.Length + kept.Length / 8];
                cards = new Card[asks.Length];
                if (OS.GetCmdlineArgs().Contains("--gpu-profile")) passes = new string[asks.Length];
            }
            GC.Collect();
            readGpu = Callable.From(ReadGpu);
            RenderingServer.ViewportSetMeasureRenderTime(GetTree().Root.GetViewportRid(), true);
        }
        if (part >= 0 && last != 0)
        {
            long mc = main.Cpu, mr = main.Ready, rc = render.Cpu, rr = render.Ready;
            main.Read(); render.Read();
            int g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), g2 = GC.CollectionCount(2);
            var held = GC.GetTotalPauseDuration();
            if (mc != 0 && keptCount < kept.Length)
                kept[keptCount++] = new Line
                {
                    Row = new Row((float)((now - last) * 1000.0 / Stopwatch.Frequency), (main.Cpu - mc) / 1e6f, (main.Ready - mr) / 1e6f, (render.Cpu - rc) / 1e6f, (render.Ready - rr) / 1e6f),
                    Part = (byte)part, Frame = frames, At = now, Card = asked - 1,
                    Gc0 = (byte)(g0 - gc0), Gc1 = (byte)(g1 - gc1), Gc2 = (byte)(g2 - gc2), Pause = (float)(held - pause).TotalMilliseconds,
                };
            gc0 = g0; gc1 = g1; gc2 = g2; pause = held;
        }
        if (outFile != null && askCount < asks.Length)
        {
            asks[askCount++] = frames;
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
        if (outFile != null)
        {
            // file.draw: when the render thread began with each frame, to join a list of presents to the frames
            File.WriteAllLines(outFile + ".draw", Enumerable.Range(0, asked).Select(k => F($"{asks[k]}\t{cards[k].DrawAt * 1000.0 / Stopwatch.Frequency:0.0000}")).Prepend("frame\tdraw_ms"));
            File.WriteAllLines(outFile, kept.Take(keptCount).Select(l =>
            {
                var x = l.Row;
                var c = l.Card >= 0 ? cards[l.Card] : default;
                return F($"{Parts[l.Part]}\t{l.Frame}\t{l.At * 1000.0 / Stopwatch.Frequency:0.0000}\t{x.Wall:0.0000}\t{x.MainCpu:0.000}\t{x.MainReady:0.000}\t{x.RenderCpu:0.000}\t{x.RenderReady:0.000}\t{c.Frame}\t{c.Begin:0.0000}\t{c.Ms:0.0000}\t{(l.Card >= 0 ? passes?[l.Card] : null)}\t{l.Gc0}\t{l.Gc1}\t{l.Gc2}\t{l.Pause:0.000}");
            }).Prepend("part\tframe\tat_ms\twall\tmain\tmain_ready\trender\trender_ready\tgpu_frame\tgpu_begin\tgpu_ms\tpasses\tgc0\tgc1\tgc2\tgc_pause"));
        }
        for (int p = 0; p < parts; p++)
        {
            var r = kept.Take(keptCount).Where(l => l.Part == p).Select(static l => l.Row).ToList();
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
