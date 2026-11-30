using System.Collections.Generic;
using Godot;

namespace Ms2Godot;

/// <summary>
/// Server stand-in: the ground the official server places npcs on, in a physics space of its own that only the npc
/// ground cast queries (<see cref="FieldNpcs"/>). It holds the server's collider of every entity, the same shapes the
/// world uses: a PhysXWhitebox's box, a GeneratePhysX mesh's box only (not its NIF's PhysX meshes), any other mesh's NIF
/// PhysX meshes (one-sided, as in the world). Fluids are left out, and entities with DisableCollision set count, which
/// the world leaves out: a spawn point over a grating or an invisible box stands on it. No layer of the world is read,
/// so the npc ground does not change with the world's collision layers. Built off the tree with the field; the space
/// and its body exist while the node is in the tree. The client casts no npc ground of its own: OnFieldAddNpc
/// (@0x141718cf0, scenestategame.cpp:3533-3584) and CNpc::ApplySyncBlock (npcactorandvibrate.cpp:913,965) place an npc
/// at the packet's position + 4 z. STILL-OPEN: whether the server drops a trigger mesh the Trigger packet hides (kept here).
/// </summary>
public sealed partial class NpcGroundSpace : Node3D
{
    static readonly StringName Meta = "ms2_npc_ground_space";

    readonly List<(Shape3D shape, Transform3D xform)> shapes = new();
    readonly RayQuery ray = RayQuery.CastRay();
    // the bodies made at run time (AddBody: a placed cube), freed with the space
    readonly HashSet<Rid> live = new();
    // the shapes of the static body turned off (a map cube a placed cube took or the area rule hid); kept for the next tree entry
    readonly HashSet<int> disabled = new();
    Rid space, body;

    /// <summary>The number of shapes added.</summary>
    public int Count => shapes.Count;

    /// <summary>A ground shape placed at <paramref name="xform"/> in this node's space; its index, for <see cref="SetShapeDisabled"/>.</summary>
    public int Add(Shape3D shape, Transform3D xform)
    {
        shapes.Add((shape, xform));
        return shapes.Count - 1;
    }

    /// <summary>Turns a shape added by <see cref="Add"/> off or on (world/FieldCubes: the map cube's collider leaves with the cube
    /// and returns with it); kept while the node is out of the tree.</summary>
    public void SetShapeDisabled(int shape, bool off)
    {
        if (shape < 0 || shape >= shapes.Count) return;
        if (off ? !disabled.Add(shape) : !disabled.Remove(shape)) return;
        if (body.IsValid) PhysicsServer3D.BodySetShapeDisabled(body, shape, off);
    }

    /// <summary>For the scene check: the shape at <paramref name="shape"/> is turned off.</summary>
    public bool ShapeDisabled(int shape) => disabled.Contains(shape);

    /// <summary>A body of its own made at run time (world/FieldCubes: a placed cube's collider), holding
    /// <paramref name="shape"/> at <paramref name="xform"/> in this node's space; freed by <see cref="RemoveBody"/> or with the
    /// space. An invalid Rid while the node is out of the tree.</summary>
    public Rid AddBody(Shape3D shape, Transform3D xform)
    {
        if (!space.IsValid) return default;
        var b = PhysicsServer3D.BodyCreate();
        PhysicsServer3D.BodySetMode(b, PhysicsServer3D.BodyMode.Static);
        PhysicsServer3D.BodyAddShape(b, shape.GetRid(), GlobalTransform * xform);
        PhysicsServer3D.BodySetSpace(b, space);
        live.Add(b);
        return b;
    }

    /// <summary>Another shape on a run-time body (<see cref="AddBody"/>).</summary>
    public void AddShape(Rid b, Shape3D shape, Transform3D xform)
    {
        if (live.Contains(b)) PhysicsServer3D.BodyAddShape(b, shape.GetRid(), GlobalTransform * xform);
    }

    /// <summary>Frees a run-time body (<see cref="AddBody"/>).</summary>
    public void RemoveBody(Rid b)
    {
        if (live.Remove(b)) PhysicsServer3D.FreeRid(b);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationPredelete) shapes.Clear();
    }

    public override void _EnterTree()
    {
        space = PhysicsServer3D.SpaceCreate();
        PhysicsServer3D.SpaceSetActive(space, true);
        body = PhysicsServer3D.BodyCreate();
        PhysicsServer3D.BodySetMode(body, PhysicsServer3D.BodyMode.Static);
        var at = GlobalTransform;
        foreach (var (shape, xform) in shapes) PhysicsServer3D.BodyAddShape(body, shape.GetRid(), at * xform);
        foreach (int off in disabled) PhysicsServer3D.BodySetShapeDisabled(body, off, true);
        // the space is set after the shapes, so they are in its broadphase at once: the npcs are spawned before the
        // first physics step
        PhysicsServer3D.BodySetSpace(body, space);
        GetWorld3D().SetMeta(Meta, this);
    }

    public override void _ExitTree()
    {
        var world = GetWorld3D();
        if (world != null && world.HasMeta(Meta) && world.GetMeta(Meta).AsGodotObject() == this) world.RemoveMeta(Meta);
        PhysicsServer3D.FreeRid(body);
        foreach (var b in live) PhysicsServer3D.FreeRid(b);
        live.Clear();
        PhysicsServer3D.FreeRid(space);
        body = space = default;
    }

    /// <summary>The first ground surface on the segment <paramref name="from"/> to <paramref name="to"/> (global),
    /// or null when there is none.</summary>
    public static Vector3? Hit(World3D world, Vector3 from, Vector3 to) => Of(world)?.Hit(from, to);

    /// <summary>The npc ground space of <paramref name="world"/>'s field, or null when it has none.</summary>
    public static NpcGroundSpace Of(World3D world)
    {
        if (world == null || !world.HasMeta(Meta)) return null;
        using var v = world.GetMeta(Meta);
        return v.AsGodotObject() as NpcGroundSpace;
    }

    /// <summary>The first ground surface on the segment <paramref name="from"/> to <paramref name="to"/> (global) in this
    /// space, or null when there is none or the space is gone (one thread: the main loop's).</summary>
    public Vector3? Hit(Vector3 from, Vector3 to)
    {
        if (!space.IsValid) return null;
        ray.Query.From = from;
        ray.Query.To = to;
        using var hit = PhysicsServer3D.SpaceGetDirectState(space).IntersectRay(ray.Query);
        return hit.Count == 0 ? null : (Vector3)hit[PhysicsKeys.Position];
    }
}
