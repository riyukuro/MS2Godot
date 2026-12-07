namespace Ms2.Formats.World;

/// <summary>
/// A textureoverride part (TextureOverrideEffectParam / TextureOverrideEffect, textureoverrideeffectparam.cpp; type 0xf):
/// while it runs, every textured node of the owner shows the part's texture as its base texture, with its shader map 0
/// (the character material's control map) emptied (TextureLayer(2, property, texture, NULL), FUN_14184bbb0 @0x14184bbb0;
/// TextureLayer::vfunc_19 @0x14184b1a0, textureanimationdata.cpp:599-605). The scene side is the game's TextureOverrideEffect.
/// </summary>
public static class EffectTextureOverride
{
    /// <summary>Whether the part makes an effect: CEffectParam::vfunc_2 (effectservice.cpp:667-685) refuses a textureoverride
    /// that neither loops nor lasts; TextureOverrideEffect::vfunc_3 @0x14184b840 (:88-112) needs an owner. The texture
    /// itself is not tested there (a missing one gives a null layer texture).</summary>
    public static bool Makes(EffectPart part, bool hasOwner) =>
        part is { TypeId: EffectSkipTable.TypeTextureOverride } && hasOwner && (part.Loop || part.Duration > 0);

    /// <summary>The pack archive and entry of a "texturepath" (JoinPath("", path), relative to the resource root): the first
    /// two folders name the archive ("Model/Effect/Textures/x.dds" is Resource/Model/Effect's "textures/x.dds"), the rest
    /// lower case as the archives keep it; null for a path with fewer than three parts.</summary>
    public static (string Archive, string Entry)? Resolve(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        var parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3) return null;
        return ("Resource/" + parts[0] + "/" + parts[1], string.Join('/', parts, 2, parts.Length - 2).ToLowerInvariant());
    }
}
