using Godot;
using Ms2.Formats.World;
using Ms2Godot.Movement;

namespace Ms2Godot.Net;

/// <summary>
/// The ground an onGround effect root goes to (<see cref="EffectOnGround"/>, EffectNode::UpdateWorldData,
/// effectservice.cpp:971-983). The client snaps the root every frame; a root under the world effect root (attach type 0, or
/// an effect at a place) has a fixed world transform, so one snap at its start puts it where every later frame would. Each
/// field collider stands for an entity, its group the entity's PropCollisionGroup.
/// </summary>
static class EffectGround
{
    static RayQuery ray;

    /// <summary>The place a root at the world point <paramref name="root"/> goes to; false (and the point as it is) when
    /// the ray hits nothing.</summary>
    public static bool Snap(World3D world, Vector3 root, out Vector3 ground)
    {
        ground = root;
        if (world == null) return false;
        ray ??= RayQuery.CastRay(MoveConfig.DownRayGroups);
        var from = root + Vector3.Up * EffectOnGround.RayUp;
        if (ray.Nearest(world.DirectSpaceState, from, from + Vector3.Down * MoveConfig.UnlimitedRay, default, MoveConfig.DownRayGroups) is not { } hit)
            return false;
        ground = hit.Position + Vector3.Up * EffectOnGround.Lift(ColliderGroups.Of(hit.ColliderId));
        return true;
    }

    /// <summary><paramref name="place"/> (a root's transform under <paramref name="host"/>, its file translate
    /// <paramref name="fileAt"/> under that) moved so the root's world translate is on the ground.</summary>
    public static Transform3D OnGround(Transform3D place, Node3D host, Vector3 fileAt)
    {
        var w = host.GlobalTransform;
        var root = w * place * fileAt;
        if (!Snap(host.GetWorld3D(), root, out var ground)) return place;
        place.Origin += w.Basis.Inverse() * (ground - root);
        return place;
    }
}
