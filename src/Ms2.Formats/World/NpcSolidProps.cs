namespace Ms2.Formats.World;

/// <summary>
/// The npcs that are solid props: objects whose row has a capsule much larger than the model (the Stellar Chest and the Lumina
/// cube in Tria, capsule radius 110 round a model 136 wide) and no terrain box, so the player slid off the capsule's dome and
/// could be put inside the model. Their body is a box the size of the model's own mesh, in the terrain group the player stands
/// on and stops at (<see cref="NpcRow.HasTerrainBox"/> rows do the same with the row's collision size); the capsule leaves the
/// player's sweep. Keyed by the model name, so no other npc changes.
/// </summary>
public static class NpcSolidProps
{
    /// <summary>A box in centimetres, the model's mesh bounds: width along x, depth along the other floor axis, height up from the feet.</summary>
    public readonly record struct Box(float Width, float Depth, float Height);

    /// <summary>The model name of the Stellar Chest (npc 11004215, 11004448).</summary>
    public const string StellarChest = "11004215_chest";
    /// <summary>The model name of the Lumina cube (npc 11004216).</summary>
    public const string LuminaCube = "11004216_chest";

    /// <summary>
    /// The bounds of the chest mesh in both models' nif (the mesh named like the model: x -68..68, y -65.1..72.1, z 0..143.7 in the
    /// nif's own cm; the model's effect planes are larger and not solid). Both models' meshes have the same bounds
    /// (<c>NpcSolidPropsTests</c> checks them against the data).
    /// </summary>
    public static readonly Box Chest = new(136f, 137.2f, 143.7f);

    /// <summary>The solid box of a row's model, or null for any other npc.</summary>
    public static Box? For(string kfm) => kfm switch
    {
        StellarChest or LuminaCube => Chest,
        _ => null,
    };
}
