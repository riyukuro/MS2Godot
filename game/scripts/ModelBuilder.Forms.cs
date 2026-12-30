using System;
using System.Collections.Generic;
using Godot;
using Ms2.Formats.Model;

namespace Ms2Godot;

// Which shader forms a mesh can draw in, from the model alone: what a worker makes ready before the model is shown
// (ReadyShaders) and what the list of all forms is made from (ShaderFormList, tests/ShaderFormScan). One place, so that a
// form the builders come to use is in both.
public sealed partial class ModelBuilder
{
    /// <summary>When a mesh draws in a form: with its first frame, with the first frame of a body that fades in, later in its life
    /// (a fade, a sequence's texture transform, the chaos light layer of a hit; the forms of a fade in are among these), or as a copy
    /// something else makes of it (a portrait; a chaos light layer over any other state).</summary>
    internal enum FormUse { First, FadeIn, Later, Copy }

    /// <summary>The forms character-path mesh <paramref name="m"/> draws in at <paramref name="use"/>, each with the vertex format
    /// it is drawn from, as <see cref="Build(ModelData, string)"/> and <see cref="Attached"/> give them. Any thread.</summary>
    /// <param name="plain">the forms posed by a skeleton</param>
    /// <param name="baked">the forms posed from a pose texture (<see cref="BakedForm"/>)</param>
    internal static void CharacterFormsOf(ModelMesh m, bool plain, bool baked, FormUse use, Action<Shader, ulong> take)
    {
        if (m.Lines) return;
        if (m.Shimmer) { ShimmerFormsOf(m, use, take); return; }
        bool uv2 = DetailOnUv2(m);
        void One(Shader s, bool bones)
        {
            if (s != null) take(s, FormOf(m, uv2, bones: bones));
        }
        void Both(Shader s)
        {
            if (s == null) return;
            if (plain) One(s, false);
            if (baked) One(BakedForm(s), true);
        }
        void Fading(Shader twin)
        {
            if (twin == null) return;
            if (plain) One(GlowFadeForm(twin, m.ZWrite), false);
            if (baked) One(GlowFadeForm(BakedForm(twin), m.ZWrite), true);
        }
        bool seqDriven = m.HasAlphaController || HasSeqFlip(m);
        var own = CharacterShader(m);
        if (seqDriven) own = InstanceForm(own);
        var glow = HasGlowTwinInField(m) ? GlowVariant(CullDefine(m), m.AlphaBlendOn, m.ZWrite, seqDriven, GlowModes(m), NightGlowTwin(m)) : null;
        Shader ChaosTwin() => GlowPass.InFields && glow == null && Net.ChaosLightEffect.TakesLayer(m)
            ? GlowVariant(CullDefine(m), m.AlphaBlendOn, m.ZWrite, false, GlowModes(m)) : null;
        switch (use)
        {
            case FormUse.First:
                Both(own);
                Both(glow);
                if (m.Blend != BlendForm.Opaque && ShadowCullingKeeps(m)) Both(CharacterShaderOf(CullMode(m), ""));
                break;
            case FormUse.FadeIn or FormUse.Later:
                if (Fades(m))
                {
                    Both(InstanceForm(FadeForm(m, own)));
                    Fading(glow);
                }
                if (use == FormUse.FadeIn) break;
                if (m.HasSeqUv)
                {
                    Both(SeqUvForm(own));
                    Both(SeqUvForm(glow));
                    if (Fades(m)) Fading(SeqUvForm(glow));
                }
                // a hit puts a chaos light layer on every mesh of the body (ChaosLayers): the mesh draws in its instance form and
                // the glow twin made for it shows, in the frame of the hit
                if (Net.ChaosLightEffect.TakesLayer(m)) Both(InstanceForm(own));
                if (ChaosTwin() is { } named)
                {
                    Both(named);
                    if (Fades(m)) Fading(named);   // the build names it too (Attached)
                }
                break;
            case FormUse.Copy:
                Both(InstanceForm(own));
                Both(InstanceForm(glow));
                if (m.HasSeqUv)
                {
                    Both(InstanceForm(SeqUvForm(own)));
                    if (Fades(m)) Both(SeqUvForm(InstanceForm(FadeForm(m, own))));
                }
                // the glow twin a chaos light layer makes for a mesh without one (ChaosLayers)
                if (ChaosTwin() is { } chaos)
                {
                    Both(chaos);
                    Both(InstanceForm(chaos));
                    if (Fades(m)) Fading(chaos);
                }
                break;
        }
    }

    /// <summary>The forms a body's shimmer mesh draws in (<see cref="ShimmerMesh"/>, the same however the body is posed): the field
    /// shader's, whose translation is the longest there is, and its glow twin's; its lamp shadow's form when night comes.</summary>
    static void ShimmerFormsOf(ModelMesh m, FormUse use, Action<Shader, ulong> take)
    {
        ulong format = FieldFormOf(m, false) | (ulong)Mesh.ArrayFormat.FormatColor;
        if (use == FormUse.First)
        {
            take(FieldShader(m), format);
            if (HasGlowTwinInField(m)) take(GlowVariant(CullDefine(m), m.AlphaBlendOn, m.ZWrite, m.HasAlphaController || HasSeqFlip(m), GlowModes(m)), format);
        }
        else if (use == FormUse.Later && lampTwin.TryGetValue(FieldShader(m), out var other)) take(other, format);
    }

