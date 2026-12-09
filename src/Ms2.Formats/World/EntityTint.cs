namespace Ms2.Formats.World;

/// <summary>
/// The colour a placed entity draws its materials with. GetEntityColor @0x1413fa320 reads the entity's MaterialColor with
/// 180/255 grey as the default, and SetEntityTint @0x141568ac0 (ApplyEntityTint @0x141568a90, MeshInstancing::Init for an
/// instancing batch's source entity) sets that colour as the diffuse and the ambient of every NiMaterialProperty under the
/// entity's scene, except when it is exactly 180/255 grey in all three channels (a float compare): then the NIF materials keep
/// their own diffuse and ambient. The grey is both the default and a common placed value, so most field objects draw with
/// their NIF material colours (often diffuse 1.0 over ambient 0.588), not with 0.706 for both.
/// SetEntityTint also needs the entity's model to contain flat model 0x2ea80520, MS2MapProperties (ContainsModel, the
/// scene-graph tracked entities, worldservice_1.cpp:10296); without it the materials keep their own colours too.
/// </summary>
public static class EntityTint
{
    /// <summary>The default and the "no tint" colour: 180/255 (GetEntityColor's initial value, SetEntityTint's skip test).</summary>
    public const float Grey = 180f / 255f;

    /// <summary>The tint SetEntityTint applies to <paramref name="e"/>'s materials, or null when it leaves them alone (no
    /// MS2MapProperties model, no MaterialColor, or MaterialColor exactly 180/255 grey).</summary>
    public static (float R, float G, float B)? Of(FieldEntity e)
    {
        if (!e.HasMixin("MS2MapProperties")) return null;
        var c = e.Numbers("MaterialColor");
        if (c == null || c.Length < 3) return null;
        float r = (float)c[0], g = (float)c[1], b = (float)c[2];
        return r == Grey && g == Grey && b == Grey ? null : (r, g, b);
    }
}
