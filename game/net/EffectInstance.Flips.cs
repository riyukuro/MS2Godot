using System;
using Godot;
using Ms2.Formats.Model;

namespace Ms2Godot.Net;

/// <summary>
/// The flipbooks' frames as one texture array. NiFlipController::UpdateValue (NiFlipController.cpp:167-210) puts the frame's
/// texture on the map. A texture set on a material makes the engine free and make the material's uniform set and look at every
/// draw that uses it again; sixty hit effects with seven flipbooks each did so together thirty times a second. With all frames
/// in one array the frame is a number in the material's buffer, as the opacity beside it. A flipbook whose files are missing or
/// differ in size or format has no array and keeps setting its textures (the frame number stays below 0 then).
/// </summary>
public sealed partial class EffectInstance
{
    const string FlipName = " flip";

    /// <summary>The maps a flip form can read from an array: the three the glow mask draws too.</summary>
    static readonly (string Tex, string Flip, string At)[] FlipReads = { ("tex", "tex_flip", "tex_at"), ("glow_tex", "glow_flip", "glow_at"), ("detail_tex", "detail_flip", "detail_at") };

    // map_tex (ms2_map_tex.gdshaderinc) on a layer of an array, the map's own texture while there is no layer: the same reads
    // through the same clamp and filter modes
    const string FlipDecl = @"
vec4 map_flip_lod2(sampler2DArray s, vec3 o, int cl, float l) {
    float l0 = floor(l);
    vec4 c = textureLod(s, vec3(map_hold(o.xy, cl, textureSize(s, int(l0)).xy), o.z), l0);
    return l > l0 ? mix(c, textureLod(s, vec3(map_hold(o.xy, cl, textureSize(s, int(l0) + 1).xy), o.z), l0 + 1.0), l - l0) : c;
}
vec4 map_flip(sampler2D s, sampler2DArray a, float at, vec2 o, int cl, int fl) {
    if (at < 0.0) return map_tex(s, o, cl, fl);
    if (fl == 0) {
        ivec2 size = max(textureSize(a, 0).xy, ivec2(1));
        vec2 u = vec2((cl & 1) != 0 ? clamp(o.x, 0.0, 1.0) : fract(o.x), (cl & 2) != 0 ? clamp(o.y, 0.0, 1.0) : fract(o.y));
        return texelFetch(a, ivec3(min(ivec2(u * vec2(size)), size - ivec2(1)), int(at)), 0);
    }
    if (fl == 1) return textureLod(a, vec3(map_hold(o, cl, textureSize(a, 0).xy), at), 0.0);
    if (cl == 0) return texture(a, vec3(o, at));
#ifdef RT
    return textureLod(a, vec3(map_hold(o, cl, textureSize(a, 0).xy), at), 0.0);
#else
    return map_flip_lod2(a, vec3(o, at), cl, textureQueryLod(a, o).x);
#endif
}
";

    /// <summary>A finished mesh or mask form's text as its flip form.</summary>
    static string WithFlip(string code, bool flip)
    {
        if (!flip) return code;
        string uniforms = "";
        foreach (var (t, f, a) in FlipReads)
        {
            string read = "map_tex(" + t + ", ";
            if (!code.Contains(read, StringComparison.Ordinal)) continue;
            code = code.Replace(read, "map_flip(" + t + ", " + f + ", " + a + ", ", StringComparison.Ordinal);
            uniforms += "uniform sampler2DArray " + f + " : repeat_enable, filter_linear_mipmap;\nuniform float " + a + " = -1.0;\n";
        }
        return code.Replace(MapDecl, MapDecl + "\n" + uniforms + FlipDecl, StringComparison.Ordinal);
    }

    // under a character material custom map 0 is the dye (SurfaceSetup), never the base
    static string BaseKeyOf(EffectMesh em) => em.Mesh.Textures.ContainsKey("base") || em.CharacterMaterial ? "base" : "shader0";

    /// <summary>Whether flipbook <paramref name="f"/> of a mesh that draws in a flip form is asked for as an array.</summary>
    internal static bool ArrayFlip(EffectMesh em, FlipAnim f) =>
        f.Ctl.Active && f.Sources is { Length: > 1 } && (f.Slot == BaseKeyOf(em) || f.Slot is "glow" or "detail") && Array.TrueForAll(f.Sources, static s => !string.IsNullOrEmpty(s));

    /// <summary>Whether a mesh draws in the flip form. From the mesh alone, so that the worker that readies the forms and the
    /// build agree: the standard technique without a lit surface or a morph, whose clones do not keep their values on their
    /// instances (<see cref="EachOwn"/>).</summary>
    internal static bool FlipForm(EffectMesh em)
    {
        if (em.Flips.Count == 0 || em.Ho != null || em.Surface || em.Morph != null || em.Mesh.Shimmer || EachOwn(em)) return false;
        foreach (var f in em.Flips) if (ArrayFlip(em, f)) return true;
        return false;
    }

    /// <summary>Whether a leader (<see cref="Leader"/>) draws the mesh in a form of its own, which sets its frames as textures.</summary>
    internal static bool LeaderSwaps(EffectScene s, EffectMesh em) => CopyFormOf(s, em) != CopyForm.Still;

    static (StringName Tex, StringName At) FlipArrayParam(StringName map) =>
        map == FxParam.Tex ? (FxParam.TexFlip, FxParam.TexAt) : map == FxParam.GlowTex ? (FxParam.GlowFlip, FxParam.GlowAt) : (FxParam.DetailFlip, FxParam.DetailAt);

    /// <summary>The frame of a flipbook with an array: its layer's number to the mesh and its glow mask. Its alpha-tested
    /// shadow twin, a rare one, takes the texture.</summary>
    static void SetLayer(MeshState ms, FlipState f, int idx)
    {
        int layer = f.Layers[idx];
        if (layer == f.Layer) return;
        f.Layer = layer;
        ms.Mat.SetShaderParameter(f.AtParam, (float)layer);
        if (f.Twin) ms.Glow?.SetShaderParameter(f.AtParam, (float)layer);
        if (f.Param != FxParam.Tex || ms.Caster == null) return;
        f.Frames.Load(f.From, f.Def);
        if (f.Frames.T[idx] != null) ms.Caster.SetShaderParameter(f.Param, f.Frames.V[idx]);
    }

    /// <summary>The base map set from outside (<see cref="SetMeshBaseTexture"/>) shows until the flipbook's next frame: the frame
    /// it takes the place of, before the first step the one of the mesh's own base map, counts as the one drawn.</summary>
    static void ClearBaseLayer(MeshState ms)
    {
        if (ms.Flips == null) return;
        foreach (var f in ms.Flips)
        {
            if (f.Layers == null || f.Param != FxParam.Tex) continue;
            if (f.Layer < 0)
            {
                string own = ms.Def.Mesh.Textures.GetValueOrDefault(ms.BaseKey);
                int i = string.IsNullOrEmpty(own) ? 0 : Array.FindIndex(f.Def.Sources, s => s.Equals(own, StringComparison.OrdinalIgnoreCase));
                if (i >= 0) f.Layer = f.Layers[i];
            }
            ms.Mat.SetShaderParameter(f.AtParam, -1f);
            ms.Glow?.SetShaderParameter(f.AtParam, -1f);
        }
    }
}
