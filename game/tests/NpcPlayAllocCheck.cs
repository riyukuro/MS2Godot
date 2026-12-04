using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/npc_play_alloc.tscn) of the managed bytes an npc's sequence change costs once its animations
/// are built: NpcLayer names a sequence by one interned StringName per kfm id, so playing, asking what plays and mirroring make
/// no tracked StringName or NodePath (each one a wrapper, a tracker entry and a finalizer run that outlives a collection).
/// Also the field group lookups the HUD makes each frame. Quits with 0 when both stay under their bounds, else 1.
/// </summary>
public partial class NpcPlayAllocCheck : Node3D
{
    /// <summary>Bytes a sequence change may cost (the old shape made 4-6 StringNames a play, each ~100 B with its tracker entry).</summary>
    const long MaxPlayBytes = 64;

    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var table = new Ms2.Formats.World.NpcTable(packs);
        var npcs = new NpcLayer(packs, builder, table, this);
        var fails = new System.Collections.Generic.List<string>();
        var row = new[] { 21000001, 21000002, 21000003, 21000010, 21000020, 11000001, 11000002 }
            .Select(table.Find).FirstOrDefault(r => r != null && !string.IsNullOrEmpty(r.Kfm));
        if (row == null) { Done(fails, "no npc row with a kfm"); return; }
        npcs.Add(new NpcAddedEvent(0, new FieldAddNpc { ObjectId = 1, NpcId = row.Id }));
        string entry = packs.List(NpcLayer.NpcArchive).FirstOrDefault(e => e.EndsWith("/" + row.Kfm.ToLowerInvariant() + ".kfm"));
        var names = entry == null ? new System.Collections.Generic.List<string>()
            : Ms2.Formats.Model.KfmFile.Load(packs.Read(NpcLayer.NpcArchive, entry)).Sequences.Select(s => s.Name).Where(s => !string.IsNullOrEmpty(s)).ToList();
        string first = names.FirstOrDefault(s => s.StartsWith("Idle", System.StringComparison.OrdinalIgnoreCase)) ?? names.FirstOrDefault();
        string other = names.FirstOrDefault(s => s != first);
        if (first == null || other == null) { Done(fails, $"{row.Kfm}: fewer than two sequences"); return; }
        void Cycle()
        {
            if (npcs.PlaySequence(1, other) == null) fails.Add($"{other} did not play");
            if (npcs.PlaySequence(1, first) == null) fails.Add($"{first} did not play");
        }
        for (int k = 0; k < 10; k++) Cycle();     // the animations are built and named on the first plays
        const int n = 100;
        long play = CheckAlloc.Least(() => { for (int k = 0; k < n; k++) Cycle(); });
        double perPlay = play / (2.0 * n);
        if (perPlay > MaxPlayBytes) fails.Add($"a sequence change costs {perPlay:F1} B, bound {MaxPlayBytes}");
        var tree = GetTree();
        long group = CheckAlloc.Least(() =>
        {
            for (int k = 0; k < n; k++)
                if (tree.GetFirstNodeInGroup(World.FieldContents.Group) != null | tree.GetFirstNodeInGroup(Field.Group) != null
                    | tree.GetFirstNodeInGroup(Player.Group) != null) fails.Add("a group has a node in this scene");
        });
        if (group > 0) fails.Add($"a group lookup costs {group / (3.0 * n):F1} B");
        GD.Print($"npc play alloc: {row.Kfm} {first}/{other} {perPlay:F1} B a play, group lookup {group / (3.0 * n):F1} B");
        Done(fails, null);
    }

    void Done(System.Collections.Generic.List<string> fails, string setup)
    {
        if (setup != null) fails.Add(setup);
        GD.Print($"npc play alloc: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails.Distinct()))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
