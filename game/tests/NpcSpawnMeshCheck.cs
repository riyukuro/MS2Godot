using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/npc_spawn_mesh.tscn) that a repeat spawn of an npc row builds no mesh: NpcLayer keeps its
/// row's model once, and every body built from it draws the meshes the first body built (the same ArrayMesh per model
/// mesh), with its own skeleton and skin. A boost (SetColorScale) on one of them writes its own materials only: another
/// body of the same row keeps its colour. MS2_SPAWNMESH_NPC (comma list, default 23000101,23000400,24000409,21420102: the
/// two heavy bosses, a field mob and the many-mesh boss) names the rows; rows the data lacks are skipped, one must load.
/// Prints the first and the repeat spawns' time per row. Quits with 0 when it holds, else 1.
/// </summary>
public partial class NpcSpawnMeshCheck : Node3D
{
    const int Spawns = 6;

    public override void _Ready()
    {
        var fails = new List<string>();
        void Check(bool ok, string what) { if (!ok) fails.Add(what); }
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var table = new Ms2.Formats.World.NpcTable(packs);
        var npcs = new NpcLayer(packs, builder, table, this);
        var ids = (System.Environment.GetEnvironmentVariable("MS2_SPAWNMESH_NPC") ?? "23000101,23000400,24000409,21420102")
            .Split(',', System.StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList();
        int obj = 0, loaded = 0;
        foreach (int id in ids)
        {
            if (table.Find(id) is not { } row || string.IsNullOrEmpty(row.Kfm)) continue;
            var bodies = new List<Node3D>();
            var ms = new List<double>();
            for (int k = 0; k < Spawns; k++)
            {
                long t0 = Stopwatch.GetTimestamp();
                npcs.Add(new NpcAddedEvent(0, new FieldAddNpc { ObjectId = ++obj, NpcId = id }));
                ms.Add(Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
                if (npcs.ModelOf(obj) is { Placeholder: false, Body: { } body }) bodies.Add(body);
            }
            if (bodies.Count == 0) continue;
            loaded++;
            Check(bodies.Count == Spawns, $"npc {id}: {bodies.Count} of {Spawns} spawns have the row's body");
            var first = Meshes(bodies[0]);
            Check(first.Count > 0, $"npc {id}: the body draws no mesh");
            for (int k = 1; k < bodies.Count; k++)
            {
                var again = Meshes(bodies[k]);
                int own = first.Count(f => !again.TryGetValue(f.Key, out var m) || m != f.Value);
                Check(own == 0 && again.Count == first.Count, $"npc {id}: spawn {k + 1} built {own} of {first.Count} meshes anew");
                Check(Skeleton(bodies[k]) != Skeleton(bodies[0]), $"npc {id}: spawn {k + 1} shares the first body's skeleton");
            }

            // a boost on the first body leaves the second's colour
            var boosted = new List<ShaderMaterial>();
            NpcLayer.GatherBoostMaterials(bodies[0], boosted);
            foreach (var m in boosted) m.SetShaderParameter(ShaderParam.ColorBoost, 3f);
            var other = new List<ShaderMaterial>();
            NpcLayer.GatherBoostMaterials(bodies[1], other);
            int shared = other.Count(m => boosted.Contains(m) || m.GetShaderParameter(ShaderParam.ColorBoost).AsSingle() == 3f);
            Check(boosted.Count > 0 && other.Count > 0, $"npc {id}: the boost gathers {boosted.Count} and {other.Count} materials (none to compare)");
            Check(shared == 0, $"npc {id}: a boost on one body changed {shared} of {other.Count} materials of another");
            var again1 = new List<ShaderMaterial>();
            NpcLayer.GatherBoostMaterials(bodies[0], again1);
            Check(again1.Count == boosted.Count && again1.All(boosted.Contains), $"npc {id}: a second gather on the boosted body gave other materials");
            GD.Print($"npc spawn mesh: {id} {row.Kfm}: {first.Count} meshes; spawn ms first {ms[0]:0.00}, repeats {string.Join(" ", ms.Skip(1).Select(x => x.ToString("0.00")))}");
        }
        Check(loaded > 0, $"none of npcs {string.Join(",", ids)} loaded a body");
        GD.Print($"npc spawn mesh: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    /// <summary>The body's drawn meshes by model mesh index (glow and shadow twins, which share them, are left out).</summary>
    static Dictionary<int, Mesh> Meshes(Node n, Dictionary<int, Mesh> into = null)
    {
        into ??= new Dictionary<int, Mesh>();
        if (n is MeshInstance3D mi && mi.HasMeta(ModelBuilder.MeshIndexMeta)) into[mi.GetMeta(ModelBuilder.MeshIndexMeta).AsInt32()] = mi.Mesh;
        foreach (var c in n.GetChildren()) Meshes(c, into);
        return into;
    }

    static Skeleton3D Skeleton(Node3D body) => body.FindChild(ModelBuilder.SkeletonName, true, false) as Skeleton3D;
}
