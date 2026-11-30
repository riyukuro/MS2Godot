using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/npc_states.tscn) of the npc states NpcLayer runs from the sync blocks:
/// - StateHitNPC (0xd, statehit.cpp:251-345): a hit block (stay 0.1, push 0.5, lift 100) lifts the npc on the arc (100 up at
///   0.25 s, down at 0.5 s), the state ends by itself at the later of the sequence's end and the push plus the stay, and the
///   next block places the npc's own height again; a down hit plays Damg_C at the end, then idles.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class NpcStatesCheck : Node3D
{
    const float Dt = 1f / 60f;

    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var table = new Ms2.Formats.World.NpcTable(packs);
        var npcs = new NpcLayer(packs, builder, table, this);
        var fails = new System.Collections.Generic.List<string>();
        void Check(bool ok, string what) { if (!ok) fails.Add(what); }
        float lift = World.FieldNpcs.PacketLift;

        // the first npc row whose kfm has Damg_A and Damg_C (a field monster)
        var kfms = new System.Collections.Generic.Dictionary<string, string>();
        foreach (var e in packs.List(NpcLayer.NpcArchive))
            if (e.EndsWith(".kfm", System.StringComparison.OrdinalIgnoreCase)) kfms.TryAdd(System.IO.Path.GetFileNameWithoutExtension(e).ToLowerInvariant(), e);
        int npcId = 0, obj = 1;
        foreach (var row in System.Linq.Enumerable.OrderBy(table.Rows, r => r.Id))
        {
            if (row.Kfm == null || !kfms.TryGetValue(row.Kfm.ToLowerInvariant(), out var entry)) continue;
            var kfm = Ms2.Formats.Model.KfmFile.Load(packs.Read(NpcLayer.NpcArchive, entry));
            if (kfm.ByName("Damg_A") == null || kfm.ByName("Damg_C") == null) continue;
            npcs.Add(new NpcAddedEvent(0, new FieldAddNpc { ObjectId = obj, NpcId = row.Id }));
            if (npcs.SequenceId(obj, "Damg_C") >= 0) { npcId = row.Id; break; }
            npcs.Remove(obj, false);
        }
        Check(npcId != 0, "no npc with Damg_A and Damg_C");
        if (npcId != 0) HitState(npcs, obj, npcId, Check, lift);

        foreach (var f in fails) GD.PrintErr($"npc states: {f}");
        GD.Print(fails.Count == 0 ? "npc states: OK" : $"npc states: {fails.Count} failed");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    static NpcSync Hit(int obj, ushort serial, short seq, float delay, float push, float lift, bool down, short z = 0)
    {
        var tail = new byte[NpcHitData.Size];
        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(tail, delay);
        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(tail.AsSpan(4), push);
        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(tail.AsSpan(8), lift);
        tail[12] = (byte)(down ? 1 : 0);
        return new NpcSync { ObjectId = obj, Position = new Vector3S(0, 0, z), State = 0xd, Serial = serial, Sequence = seq, AnimSpeed = 1, Tail = tail };
    }

    static void Run(NpcLayer npcs, float seconds)
    {
        for (float t = 0; t < seconds - 1e-4f; t += Dt) npcs.Process(Dt);
    }

    static void HitState(NpcLayer npcs, int obj, int npcId, System.Action<bool, string> Check, float lift)
    {
        float Y() => npcs.Info(obj)?.root.Position.Y ?? float.NaN;
        short damgA = (short)npcs.SequenceId(obj, "Damg_A");
        npcs.Move(new NpcMovedEvent(0, new NpcSync { ObjectId = obj, Position = new Vector3S(0, 0, 0), State = 1, Serial = 1, Sequence = -1, AnimSpeed = 1 }));
        npcs.Move(new NpcMovedEvent(0, Hit(obj, 2, damgA, 0.1f, 0.5f, 100f, false)));
        Check(npcs.StateOf(obj) == 0xd, $"npc {npcId}: the hit block did not enter the hit state: {npcs.StateOf(obj)}");
        Run(npcs, 0.25f);
        Check(Mathf.Abs(Y() - (lift + 100f)) < 2f, $"npc {npcId}: the arc is at {Y() - lift} at 0.25 s, want 100");
        Run(npcs, 0.25f);
        Check(Mathf.Abs(Y() - lift) < 0.01f, $"npc {npcId}: the arc did not land at 0.5 s: {Y() - lift}");
        // the state ends at the later of Damg_A's end and 0.6 s
        float t = 0.5f;
        while (npcs.StateOf(obj) == 0xd && t < 5f) { npcs.Process(Dt); t += Dt; }
        Check(npcs.StateOf(obj) == 1, $"npc {npcId}: the hit state did not end by itself ({t:0.00} s)");
        Check(t >= 0.6f - 1e-3f, $"npc {npcId}: the hit state ended at {t:0.00} s, before the push plus the stay");
        npcs.Move(new NpcMovedEvent(0, new NpcSync { ObjectId = obj, Position = new Vector3S(0, 0, 40), State = 1, Serial = 2, Sequence = -1, AnimSpeed = 1 }));
        Check(Mathf.Abs(Y() - (lift + 40f)) < 0.01f, $"npc {npcId}: after the hit state a block did not place its own height: {Y() - lift}");

        // a down hit: Damg_C at the end, then idle
        npcs.Move(new NpcMovedEvent(0, Hit(obj, 3, damgA, 0f, 0.2f, 0f, true, 40)));
        bool gotUp = false; t = 0;
        while (npcs.StateOf(obj) == 0xd && t < 10f) { npcs.Process(Dt); t += Dt; gotUp |= npcs.Motion(obj).Sequence == "Damg_C"; }
        Check(gotUp, $"npc {npcId}: a down hit did not play Damg_C");
        Check(npcs.StateOf(obj) == 1, $"npc {npcId}: the down hit's state did not end after Damg_C ({t:0.00} s)");
        GD.Print($"npc states: hit npc {npcId}, down hit over at {t:0.00} s");
    }
}
