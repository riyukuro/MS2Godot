using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/remote_packet_order.tscn) that a packet naming an object an earlier packet of the same frame made
/// finds it, as the client handles each packet in order (RemoteLayer.CatchUp): the add events wait in the tracker's queue, which
/// the layer empties only on its next frame.
/// - An npc added and then named by NpcNotice mode 1 (RemoteLayer.SetOwnerEffect) or mode 2 (RemoteLayer.ChangeNpcModel) is
///   found.
/// - An npc added before FollowNpc is not in the layer until CatchUp, and is after it (the own pc's follow lookup); in a field
///   entry's burst only the events up to that add run, the ones after it stay queued for the frames' budget.
/// - A CatchUp for an object no queued event names runs nothing.
/// - In play the npcs of one burst are made over several frames, but one near the own player or one that casts, hits or stands in
///   its battle stance is made in the frame it came, with the ones before it; the ones behind it still wait.
/// - Insignia on a player added just before (RemoteLayer.SetSymbol) applies the add first.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class RemotePacketOrderCheck : Node3D
{
    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var field = new FieldStub(packs);
        AddChild(field);
        var layer = new RemoteLayer(field, builder, 1);
        var table = Ms2Godot.World.FieldContents.Npcs(packs);
        int npcId = 0;
        foreach (int id in new[] { 21000001, 21000002, 21000003, 11000001 })
            if (table.Find(id) != null) { npcId = id; break; }
        var fails = new System.Collections.Generic.List<string>();
        void Check(bool ok, string what) { if (!ok) fails.Add(what); }
        Check(npcId != 0, "no npc row");
        void AddNpc(int obj) => layer.Tracker.Events.Enqueue(new NpcAddedEvent(0, new FieldAddNpc { ObjectId = obj, NpcId = npcId }));

        AddNpc(41);
        Check(layer.SetOwnerEffect(41, "Eff_Test"), "NpcNotice mode 1 did not find the npc added before it in the same frame");
        AddNpc(44);
        Check(layer.ChangeNpcModel(44, ""), "NpcNotice mode 2 did not find the npc added before it in the same frame");

        // a field entry's burst: events before the follow npc's add, the add, then 300 more
        void Other(int i) => layer.Tracker.Events.Enqueue(new NpcRemovedEvent(0, 90000 + i, false));
        for (int i = 0; i < 5; i++) Other(i);
        AddNpc(42);
        for (int i = 5; i < 305; i++) Other(i);
        Check(layer.FollowPoseOf(42) == null, "the npc's add was applied before the layer's frame or a catch-up (the check sees no queue)");
        var sw = System.Diagnostics.Stopwatch.StartNew();
        layer.CatchUp(42, npc: true);
        sw.Stop();
        Check(layer.FollowPoseOf(42) != null, "after CatchUp the npc added before FollowNpc is not found");
        Check(layer.Tracker.Events.Count == 300, $"CatchUp ran {306 - layer.Tracker.Events.Count} of 306 queued events (want 6; the 300 after it stay queued)");
        layer.CatchUp(77, npc: true);
        Check(layer.Tracker.Events.Count == 300, $"a CatchUp for an object no queued event names ran {300 - layer.Tracker.Events.Count} events");
        GD.Print($"remote packet order: the follow npc's catch-up ran 6 of 306 queued events in {sw.Elapsed.TotalMilliseconds:F2} ms");

        layer.Tracker.Events.Enqueue(new UserAddedEvent(0, new FieldAddUser { ObjectId = 43, User = new UserBlock { Name = "r43", CharacterId = 143, Gender = 1 } }, false));
        layer.SetSymbol(43, 2, true);
        Check(layer.Tracker.Events.IsEmpty, "Insignia did not apply the player's add before it");

        // a new channel's objects on a field that stays: a frame stops at its time, the order stays, a packet still finds its object,
        // and nothing waits longer than the limit
        var frame = typeof(RemoteLayer).GetMethod("DrainFrame", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        void Burst(int first) { for (int i = 0; i < 6; i++) AddNpc(first + i); }
        layer.NpcAdded = _ => System.Threading.Thread.Sleep(5);   // an npc that costs more than one frame's share
        layer.SpreadAdds(60_000);
        Burst(200);
        frame?.Invoke(layer, null);
        Check(layer.Tracker.Events.Count == 5, $"a spread frame made {6 - layer.Tracker.Events.Count} npcs that cost 5 ms each (want 1)");
        frame?.Invoke(layer, null);
        Check(layer.Tracker.Events.TryPeek(out var next) && next is NpcAddedEvent { Npc.ObjectId: 202 }, "the spread frames do not keep the order");
        layer.CatchUp(204, npc: true);
        Check(layer.FollowPoseOf(204) != null && layer.Tracker.Events.Count == 1, "a packet does not find an npc whose turn has not come");
        frame?.Invoke(layer, null);
        layer.SpreadAdds(0);

        // in play the npcs of one burst are made over several frames as well, and what is no npc does not end a frame's turn
        Burst(300);
        for (int i = 0; i < 50; i++) Other(400 + i);
        frame?.Invoke(layer, null);
        Check(layer.Tracker.Events.Count == 55, $"a frame in play took {56 - layer.Tracker.Events.Count} of 56 events (want the first npc, which cost 5 ms)");
        layer.CatchUp(303, npc: true);
        Check(layer.FollowPoseOf(303) != null && layer.Tracker.Events.Count == 52, "a packet does not find an npc whose turn has not come in play");
        for (int i = 0; i < 2; i++) frame?.Invoke(layer, null);
        Check(layer.Tracker.Events.IsEmpty, $"{layer.Tracker.Events.Count} events wait after a frame for each npc");
        // near the own player, or in a fight, a new npc does not wait: all up to it are made in the frame
        layer.Viewer = () => new Vector3(10_000, 0, 0);   // the bursts' npcs stand at 0, out of reach
        void AtOnce(int first, string what, Action then)
        {
            for (int i = 0; i < 3; i++) AddNpc(first + i);
            then();
            for (int i = 4; i < 7; i++) AddNpc(first + i);
            frame?.Invoke(layer, null);
            Check(layer.FollowPoseOf(first + 2) != null, $"{what}: the npc waits for a later frame");
            Check(layer.Tracker.Events.TryPeek(out var wait) && wait is NpcAddedEvent w && w.Npc.ObjectId == first + 4,
                $"{what}: the npcs behind it do not wait ({layer.Tracker.Events.Count} events left, want 3)");
            for (int i = 0; i < 3; i++) frame?.Invoke(layer, null);
            Check(layer.Tracker.Events.IsEmpty, $"{what}: {layer.Tracker.Events.Count} events left after a frame for each npc");
        }
        AtOnce(600, "an npc near the own player", () => layer.Tracker.Events.Enqueue(
            new NpcAddedEvent(0, new FieldAddNpc { ObjectId = 603, NpcId = npcId, Position = new System.Numerics.Vector3(9_000, 0, 0) })));
        AtOnce(620, "an npc that casts", () => layer.Tracker.Events.Enqueue(new SkillUsedEvent(0,
            new SkillUse(1, 0, 622, 1, 1, 0, default, default, default, 1f, false, false, 0, null))));
        AtOnce(640, "an npc whose block casts", () => layer.Tracker.Events.Enqueue(new NpcMovedEvent(0, new NpcSync { ObjectId = 642, State = 0x10 })));
        AtOnce(660, "an npc in its battle stance", () => layer.Tracker.Events.Enqueue(new NpcStanceEvent(0, 662, true)));
        AtOnce(680, "an npc whose hit lands", () => layer.Tracker.Events.Enqueue(new SkillDamageEvent(0, new SkillDamage { Mode = 1, OwnerId = 682 })));
        layer.Viewer = () => null;

        // a replayed gate run makes them in one frame: its frames must not depend on the machine
        double dress = RemoteLayer.DressMs;
        RemoteLayer.DressMs = double.PositiveInfinity;
        Burst(500);
        frame?.Invoke(layer, null);
        Check(layer.Tracker.Events.IsEmpty, "a gate run's frame holds npcs back");
        RemoteLayer.DressMs = dress;

        GD.Print($"remote packet order: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
