using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Ms2Godot.Ui;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Memory over map changes (res://tests/load_memory.tscn, in a window, game data, offline). The HUD opens in its start field and moves
/// MS2_LOADMEM_MOVES times (default 20, two or more) around MS2_LOADMEM_ROUTE (map ids). After each load it prints the memory once the field has
/// settled: what the managed heap holds, the process, and the time of the load. The process may not climb: its most in the last
/// third of the moves is at most 256 MB over its most in the middle third. And no load's garbage waits for the next ones: the
/// heap's most is at most 256 MB over its least (from the second move on). The frames of the two seconds after each load are
/// timed, as a collection may still run beside them. A field that was left is gone: at the end only the last one's own PC and contents
/// are alive, also when the HUD had the PC of the first one wired for the banner, dance and rock paper scissors states. MS2_GC_COMPACT_ON_LOAD=always is the comparison. Quits with 0.
/// MS2_LOADMEM_PLAY=seconds: so many seconds of play follow each load, at the free frame rate, and their spread is printed (median, worst
/// 1 %, worst 0.1 %) with what they allocate; not the memory's verdict but a pair's numbers.
/// </summary>
public partial class LoadMemoryCheck : Node
{
    public override void _Ready()
    {
        GetTree().Root.Size = new Vector2I(640, 360);
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new LoadMemoryDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

/// <summary>The run's driver, at the tree root so it outlives the scene changes.</summary>
public partial class LoadMemoryDriver : Node
{
    int[] route; int moves, done, frames, want; HudScene hud; bool loading; ulong t0;
    readonly List<(long Heap, long Rss)> rows = new();
    double gcAt, gcPlay, worst; ulong frameAt; int late, full;
    const int Settle = 120;
    double play; long allocated; readonly List<double> times = new(20_000);
    readonly List<(int Map, WeakReference Pc, WeakReference Contents)> fields = new();

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        string E(string n, string d) => System.Environment.GetEnvironmentVariable(n) ?? d;
        route = E("MS2_LOADMEM_ROUTE", "2000001,2000023,2000100,2000064,2000062").Split(',').Select(s => int.Parse(s, CultureInfo.InvariantCulture)).ToArray();
        moves = int.Parse(E("MS2_LOADMEM_MOVES", "20"), CultureInfo.InvariantCulture);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        play = double.Parse(E("MS2_LOADMEM_PLAY", "0"), CultureInfo.InvariantCulture) * 1000;
        Engine.MaxFps = play > 0 ? 0 : 60;
    }

    bool Loaded() => Field.LoadComplete && GetTree().GetFirstNodeInGroup(FieldContents.Group) is FieldContents { Portals: not null, SettleDone: true };

    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() > 900_000) { GD.PrintErr($"load memory: FAIL timed out after {done} moves"); GetTree().Quit(1); SetProcess(false); return; }
        if (hud == null) { if (GetTree().CurrentScene is HudScene h && Loaded()) hud = h; return; }
        if (loading)
        {
            if (hud.FieldMoves != want || !Loaded()) return;
            loading = false; frames = 0; worst = 0; late = 0; frameAt = Time.GetTicksUsec(); gcPlay = GC.GetTotalPauseDuration().TotalMilliseconds; full = GC.CollectionCount(2); times.Clear(); allocated = GC.GetTotalAllocatedBytes();
            GD.Print(FormattableString.Invariant($"load memory: loaded {done} {route[done % route.Length]} in {(Time.GetTicksUsec() - t0) / 1000.0:0} ms, gc pauses {GC.GetTotalPauseDuration().TotalMilliseconds - gcAt:0} ms"));
            return;
        }
        // the frames after the load are frames of play: what the load left running shows here
        double ms = (Time.GetTicksUsec() - frameAt) / 1000.0; frameAt = Time.GetTicksUsec();
        if (frames > 0) { worst = Math.Max(worst, ms); if (ms > 25) late++; }
        if (play > 0 && done > 0 && !Played(ms)) return;
        if (++frames < Settle && play <= 0) return;
        if (done > 0)
        {
            rows.Add((GC.GetTotalMemory(false) >> 20, System.Environment.WorkingSet >> 20));
            GD.Print($"load memory: ROW {done} heap {rows[^1].Heap} MB, committed {GC.GetGCMemoryInfo().TotalCommittedBytes >> 20} MB, process {rows[^1].Rss} MB, video {RenderProbe.VideoMem >> 20} MB, textures {RenderProbe.TextureMem >> 20} MB");
            GD.Print(FormattableString.Invariant($"load memory: FRAMES {done} longest {worst:0.0} ms, {late} over 25 ms, gc pauses {GC.GetTotalPauseDuration().TotalMilliseconds - gcPlay:0.0} ms, {GC.CollectionCount(2) - full} full collections"));
        }
        Wire();
        if (done == moves) { End(); return; }
        done++;
        want = hud.FieldMoves + 1; loading = true; t0 = Time.GetTicksUsec(); gcAt = GC.GetTotalPauseDuration().TotalMilliseconds;
        FieldContents.ServerMove(GetTree(), route[done % route.Length]);
    }

    double played;
    /// <summary>One more frame of the play after a load; true with the last one, which prints the spread.</summary>
    bool Played(double ms)
    {
        if (frames++ == 0) { played = 0; return false; }
        times.Add(ms);
        if ((played += ms) < play) return false;
        long bytes = GC.GetTotalAllocatedBytes() - allocated;
        times.Sort();
        double At(double share) => times[Math.Min(times.Count - 1, (int)(times.Count * share))];
        GD.Print(FormattableString.Invariant($"load memory: PLAY {done} {route[done % route.Length]} {times.Count} frames, median {At(0.5):0.00} ms, worst 1 % from {At(0.99):0.00}, worst 0.1 % from {At(0.999):0.00}, longest {times[^1]:0.0}, allocated {bytes >> 10} KB, collections {GC.CollectionCount(0)}/{GC.CollectionCount(2)}"));
        return true;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    void Wire()
    {
        // the states' PC in the first field only, as one who dances once: the later fields' is not asked for
        if (done == 0) { hud.BannerReady(null); hud.DanceReady(null); hud.RpsReady(null); }
        fields.Add((done == 0 ? 0 : route[done % route.Length], new(GetTree().GetFirstNodeInGroup(Player.Group)), new(FieldContents.Current)));
    }

    /// <summary>The fields before the last one whose own PC or contents something still holds.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    string Held()
    {
        for (int i = 0; i < 3; i++) { GC.Collect(2, GCCollectionMode.Aggressive, true, true); GC.WaitForPendingFinalizers(); }
        return string.Join(", ", fields.SkipLast(1).Where(f => f.Pc.IsAlive || f.Contents.IsAlive).Select(f => $"{f.Map} ({(f.Pc.IsAlive ? "PC " : "")}{(f.Contents.IsAlive ? "contents" : "")})"));
    }

    void End()
    {
        SetProcess(false);
        string held = Held();
        GD.Print($"load memory: {fields.Count - 1} fields left, still held: {(held == "" ? "none" : held)}, managed {GC.GetTotalMemory(false) >> 20} MB");
        int third = Math.Max(1, rows.Count / 3);
        long mid = rows.Skip(third).Take(third).Max(r => r.Rss), last = rows.Skip(rows.Count - third).Max(r => r.Rss);
        var loads = rows.Skip(1).DefaultIfEmpty(rows[0]).ToList();   // the first one's row still holds the start-up's garbage
        long heap = loads.Max(r => r.Heap) - loads.Min(r => r.Heap);
        bool climbs = last > mid + 256, piles = heap > 256, ok = !climbs && !piles && held == "";
        GD.Print($"load memory: most of the process {rows.Max(r => r.Rss)} MB, of the heap {rows.Max(r => r.Heap)} MB; the middle third {mid} MB, the last third {last} MB");
        GD.Print(ok ? "load memory: PASS" : $"load memory: FAIL {(climbs ? "it climbs " : "")}{(piles ? $"the garbage of several loads lies together: {heap} MB " : "")}{(held != "" ? $"fields left are still held: {held}" : "")}");
        GetTree().Quit(ok ? 0 : 1);
    }
}
