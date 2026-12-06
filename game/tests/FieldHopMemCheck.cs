using System;
using System.Globalization;
using System.Linq;
using Godot;
using Ms2Godot.Ui;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Measurement run (res://tests/field_hop_mem.tscn, with game data): the memory a chain of field moves leaves held and the
/// load time of each move. It opens the HUD offline in its start field, then moves through FieldContents.ServerMove along
/// <c>--hop-route=&lt;map&gt;,&lt;map&gt;,...</c> (after <c>--</c>). At each field, once it has loaded and stood
/// <c>--hop-settle=&lt;s&gt;</c> seconds (default 3), it runs two full blocking compacting collections and prints one row:
/// the move's load time (ServerMove to Field.LoadComplete with the portals placed), the managed heap after the collections,
/// the process RSS, Godot's static memory and the model cache's counts (NifCache). Quits with 0 when every move loaded,
/// else 1. A measurement, not a pass/fail check of the numbers.
/// </summary>
public partial class FieldHopMemCheck : Node
{
    public override void _Ready()
    {
        GetTree().Root.Size = new Vector2I(1280, 720);
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new FieldHopMemDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

/// <summary>The run's driver, at the tree root so it outlives the scene change to the HUD.</summary>
public partial class FieldHopMemDriver : Node
{
    int[] route = Array.Empty<int>();
    double settleSec = 3;
    HudScene hud;
    int stage = -1, moves, failures;
    ulong movedAt, loadedAt;
    long loadMs;
    readonly ulong startMs = Time.GetTicksMsec();

    public override void _Ready()
    {
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--hop-route=", StringComparison.Ordinal))
                route = a["--hop-route=".Length..].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
            else if (a.StartsWith("--hop-settle=", StringComparison.Ordinal))
                settleSec = double.Parse(a["--hop-settle=".Length..], CultureInfo.InvariantCulture);
        }
        GD.Print($"field hop mem: route {string.Join(",", route)}, settle {settleSec}s, server gc {System.Runtime.GCSettings.IsServerGC}, " +
                 $"latency {System.Runtime.GCSettings.LatencyMode}");
    }

    bool Settled() => Field.LoadComplete && GetTree().GetFirstNodeInGroup(FieldContents.Group) is FieldContents { Portals: not null };

    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() - startMs > 1_200_000) { failures++; GD.Print($"field hop mem: FAIL timed out at stage {stage}"); Finish(); return; }
        if (stage == -1)
        {
            if (GetTree().CurrentScene is not HudScene h || !Settled()) { loadedAt = 0; return; }
            hud = h;
        }
        else if (!Settled() || hud.FieldMoves != moves) { loadedAt = 0; return; }
        if (loadedAt == 0)
        {
            loadedAt = Time.GetTicksMsec();
            loadMs = stage < 0 ? (long)(loadedAt - startMs) : (long)(loadedAt - movedAt);
            return;
        }
        if (Time.GetTicksMsec() - loadedAt < settleSec * 1000) return;
        Row();
        if (stage == route.Length - 1) { Finish(); return; }
        stage++;
        moves = hud.FieldMoves + 1;
        loadedAt = 0;
        movedAt = Time.GetTicksMsec();
        FieldContents.ServerMove(GetTree(), route[stage]);
    }

    void Row()
    {
        for (int i = 0; i < 2; i++)
        {
            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
        }
        long managed = GC.GetTotalMemory(false);
        long heap = GC.GetGCMemoryInfo().HeapSizeBytes;
        long rss = 0;
        try { rss = long.Parse(System.IO.File.ReadAllText("/proc/self/statm").Split(' ')[1], CultureInfo.InvariantCulture) * System.Environment.SystemPageSize; }
        catch (Exception) { }
        var (models, textures) = NifCache.Count;
        string field = stage < 0 ? "start" : route[stage].ToString(CultureInfo.InvariantCulture);
        GD.Print(FormattableString.Invariant(
            $"field hop mem: row {stage + 1} field {field} load_ms {loadMs} managed_mb {managed / 1048576.0:F1} heap_mb {heap / 1048576.0:F1} rss_mb {rss / 1048576.0:F1} static_mb {Performance.GetMonitor(Performance.Monitor.MemoryStatic) / 1048576.0:F1} nif_models {models} nif_textures {textures}"));
    }

    void Finish()
    {
        GD.Print("field hop mem: " + (failures == 0 ? "OK" : $"FAIL {failures}") + $", {stage + 1} moves");
        GetTree().Quit(failures == 0 ? 0 : 1);
        SetProcess(false);
    }
}