    /// <summary>The forms field mesh <paramref name="m"/> can draw in, with their vertex formats: its own, its glow twin's, its
    /// shadow caster's, the camera fade's two passes, a fluid's depth pass, the lamp shadow's form of each and a preview
    /// window's. Main thread (<see cref="FieldVariant"/>).</summary>
    internal static void FieldFormsOf(ModelMesh m, Action<Shader, ulong> take)
    {
        if (m.Lines) return;
        ulong format = FieldFormOf(m, false);
        void One(Shader s)
        {
            take(s, format);
            if (lampTwin.TryGetValue(s, out var lamp)) take(lamp, format);
        }
        var own = FieldShader(m);
        string forms = fieldForms[own], cull = fieldCull[own], modes = forms.Contains(MapModesDefine) ? MapModesDefine : "";
        One(own);
        if (HasGlowTwinInField(m)) One(GlowVariant(CullDefine(m), m.AlphaBlendOn, m.ZWrite, m.HasAlphaController || HasSeqFlip(m), GlowModes(m), NightGlowTwin(m)));
        if (m.Shimmer) return;
        One(FieldVariant(forms + "#define CASTER\n", cull));
        var (add, fadeCull) = FadeForm(m);
        One(FieldVariant((add ? "#define BLEND\n#define ADD\n#define FADE\n" : "#define BLEND\n#define FADE\n") + CharacterDefines(m) + modes, fadeCull));
        One(FieldVariant("#define BLEND\n#define FADE\n#define SHELL\n" + modes, fadeCull));
        if (m.AlphaBlendOn) One(FieldVariant("#define BLEND\n#define SHELL\n" + modes, cull));
        One(OwnLightsVariant(forms, cull));
    }

    /// <summary>The vertex format of a field mesh (<see cref="BuildMesh"/> with the instance colour), without making it.</summary>
    /// <param name="skin">with its joints and weights</param>
    internal static ulong FieldFormOf(ModelMesh m, bool skin)
    {
        ulong f = (ulong)RenderingServer.ArrayFormat.FlagFormatCurrentVersion | (ulong)(Mesh.ArrayFormat.FormatVertex | Mesh.ArrayFormat.FormatIndex);
        if (m.HasNormals) f |= (ulong)Mesh.ArrayFormat.FormatNormal;
        // the engine gives every surface made from arrays with normals a tangent too (mesh_create_surface_data_from_arrays)
        if (m.HasNormals || m.TakesCharacterLight()) f |= (ulong)Mesh.ArrayFormat.FormatTangent;
        if (m.HasUvs) f |= (ulong)Mesh.ArrayFormat.FormatTexUV;
        if (m.HasUvs1) f |= (ulong)Mesh.ArrayFormat.FormatTexUV2;
        if (m.HasColors) f |= (ulong)Mesh.ArrayFormat.FormatCustom0;
        if (m.Morph != null)
            for (int t = 0; t < m.Morph.Deltas.Length; t++) f |= (ulong)Mesh.ArrayFormat.FormatCustom1 << t;
        else if (GlowHighUvs(m) != null) f |= (ulong)Mesh.ArrayFormat.FormatCustom1;
        if (skin && m.Skinned) f |= (ulong)(Mesh.ArrayFormat.FormatBones | Mesh.ArrayFormat.FormatWeights);
        return f | FieldCustomFormat(m);
    }

    /// <summary>What a form's shader is made from: its family and the text that names it there (<see cref="ShaderFormList"/>);
    /// null for a shader of another family.</summary>
    internal static (string Family, string Modes, string Defines)? NameOfForm(Shader s)
    {
        if (s == characterShader) return ("character", "cull_back", "");
        if (characterForms.TryGetValue(s, out var c)) return ("character", c.Modes, c.Defines);
        if (glowDefines.TryGetValue(s, out var g)) return ("glow", "", g);
        if (fieldForms.TryGetValue(s, out var f))
            return ("field", "", f + (fieldCull[s] is { } cull ? $"#define {cull}\n" : "") + (lampForms.ContainsKey(s) ? "#define LAMP_SHADOW\n" : ""));
        return null;
    }

    internal static Shader GlowFormOf(string defines) => GlowVariantOf(defines);

    /// <summary>The field shader's text with a form's defines, as <see cref="NameOfForm"/> gives them.</summary>
    internal static string FieldFormCode(string defines)
    {
        fieldCode ??= LoadFieldCode();
        return defines.Length == 0 ? fieldCode : fieldCode.Insert(fieldCode.IndexOf('\n', fieldCode.IndexOf("shader_type")) + 1, defines);
    }
}
