namespace Ms2.Formats.World;

/// <summary>
/// EffectNode::UpdateWorldData @0x1411a3720 (effectservice.cpp:971-983) for a root with onGround (<see cref="EffectPart.OnGround"/>):
/// after its world transform is made, a ray from <see cref="RayUp"/> above the world translate goes straight down
/// (CPhysXHelper::RayCastFixedDirection with mask 0: the default down groups 0x389, no length limit); on a hit the translate
/// becomes the hit point raised by <see cref="Lift"/>. Without a hit the root stays where it is.
/// </summary>
public static class EffectOnGround
{
    /// <summary>The ray's start above the root's world translate (client units).</summary>
    public const float RayUp = 60f;

    /// <summary>The hit entity's PropCollisionGroup (property 0xada5c5d2) that raises the root 50 more.</summary>
    public const int RaisedGroup = 8;

    /// <summary>The height above the hit the root goes to: 1, and 50 more when the hit entity's group is
    /// <see cref="RaisedGroup"/>.</summary>
    public static float Lift(int hitGroup) => hitGroup == RaisedGroup ? 51f : 1f;
}
