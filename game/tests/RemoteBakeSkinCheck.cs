using System.Collections.Generic;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Check (res://tests/remote_bake_skins.tscn, game data) of the mesh and skin entries the baked pose route keeps per player
/// (RemoteBakes, Gen.SkinConvs): a player's skins are its own (ModelBuilder.SkinOf makes one per mesh instance), so an entry
/// left behind by a player who went is never used again. Players come and go in a town: <see cref="Rounds"/> rounds of
/// <see cref="PerRound"/> players (the female knight's starter look) are added, swapped onto the bake and removed again,
/// each round new ones. After each round's swaps the kept entries must be no more than the live players' meshes and skins
/// (their swapped-in meshes), and none once the last round left. Quits with 0 when they are, else 1.
/// </summary>
public partial class RemoteBakeSkinCheck : Node3D
{
    const int Rounds = 3, PerRound = 4;
    const double TimeoutSeconds = 300;
    RemoteLayer layer;
    readonly List<FieldAddUser> users = new();
    int round, frame, removedAt = -1, nextId = 10, worst;
    readonly List<int> live = new();
    ulong started;

    public override void _Ready()
    {
        Settings.BakedRemoteAnimation = true;
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var field = new FieldStub(packs);
        AddChild(field);
        layer = new RemoteLayer(field, builder, 1) { ItemExists = _ => true };
        started = Time.GetTicksMsec();
        AddRound();
    }

    void AddRound()
    {
        live.Clear();
        for (int p = 0; p < PerRound; p++)
        {
            int id = nextId++;
            var (items, _) = Look.StarterLook.Build(PackSet.Shared(Settings.DataDir), 1, 10, new Dictionary<string, int>(), 0);
            for (int i = 0; i < items.Count; i++) if (items[i].Uid == 0) items[i].Uid = id * 100 + i;
            var u = new FieldAddUser { ObjectId = id, User = new UserBlock { Name = $"r{id}", CharacterId = 100 + id, Gender = 1, Job = 10 } };
            u.Stats[0].Health = 100; u.Stats[2].Health = 100;
            u.Position = new System.Numerics.Vector3(p * 150, 0, 0);
            u.Equips.AddRange(items);
            layer.Tracker.Events.Enqueue(new UserAddedEvent(0, u, false));
            live.Add(id);
        }
    }

    public override void _Process(double delta)
    {
        if (layer == null) return;
        frame++;
        if ((Time.GetTicksMsec() - started) / 1000.0 > TimeoutSeconds) { Done($"timed out in round {round + 1}"); return; }
        var bakes = layer.Bakes;
        if (bakes == null) { if (frame > 120) Done("no bake node (RemoteBakes off?)"); return; }
        if (removedAt >= 0)
        {
            // the removes are read by the layer's next frames
            if (frame - removedAt < 5) return;
            removedAt = -1;
            if (++round == Rounds)
            {
                int left = bakes.SkinConvCount();
                GD.Print($"remote bake skins: {left} entries kept once every player left, worst round over the live players: {worst}");
                Done(left > 0 ? $"{left} mesh and skin entries kept with no player left" : worst > 0 ? $"{worst} entries over the live players' meshes in a round" : null);
                return;
            }
            AddRound();
            return;
        }
        var keys = new HashSet<(Mesh, Skin)>();
        foreach (int id in live)
        {
            var s = layer.PcOf(id)?.Baked;
            if (s == null || !s.Baked) return;   // not all swapped in yet
            foreach (var sv in s.Saved) if (sv.Skin != null) keys.Add((sv.Mesh, sv.Skin));
        }
        int kept = bakes.SkinConvCount();
        GD.Print($"remote bake skins: round {round + 1}, {live.Count} players swapped in, {kept} entries kept for their {keys.Count} meshes and skins");
        worst = System.Math.Max(worst, kept - keys.Count);
        foreach (int id in live) layer.Tracker.Events.Enqueue(new UserRemovedEvent(0, id));
        removedAt = frame;
    }

    void Done(string fail)
    {
        GD.Print($"remote bake skins: {(fail == null ? "ok" : "FAIL " + fail)}");
        layer = null;
        GetTree().Quit(fail == null ? 0 : 1);
    }
}
