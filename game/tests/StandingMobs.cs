using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Replay;

namespace Ms2Godot.Tests;

/// <summary>
/// Monsters around the player for a check scene that opens a field without a server (--mobs id[xN],...): npcs as a server sends them,
/// in battle stance on a circle, standing where they are.
/// </summary>
static class StandingMobs
{
    /// <summary>Adds the npcs <paramref name="list"/> names. Returns how many there are; 0 with a line in the log when the data lacks one.</summary>
    public static int Add(Field f, string list, float radius = 350)
    {
        var player = Find(f);
        var at = player?.GlobalPosition ?? Vector3.Zero;
        var table = World.FieldContents.Npcs(f.Packs);
        var ids = new List<int>();
        foreach (var part in list.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('x');
            int id = int.Parse(kv[0], CultureInfo.InvariantCulture);
            if (table.Find(id) == null) { GD.Print($"mobs: npc {id} is not in this data"); return 0; }
            for (int i = kv.Length > 1 ? int.Parse(kv[1], CultureInfo.InvariantCulture) : 1; i > 0; i--) ids.Add(id);
        }
        var layer = new Net.RemoteLayer(f, new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), f.Packs), -1) { Viewer = () => player?.GlobalPosition ?? at };
        for (int k = 0; k < ids.Count; k++)
        {
            float a = (k + 0.5f) * MathF.Tau / ids.Count;
            var add = new FieldAddNpc
            {
                ObjectId = 0x4000 + k, NpcId = ids[k], Level = 50,
                Position = new System.Numerics.Vector3(at.X + radius * MathF.Cos(a), -at.Z + radius * MathF.Sin(a), at.Y),
            };
            add.Stats[0].Health = add.Stats[1].Health = add.Stats[2].Health = 1_000_000;
            layer.Tracker.Events.Enqueue(new NpcAddedEvent(0, add));
            layer.Tracker.Events.Enqueue(new NpcStanceEvent(0, add.ObjectId, true));
        }
        return ids.Count;
    }

    static Player Find(Node n)
    {
        if (n is Player p) return p;
        foreach (var c in n.GetChildren()) if (Find(c) is { } r) return r;
        return null;
    }
}
