using System.Collections.Generic;
using System.Reflection;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/remote_spawn.tscn, game data) of the other players' layer on a stone floor:
/// - OnAddUser's spawn point (scenestategame.cpp:11138, 11174-11181): the ray's hit raised by 25 when the PC capsule there
///   overlaps nothing, else the packet's point raised by 25. CPhysXHelper::CheckCapsuleOverlap has no sides, so a field
///   mesh triangle met from behind (the two-sided overlap space) counts as an overlap.
/// - A frame longer than a quarter second (a field load) is cut to it for the other players as for the own player
///   (Player.Step): a 1 s frame moves a falling PC by the gravity step of a 0.25 s one.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class RemoteSpawnCheck : Node3D
{
    readonly List<string> fails = new();
    RemoteLayer layer;
    RemotePc pc;
    int frame;

    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var floor = new StaticBody3D { CollisionLayer = 1, Position = new Vector3(0, -50, 0) };
        floor.SetMeta(FieldBuilder.GroupMeta, 0);
        var cs = new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(4000, 100, 4000) } };
        FieldBuilder.TagGround(cs, "stone");
        floor.AddChild(cs);
        AddChild(floor);
        // a mesh the capsule at (1000, 25, 0) meets only in the two-sided overlap space (as a one-sided triangle from behind)
        var two = new TwoSidedSpace();
        two.Add(new BoxShape3D { Size = new Vector3(40, 40, 40) }, new Transform3D(Basis.Identity, new Vector3(1000, 60, 0)), 0);
        AddChild(two);
        var field = new FieldStub(packs);
        AddChild(field);
        layer = new RemoteLayer(field, builder, 1);   // the layer adds itself to the field
        layer.SetProcess(false);   // stepped here, with the frame times the check picks
    }

    public override void _PhysicsProcess(double delta)
    {
        frame++;
        try { Step(); }
        catch (System.Exception e) { Done($"{e.GetType().Name}: {e.Message}\n{e.StackTrace}"); }
    }

    void Step()
    {
        if (frame < 3) return;
        if (frame == 3)
        {
            var clear = layer.SpawnPoint(new Vector3(0, 100, 0));
            var blocked = layer.SpawnPoint(new Vector3(1000, 100, 0));
            if (Mathf.Abs(clear.Y - 25f) > 1f) fails.Add($"spawn on the clear floor at y {clear.Y:0.#}, want 25 (the hit raised by 25)");
            if (Mathf.Abs(blocked.Y - 125f) > 1f)
                fails.Add($"spawn under a two-sided mesh at y {blocked.Y:0.#}, want 125 (the packet's point raised by 25)");
            GD.Print($"remote spawn: clear y {clear.Y:0.#}, under a two-sided mesh y {blocked.Y:0.#}");
            var user = new FieldAddUser { ObjectId = 5, User = new UserBlock { Name = "r5", CharacterId = 105, Gender = 1, JobCode = 110 } };
            layer.Tracker.Events.Enqueue(new UserAddedEvent(0, user, false));
            layer._Process(0);
            var users = (System.Collections.IDictionary)typeof(RemoteLayer).GetField("users", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(layer);
            var r = users.Contains(5) ? users[5] : null;
            pc = (RemotePc)r?.GetType().GetField("Pc").GetValue(r);
            if (pc == null) { Done("no other player"); return; }
            pc.Body.Position = new Vector3(pc.Body.Position.X, 5000f, pc.Body.Position.Z);   // falling from far above the floor
            return;
        }
        if (frame < 20) { layer._Process(1f / 60f); return; }
        if (frame == 20)
        {
            if (pc.OnGround) { Done("landed before the long frame"); return; }
            // the fall's step over a frame dt with the fall timer at a (RemotePc.Move): (g a + g dt / 2) dt
            float a = (float)typeof(RemotePc).GetField("airTime", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(pc);
            float g = pc.Gravity;
            float y = pc.Body.Position.Y;
            layer._Process(1.0);
            float drop = y - pc.Body.Position.Y;
            float cut = -(g * a + 0.5f * g * 0.25f) * 0.25f, uncut = -(g * a + 0.5f * g) * 1f;
            GD.Print($"remote frame cut: a 1 s frame dropped {drop:0.##} (a 0.25 s step {cut:0.##}, an uncut one {uncut:0.##})");
            if (cut <= 0f || Mathf.Abs(drop - cut) > 0.5f)
                fails.Add($"a 1 s frame dropped {drop:0.##}, want {cut:0.##} (the 0.25 s cut; uncut {uncut:0.##})");
        }
        Done(null);
    }

    void Done(string fail)
    {
        if (fail != null) fails.Add(fail);
        SetPhysicsProcess(false);
        bool ok = fails.Count == 0;
        GD.Print($"remote spawn: {(ok ? "ok" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(ok ? 0 : 1);
    }
}
