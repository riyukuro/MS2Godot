using Godot;

namespace Ms2Godot;

/// <summary>Frees physics server bodies without the shape cost of a plain FreeRid.</summary>
public static class PhysicsBodies
{
    /// <summary>
    /// Frees <paramref name="body"/>, a body made with PhysicsServer3D.BodyCreate, as PhysicsServer3D.FreeRid does. The godot
    /// physics server's free_rid takes a body's shapes off from index 0, and each removal walks and moves the shapes after it,
    /// so a body of n shapes costs O(n squared): a field's ground body (several thousand shapes) took about 230 ms of the frame
    /// the field was swapped. Here the body leaves its space first (every shape leaves the broadphase in one pass), then its
    /// shapes go from the last one, which moves nothing, so the cost is O(n).
    /// </summary>
    public static void Free(Rid body)
    {
        if (!body.IsValid) return;
        PhysicsServer3D.BodySetSpace(body, default);
        for (int i = PhysicsServer3D.BodyGetShapeCount(body) - 1; i >= 0; i--) PhysicsServer3D.BodyRemoveShape(body, i);
        PhysicsServer3D.FreeRid(body);
    }
}
