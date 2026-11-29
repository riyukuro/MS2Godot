using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/trigger_group.tscn): a trigger mesh's body changes group at runtime (the Trigger packet's
/// hide = group 5, show = its own group, TriggerCollider.SetGroup). RayQuery.Nearest caches a collider's group by instance id,
/// so a ray cast before the change must not keep the old group: hidden, the body is skipped (the ray reaches the floor under it);
/// shown again, it is hit. The field bodies also follow the field's process mode as the node bodies did (a field loads
/// Disabled): under a disabled parent, and when entering the tree under one, the body is out of the space (the floor is
/// hit); enabled again, it is hit. Quits 0 when every cast gives the expected collider.
/// </summary>
public partial class TriggerGroupCheck : Node3D
{
    const uint Ground = 1u << 3;
    CharacterBody3D self; StaticBody3D floor; FieldBuilder.TriggerCollider tc; Node3D holder; FieldBodies bodies;

    public override void _Ready()
    {
        var floor = new StaticBody3D { Position = new Vector3(0, -50, 0) };
        floor.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(200, 100, 200) } });
        floor.SetMeta(FieldBuilder.GroupMeta, 3);
        AddChild(floor);
        var holder = new Node3D();
        AddChild(holder);
        var bodies = new FieldBodies();
        holder.AddChild(bodies);
        var tc = new FieldBuilder.TriggerCollider { Group = 3 };
        tc.Body = bodies.Create(1u << 3, 0, 3);
        bodies.Add(tc.Body, new BoxShape3D { Size = new Vector3(200, 10, 200) }, new Transform3D(Basis.Identity, new Vector3(0, 40, 0)), new ShapeTag(""));
        var self = new CharacterBody3D(); AddChild(self);
        this.self = self; this.floor = floor; this.tc = tc; this.holder = holder; this.bodies = bodies;
        CallDeferred(nameof(Run));
    }

    async void Run()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        var space = GetWorld3D().DirectSpaceState;
        var rq = new RayQuery();
        ulong Cast() => rq.Nearest(space, new Vector3(0, 100, 0), new Vector3(0, -1000, 0), self.GetRid(), Ground)?.ColliderId ?? 0;
        ulong shown = Cast();
        tc.SetGroup(5);
        ulong hidden = Cast();
        tc.SetGroup(3);
        ulong again = Cast();
        holder.ProcessMode = ProcessModeEnum.Disabled;
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        ulong disabled = Cast();
        holder.RemoveChild(bodies);
        holder.AddChild(bodies);
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        ulong enteredDisabled = Cast();
        holder.ProcessMode = ProcessModeEnum.Inherit;
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        ulong enabled = Cast();
        ulong trigger = tc.Body.GetInstanceId(), ground = floor.GetInstanceId();
        bool ok = shown == trigger && hidden == ground && again == trigger && disabled == ground && enteredDisabled == ground && enabled == trigger;
        GD.Print($"trigger group: shown hits trigger {shown == trigger}, hidden hits floor {hidden == ground}, shown again hits trigger {again == trigger}, " +
                 $"disabled hits floor {disabled == ground}, entered disabled hits floor {enteredDisabled == ground}, enabled hits trigger {enabled == trigger}");
        GetTree().Quit(ok ? 0 : 1);
    }
}
