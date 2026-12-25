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
/// MS2_LOADMEM_MOVES times (default 20) around MS2_LOADMEM_ROUTE (map ids). After each load it prints the memory once the field has
/// settled: what the managed heap holds, the process, and the time of the load. The process may not climb: its most in the last
/// third of the moves is at most 256 MB over its most in the middle third. MS2_GC_COMPACT_ON_LOAD=always is the comparison. Quits with 0.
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
    double gcAt;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        string E(string n, string d) => System.Environment.GetEnvironmentVariable(n) ?? d;
        route = E("MS2_LOADMEM_ROUTE", "2000001,2000023,2000100,2000064,2000062").Split(',').Select(s => int.Parse(s, CultureInfo.InvariantCulture)).ToArray();
        moves = int.Parse(E("MS2_LOADMEM_MOVES", "20"), CultureInfo.InvariantCulture);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Engine.MaxFps = 60;
    }

    bool Loaded() => Field.LoadComplete && GetTree().GetFirstNodeInGroup(FieldContents.Group) is FieldContents { Portals: not null, SettleDone: true };

    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() > 900_000) { GD.PrintErr($"load memory: FAIL timed out after {done} moves"); GetTree().Quit(1); SetProcess(false); return; }
        if (hud == null) { if (GetTree().CurrentScene is HudScene h && Loaded()) hud = h; return; }
        if (loading)
        {
            if (hud.FieldMoves != want || !Loaded()) return;
            loading = false; frames = 0;
            GD.Print(FormattableString.Invariant($"load memory: loaded {done} {route[done % route.Length]} in {(Time.GetTicksUsec() - t0) / 1000.0:0} ms, gc pauses {GC.GetTotalPauseDuration().TotalMilliseconds - gcAt:0} ms"));
            return;
        }
        if (++frames < 60) return;
        if (done > 0)
        {
            rows.Add((GC.GetTotalMemory(false) >> 20, System.Environment.WorkingSet >> 20));
            GD.Print($"load memory: ROW {done} heap {rows[^1].Heap} MB, committed {GC.GetGCMemoryInfo().TotalCommittedBytes >> 20} MB, process {rows[^1].Rss} MB");
        }
        if (done == moves) { End(); return; }
        done++;
        want = hud.FieldMoves + 1; loading = true; t0 = Time.GetTicksUsec(); gcAt = GC.GetTotalPauseDuration().TotalMilliseconds;
        FieldContents.ServerMove(GetTree(), route[done % route.Length]);
    }

    void End()
    {
        SetProcess(false);
        int third = rows.Count / 3;
        long mid = rows.Skip(third).Take(third).Max(r => r.Rss), last = rows.Skip(rows.Count - third).Max(r => r.Rss);
        bool ok = last <= mid + 256;
        GD.Print($"load memory: most of the process {rows.Max(r => r.Rss)} MB, of the heap {rows.Max(r => r.Heap)} MB; the middle third {mid} MB, the last third {last} MB");
        GD.Print(ok ? "load memory: PASS" : "load memory: FAIL it climbs");
        GetTree().Quit(ok ? 0 : 1);
    }
}
