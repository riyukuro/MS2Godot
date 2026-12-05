using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Net;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/effect_object.tscn, game data) of an effect object (CEffectObject, effectobject.cpp) made by
/// the one effect xml whose nif part names a kfm (the Soul Binder's Vision Torrent keep effect), kept on another player
/// through the field's effect service as a buff's keep effect is:
/// - the part makes no nif scene but an effect object node; after the part's start delay its kfm actor (the npc model's
///   meshes, its own skeleton) stands in the world at the effect root, with the part's scale;
/// - the object's id is the first free one and sits in the other player's set (CEffectObject::Init, PC::m_set1210);
/// - each frame the actor plays what the player's animation manager last asked for (vfunc_53), when the actor has it;
/// - the player's seek (PC::FUN_141663be0, the skill state's loop restart) lands the actor's sequence on the key, its
///   length when it has none; the cast's turn (FUN_141663d00) gives the object the player's rotation;
/// - the effect's stop frees the actor, takes the id out of the world and the player's set; the seek then reaches nothing;
/// - the caster leaving view and the field change free it the same way; another data set loads its own model; a part
///   with a nif file and a kfm makes both;
/// - the own player is the owner of the effect objects on its visual.
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when all hold, else 1.
/// </summary>
public partial class EffectObjectCheck : Node3D
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    const string Vision = "CH/Skill/SoulBinder/Eff_SoulBinder_VisionTorrent_Keep_02.xml";
    const string Kfm = "11001560_M_Vision";
    const int Other = Ms2.Audio.SoundMusicEffectState.CasterOtherPc;
    readonly List<string> fails = new();
    void Check(bool ok, string what) { if (!ok) fails.Add(what); }

    public override async void _Ready()
    {
        try { await Run(); }
        catch (System.Exception e) { fails.Add($"{e.GetType().Name}: {e.Message}\n{e.StackTrace}"); }
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "effect object: ok" : $"effect object: {fails.Count} FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task Run()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var field = new FieldStub(packs);
        AddChild(field);
        var fx = new RegionSkills(packs, builder);
        field.AddChild(fx);
        var layer = new RemoteLayer(field, builder, 1);
        var user = new FieldAddUser { ObjectId = 5, User = new UserBlock { Name = "r5", CharacterId = 105, Gender = 1, JobCode = 110 } };
        layer.Tracker.Events.Enqueue(new UserAddedEvent(0, user, false));
        layer._Process(0);
        var users = (System.Collections.IDictionary)typeof(RemoteLayer).GetField("users", Private).GetValue(layer);
        var r = users.Contains(5) ? users[5] : null;
        var visual = r != null ? (Node3D)r.GetType().GetField("Visual").GetValue(r) : null;
        var pc = r != null ? (RemotePc)r.GetType().GetField("Pc").GetValue(r) : null;
        Check(visual != null && pc != null, "no other player");
        if (fails.Count > 0) return;
        var at = EffectView.Client(visual.GlobalPosition);
        fx.ViewerOf = () => at;
        Check(EffectObjectOwners.Of(visual) == pc, "the other player's visual has no effect object owner");

        var world = EffectObjectWorld.Shared;
        int before = world.Count;
        int h = fx.SpawnOn(Vision, visual, Other);
        Check(h != 0 && fx.ObjectsSpawned == 1, $"the keep effect made {fx.ObjectsSpawned} effect objects (handle {h})");
        var node = Find(visual) ?? Find(fx);
        Check(node != null, "no effect object node on the player or in the world");
        if (fails.Count > 0) return;
        var parts = new EffectTable(packs).Get(Vision);
        float delay = 0;
        foreach (var p in parts) if (p.EffectObjectKfm.Length > 0) delay = p.StartDelay;
        // the delay passes, then a frame: the object is made and placed
        for (float t = 0; t <= delay + 0.05f; t += 0.05f) node.Step(0.05f);
        node.Step(0.016f);
        var obj = node.Object;
        Check(obj != null && node.Actor != null, "the object or its actor was not made after the start delay");
        if (fails.Count > 0) return;
        Check(obj.Id == EffectObjectWorld.FirstId + before && world.Find(obj.Id) == obj, $"the object's id {obj.Id:x}");
        Check(pc.EffectObjects.Contains(obj.Id) && obj.Owner == pc, "the other player's set does not hold the object");
        Check(obj.Scale == 1.3f && obj.Bird != null, $"the part's scale {obj.Scale} or bird {(obj.Bird == null ? "missing" : "made")}");
        int meshes = 0;
        foreach (var n in node.Actor.FindChildren("*", "MeshInstance3D", true, false)) meshes++;
        var sk = node.Actor.FindChildren("*", "Skeleton3D", true, false);
        Check(meshes > 0 && sk.Count > 0, $"the actor has {meshes} meshes and {sk.Count} skeletons");
        var root = node.GetChild<Node3D>(0);
        Check(node.Actor.GlobalPosition.DistanceTo(root.GlobalPosition) < 0.01f,
            $"the actor at {node.Actor.GlobalPosition}, the effect root at {root.GlobalPosition}");
        var sc = node.Actor.GlobalTransform.Basis.Scale;
        Check(Mathf.Abs(sc.X - 1.3f) < 1e-3f && Mathf.Abs(sc.Y - 1.3f) < 1e-3f && Mathf.Abs(sc.Z - 1.3f) < 1e-3f, $"the actor's scale {sc}");
        var player = node.Actor.GetNodeOrNull<AnimationPlayer>("Model/AnimationPlayer");
        Check(player != null, "the actor has no animation player");
        var model = EffectObjectModel.Get(packs, builder, Kfm);
        string asked = pc.AskedSequence;
        if (player != null && asked != null && model.Find(asked) >= 0)
            Check(player.IsPlaying() && player.CurrentAnimation == "e" + model.Find(asked),
                $"the actor plays {player.CurrentAnimation}, the player asked {asked}");
        GD.Print($"effect object: id {obj.Id:x}, {meshes} meshes, the player asked {asked ?? "-"} ({(asked != null ? model.Find(asked) : -1)}), "
            + $"actor plays {player?.CurrentAnimation}");

        // the seek: the actor's kfs have no "loopstart", so the sequence lands on its length
        const string seq = "Soulbinder_VisionTorrent_A";
        int id = model.Find(seq);
        Check(id >= 0, $"the kfm has no {seq}");
        int n0 = world.Seek(pc, seq, 1.5f, "loopstart");
        double len = model.ClipOf(packs, builder, id).Kf.Duration;
        // a clamped sequence put on its end has finished: it holds its last pose (the assigned animation at its length); a
        // looping one plays on at the seek's speed from the start of its next pass
        var clip = model.ClipOf(packs, builder, id);
        bool loops = clip.Anim.LoopMode != Godot.Animation.LoopModeEnum.None;
        Check(n0 == 1 && player.AssignedAnimation == "e" + id, $"the seek reached {n0}, assigned {player.AssignedAnimation}");
        if (loops)
            Check(player.IsPlaying() && Mathf.Abs(player.GetPlayingSpeed() - 1.5f) < 1e-4f && (player.CurrentAnimationPosition < 1e-3 || Mathf.Abs(player.CurrentAnimationPosition - len) < 1e-3),
                $"the looping sequence plays at {player.GetPlayingSpeed()} from {player.CurrentAnimationPosition}");
        else
            Check(!player.IsPlaying(), "the clamped sequence did not end at its length");
        GD.Print($"effect object: seek of {seq} (cycle {clip.Kf.Cycle}, {len:0.###} s) to no loopstart: {(loops ? "plays on" : "held at its end")}");
        Check(pc.States.EffectObjectSeek != null && pc.States.EffectObjectTurn != null, "the state machine's seek and turn are not wired");
        pc.States.EffectObjectTurn(90f);
        Check(obj.Direction == EffectObjectWorld.Yaw(90f), $"the turn gave {obj.Direction}");

        // the stop: the looping keep effect fades at once
        var actor = node.Actor;
        fx.FadeOut(h, 0);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check(!IsInstanceValid(node) && !IsInstanceValid(actor), "the effect object node or its actor outlived the effect");
        Check(obj.Freed && world.Find(obj.Id) == null && world.Count == before, $"the world still holds {world.Count - before} objects");
        Check(pc.EffectObjects.Count == 0, "the other player's set still holds the object");
        Check(world.Seek(pc, seq, 1f, "loopstart") == 0, "the seek reached a freed object");

        // a model is per data set (pack caches hold per-pack-set values): another pack set loads its own
        var otherPacks = new PackSet(Settings.DataDir);
        var otherModel = EffectObjectModel.Get(otherPacks, new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), otherPacks), Kfm);
        Check(otherModel != null && otherModel != model && EffectObjectModel.Get(packs, builder, Kfm) == model,
            "another data set got the first data set's effect object model");

        // a part with a nif file and a kfm makes both (vfunc_3 makes the object, then loads the part's nif)
        var both = (EffectPart)typeof(object).GetMethod("MemberwiseClone", Private).Invoke(parts.Find(p => p.EffectObjectKfm.Length > 0), null);
        both.FilePath = parts.Find(p => p.Type == "nif" && !string.IsNullOrEmpty(p.FilePath))?.FilePath;
        const string Both = "test/effect_object_both.xml";
        var cache = (Dictionary<string, List<EffectPart>>)typeof(EffectTable).GetField("cache", Private).GetValue(EffectTable.For(packs));
        lock (cache) cache[Both] = [both];
        int objects0 = fx.ObjectsSpawned;
        int hb = fx.SpawnOn(Both, visual, Other);
        var kept = (System.Collections.IDictionary)typeof(RegionSkills).GetField("kept", Private).GetValue(fx);
        var bothNodes = hb != 0 && kept.Contains(hb) ? (List<Node3D>)kept[hb] : null;
        Check(both.FilePath != null && fx.ObjectsSpawned == objects0 + 1 && bothNodes != null && bothNodes.Count == 2
            && bothNodes.Exists(n => n is EffectObjectNode) && bothNodes.Exists(n => n is EffectInstance),
            $"a part with a nif and a kfm made {fx.ObjectsSpawned - objects0} objects and {bothNodes?.Count ?? 0} nodes");
        fx.FadeOut(hb, 0);
        lock (cache) cache.Remove(Both);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        // the caster leaving view (~PC with its visual) frees the object and empties the world of it
        var leaving = await Made(fx.SpawnOn(Vision, visual, Other), visual, delay);
        layer.Tracker.Events.Enqueue(new UserRemovedEvent(0, 5));
        layer._Process(0);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check(leaving.obj != null && !IsInstanceValid(leaving.node) && leaving.obj.Freed && world.Count == before && pc.EffectObjects.Count == 0,
            $"the object outlived its caster leaving view (world holds {world.Count - before})");

        // the field change (the field's nodes freed with it) frees the object of a player still in view
        layer.Tracker.Events.Enqueue(new UserAddedEvent(0, new FieldAddUser { ObjectId = 6, User = new UserBlock { Name = "r6", CharacterId = 106, Gender = 1, JobCode = 110 } }, false));
        layer._Process(0);
        var r6 = users.Contains(6) ? users[6] : null;
        var visual6 = r6 != null ? (Node3D)r6.GetType().GetField("Visual").GetValue(r6) : null;
        var pc6 = r6 != null ? (RemotePc)r6.GetType().GetField("Pc").GetValue(r6) : null;
        Check(visual6 != null && pc6 != null, "no second other player");
        if (visual6 != null && pc6 != null)
        {
            var staying = await Made(fx.SpawnOn(Vision, visual6, Other), visual6, delay);
            Check(staying.obj != null && pc6.EffectObjects.Contains(staying.obj.Id), "the second player's object was not made");
            field.QueueFree();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Check(staying.obj != null && !IsInstanceValid(staying.node) && staying.obj.Freed && world.Count == before && pc6.EffectObjects.Count == 0,
                $"the object outlived the field (world holds {world.Count - before})");
        }

        // the own player owns the effect objects on its visual
        var own = new Player();
        var ownVisual = new Node3D { Name = "Visual" };
        own.AddChild(ownVisual);
        Check(EffectObjectOwners.Of(ownVisual) == own, "the own player's visual has no effect object owner");
        own.Free();
    }

    /// <summary>The object of a kept effect on <paramref name="visual"/>, after its start delay and a frame.</summary>
    async Task<(EffectObjectNode node, EffectObject obj)> Made(int handle, Node3D visual, float delay)
    {
        var node = handle != 0 ? Find(visual) : null;
        if (node == null) return (null, null);
        for (float t = 0; t <= delay + 0.05f; t += 0.05f) node.Step(0.05f);
        node.Step(0.016f);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        return (node, node.Object);
    }

    static EffectObjectNode Find(Node n)
    {
        if (n is EffectObjectNode e) return e;
        foreach (var c in n.GetChildren())
            if (Find(c) is { } f) return f;
        return null;
    }
}
