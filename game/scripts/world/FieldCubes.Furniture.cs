using Ms2.Ui;
using N = System.Numerics;

namespace Ms2Godot.World;

public sealed partial class FieldCubes
{
    /// <summary>
    /// The furniture cube's <c>firstPCBone</c> in the world for StateUseFurniture::vfunc_3 (stateusefurnituredata.cpp:230-241,
    /// <see cref="UseFurnitureState.BoneLookup"/>): the placed cube found by its key, its drawn NIF searched with
    /// <see cref="UseFurnitureState.FindModelBone"/> at the cube's placement. <c>NoNode</c> for a cube this layer does not
    /// draw. The answer is kept per cube and bone name (the cube does not move; a turn places it anew), so the per-frame
    /// call allocates nothing.
    /// </summary>
    public UseFurnitureState.BoneFind FurnitureBone(string cubeKey, string bone, out N.Vector3 position, out N.Matrix4x4 rotation)
    {
        position = default;
        rotation = N.Matrix4x4.Identity;
        var cube = string.IsNullOrEmpty(cubeKey) ? null : cells.Functions.Find(cubeKey);
        if (cube == null || !placed.TryGetValue(cube.CellKey, out var p) || p.Node == null) return UseFurnitureState.BoneFind.NoNode;
        bone ??= "";
        if (p.BoneName != bone)
        {
            p.BoneFound = UseFurnitureState.FindModelBone(p.Model, p.Entity.Transform, bone, out p.BonePos, out p.BoneRot);
            p.BoneName = bone;
        }
        position = p.BonePos;
        rotation = p.BoneRot;
        return p.BoneFound;
    }
}
