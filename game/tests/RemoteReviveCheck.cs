using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Net;
using V3 = System.Numerics.Vector3;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/remote_revive.tscn) of another player's death and revival in view: once it stands again, its
/// name tag is where it was before it died, on the engine's poses and on the skeleton, whether the revival's own motion
/// was seen or the first record after the death is already the idle's, and with a short and a long time dead. One is put
/// above the ground (a server that revives at a field's spawn point does it), so that a fall and a landing are the first
/// records: it comes down again.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class RemoteReviveCheck : Node3D
{
    readonly List<string> fails = new();
    PackSet packs;

    public override async void _Ready()
    {
        bool poses = Settings.NativePlayerPoses;
        try
        {
            packs = PackSet.Shared(Settings.DataDir);
            foreach (bool posed in new[] { false, true })
            {
                Settings.NativePlayerPoses = posed;
                await Run(posed);
            }
        }
        catch (Exception e) { fails.Add(e.ToString()); }
        Settings.NativePlayerPoses = poses;
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "remote revive: ALL OK" : $"remote revive: {fails.Count} failed");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async System.Threading.Tasks.Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

    async System.Threading.Tasks.Task Wait(int ms)
    {
        for (ulong until = Time.GetTicksMsec() + (ulong)ms; Time.GetTicksMsec() < until;) await Frame();
    }

    async System.Threading.Tasks.Task Run(bool posed)
    {
        var field = new FieldStub(packs);
        AddChild(field);
        var floor = new StaticBody3D { CollisionLayer = 1, Position = new Vector3(0, -75f, 0) };
        floor.SetMeta(FieldBuilder.GroupMeta, 0);
        var top = new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(6000, 150, 6000) } };
        FieldBuilder.TagGround(top, "stone");
        floor.AddChild(top);
        field.AddChild(floor);
        var layer = new RemoteLayer(field, new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs), 1) { ItemExists = _ => true };
        layer.Tracker.Entered(1);
        layer.Numbered = (_, _, _) => { };
        layer.OwnPosition = () => V3.Zero;
        await Frame();
        foreach (var (id, revival, deadMs, lift) in new[] { (20, true, 3000, 0), (21, false, 3000, 0), (22, false, 300, 0), (23, true, 1000, 174) })
        {
            var u = new FieldAddUser { ObjectId = id, Position = new V3((id - 20) * 600, 0, 2), User = new UserBlock { Name = "r" + id, CharacterId = 1000 + id, Gender = (byte)(id & 1), Job = 10 } };
            u.Stats[0].Health = 100; u.Stats[2].Health = 100;
            var (items, _) = Look.StarterLook.Build(packs, u.User.Gender, 10, new Dictionary<string, int>(), 0);
            for (int i = 0; i < items.Count; i++) items[i].Uid = id * 100 + i;
            u.Equips.AddRange(items);
            layer.Tracker.AddUser(new UserAddedEvent(0, u, false));
            for (ulong until = Time.GetTicksMsec() + 20000; !layer.HasUser(id) && Time.GetTicksMsec() < until;) await Frame();
            int sync = 0;
            void State(byte state, int z = 2) => layer.Tracker.Events.Enqueue(new UserMovedEvent(0, id, false, new V3((id - 20) * 600, 0, z), 0,
                new StateSync { State = state, Position = new Vector3S((short)((id - 20) * 600), 0, (short)z), SyncNumber = ++sync }));
            State(1);
            await Wait(1500);
            var before = Tag(layer, id);
            layer.Tracker.Events.Enqueue(new UserDeadEvent(0, id, false));
            State(12);
            await Wait(deadMs);
            var dead = Tag(layer, id);
            layer.Tracker.Events.Enqueue(new UserRevivalEvent(0, id, 0));
            if (lift > 0) { State(5, 2 + lift); await Wait(200); State(4); await Wait(20); }
            else if (revival) { State(24); await Wait(2500); }
            for (int k = 0; k < 5; k++) { State(1); await Wait(300); }
            var after = Tag(layer, id);
            float feet = layer.NodeOf(id).GlobalPosition.Y;
            GD.Print(string.Create(CultureInfo.InvariantCulture, $"remote revive: {(posed ? "poses" : "skeleton")} {id} revival {revival} dead {deadMs} ms: tag {before.Y:F3}, dead {dead.Y:F3}, after {after.Y:F3}, feet {feet:F3}"));
            if (before.DistanceTo(after) > 1.5f)   // a step on the ground: the controller's skin
                fails.Add($"{(posed ? "posed" : "skeleton")} player {id}: the name tag is at {after} after the revival, {before} before the death");
        }
        layer.QueueFree();
        field.QueueFree();
        await Frame();
    }

    static Vector3 Tag(RemoteLayer l, int id)
    {
        var users = typeof(RemoteLayer).GetField("users", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(l);
        var r = users!.GetType().GetProperty("Item")!.GetValue(users, new object[] { id });
        return ((Func<Vector3>)r!.GetType().GetField("Anchor", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(r))!();
    }
}
