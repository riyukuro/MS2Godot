using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/map_modes_check.tscn, game data) of the forms the model materials draw in: the clamp and filter
/// modes of a map (field_uv's uv_clamp and uv_filter) are code only in the MAP_MODES form, the environment map and the glass of
/// character_lit only in its ENV_MAP form. A material that carries such a mode in a plain form would draw its map wrapped and
/// trilinear, or without its reflection, with no error; a material without one in the long form costs the graphics card for
/// nothing. Known models of both kinds and every <see cref="Step"/>th model of the archives are built as a field mesh and as a
/// character mesh, with their glow, fade, shell, shadow and own-light copies, and every material's values are held against its code,
/// as is the code of every form a shader is swapped for later (posed from a texture, per-instance values, a clip's texture
/// transform, a fading glow): the values stay on the material, so a form that lost the code would lose them without an error.
/// Each of these forms is one the shader check (shader_compile) builds.
/// So with the holes of a mesh: field_lit's SOLID form has no alpha test, so a mesh whose NiAlphaProperty tests (flag 0x200, a
/// function other than ALWAYS) may draw in it nowhere, in no copy and no form swapped for later, and an opaque one that tests
/// nothing draws in it (the test costs the card the early depth).
/// "-- --step N" takes every Nth model instead (from the "--first F"th on: N runs side by side read them all), "--forms FILE" writes the forms they drew in.
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when all hold, else 1.
/// </summary>
public partial class MapModesCheck : Node
{
    const int Step = 97;
    static int step = Step, first;
    static readonly string[] Archives = { "Resource/Model/Map", "Resource/Model/Item", "Resource/Model/Effect", "Resource/Model/Npc", "Resource/Model/Character" };
    static readonly (string Archive, string Nif)[] Known =
    {
        ("Resource/Model/Effect", "item/enchant/eff_staffenchant_type1_level2.nif"), // clamped maps
        ("Resource/Model/Effect", "item/eff_dropeffect_elite.nif"),
        ("Resource/Model/Item", "0/02/10200095_f_livelytwintail_a.nif"), // bilinear without mips
        ("Resource/Model/Item", "0/02/10200042_f_wonderbanny_a.nif"),
        ("Resource/Model/Map", "ellinia/cube/el_deform_stair_d02.nif"), // an outline mask with holes in a clamped map
    };

    // two bits a map in uv_clamp and uv_filter: field_lit samples all of them under CHARACTER, else not the normal, colour
    // override and hair maps (5, 7, 8); field_glow the base, detail and glow map; character_lit clamps the base and glow map and
    // filters the detail and character maps besides
    const int FieldFilter = ~(0x3 << 10 | 0x3 << 14 | 0x3 << 16), Glow = 0x3 | 0x3 << 4 | 0x3 << 8;
    const int CharacterClamp = 0x3 | 0x3 << 4, CharacterFilter = 0x3 | 0x3 << 4 | 0x3 << 10 | 0x3 << 12 | 0x3 << 14 | 0x3 << 16;

    readonly List<string> fails = new();
    int models, unread, materials, longModes, longEnv, ownLights, swapped, longMasks, panes, tested0x200, solids;

    public override void _Ready()
    {
        var clock = Stopwatch.StartNew();
        var args = OS.GetCmdlineUserArgs();
        int given = Array.IndexOf(args, "--step");
        if (given >= 0 && given + 1 < args.Length) step = Math.Max(1, args[given + 1].ToInt());
        given = Array.IndexOf(args, "--first");
        if (given >= 0 && given + 1 < args.Length) first = args[given + 1].ToInt();
        given = Array.IndexOf(args, "--forms");
        if (given >= 0 && given + 1 < args.Length) formsFile = args[given + 1];
        try { Sweep(); }
        catch (Exception e) { fails.Add($"{e.InnerException ?? e}"); }
        if (materials < 1000) fails.Add($"only {materials} materials looked at");
        if (longModes == 0 || longModes == materials) fails.Add($"{longModes} of {materials} materials in the MAP_MODES form: the sweep holds one kind only");
        if (longEnv == 0) fails.Add("no character material with an environment map or glass in the sweep");
        if (swapped == 0) fails.Add("no shader with a form to swap to in the sweep");
        if (longMasks == 0) fails.Add("no outline mask in the MAP_MODES form in the sweep");
        if (panes == 0) fails.Add("no glass without an environment map looked at");
        if (tested0x200 == 0 || solids == 0) fails.Add($"{tested0x200} meshes with an alpha test and {solids} SOLID materials in the sweep: it holds one kind only");
        if (ownLights == 0) fails.Add("no own-light copy in the sweep");
        for (int i = 0; i < fails.Count && i < 40; i++) GD.PrintErr("map modes: FAIL " + fails[i]);
        GD.Print($"map modes: {(fails.Count == 0 ? "PASS" : $"FAIL ({fails.Count})")}: {models} models ({unread} not read), {materials} materials, "
            + $"{longModes} MAP_MODES, {longEnv} ENV_MAP, {ownLights} own-light copies, {longMasks} outline masks in MAP_MODES, {tested0x200} meshes with an alpha test, {solids} SOLID, {swapped} swapped forms, {clock.Elapsed.TotalSeconds:F1} s");
        if (formsFile != null) System.IO.File.WriteAllLines(formsFile, forms.OrderBy(static f => f.Key, StringComparer.Ordinal).Select(static f => $"{f.Key}\t{f.Value.Count}\t{f.Value.At}"));
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    void Sweep()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        var builder = new ModelBuilder(spec, packs);
        foreach (var (archive, nif) in Known)
            if (packs.Exists(archive, nif)) { Model(packs, spec, builder, archive, nif); Pane(packs, spec, builder, archive, nif); }
            else fails.Add($"{nif}: not in this data");
        foreach (var archive in Archives)
        {
            var files = packs.List(archive).Where(static f => f.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)).OrderBy(static f => f, StringComparer.Ordinal).ToArray();
            int from = materials, modes = longModes;
            for (int i = first; i < files.Length; i += step) Model(packs, spec, builder, archive, files[i]);
            GD.Print($"map modes: {archive}: {longModes - modes} of {materials - from} materials in the MAP_MODES form");
        }
    }

    /// <summary>Glass needs the ENV_MAP form without an environment map as well (the pane's opacity is in it). Every glass
    /// model of the data has a map, so the case is made from a model that has none.</summary>
    void Pane(PackSet packs, NifSpec spec, ModelBuilder builder, string archive, string nif)
    {
        foreach (var m in ModelData.Load(NifFile.Load(spec, packs.Read(archive, nif))).Meshes)
        {
            if (m.AlphaBoost || m.EnvMap != null) continue;
            m.Material = "MS2GlassMaterial";
            if (builder.CharacterMaterial(m) is not ShaderMaterial sm || !sm.GetShaderParameter(ShaderParam.Glass).AsBool()) continue;
            if (sm.Shader.Code.Contains(ModelBuilder.MapModesDefine)) continue; // no model has both, so the shader check leaves that form out
            panes++;
            Character(sm, m, $"{nif} {m.Name} as glass character");
        }
    }

    /// <summary>The outline's mask material for a drawn surface: it reads the base map only, so only that map's modes count.</summary>
    void Mask(Material surface, string at)
    {
        if (FieldInteractDraws.OutlineMaterialFor(surface, FieldInteractDraws.Ink.Green, out _) is not ShaderMaterial mask) return;
        int before = longModes;
        var from = surface as ShaderMaterial;
        if (from.NextPass is ShaderMaterial next && next.Shader != from.Shader) from = next;
        // a mask that keeps no holes keeps no map either
        bool holes = from.GetShaderParameter(ShaderParam.AlphaTest).AsBool();
        foreach (var bits in new[] { ShaderParam.UvClamp, ShaderParam.UvFilter })
            if (holes && ((from.GetShaderParameter(bits).AsInt32() ^ mask.GetShaderParameter(bits).AsInt32()) & 3) != 0) fails.Add($"{at}: the mask does not take the surface's {bits}");
        Modes(mask, at, 3, 3);
        longMasks += longModes - before;
    }

    void Model(PackSet packs, NifSpec spec, ModelBuilder builder, string archive, string nif)
    {
        ModelData md;
        try { md = ModelData.Load(NifFile.Load(spec, packs.Read(archive, nif))); }
        catch (Exception) { unread++; return; } // a file the reader refuses is the format tests' matter
        models++;
        foreach (var m in md.Meshes)
        {
            string at = $"{nif} {m.Name}";
            // the file's own flags, not the reader's reading of them
            holes = m.AlphaFlags >= 0 && (m.AlphaFlags & 0x200) != 0 && ((m.AlphaFlags >> 10) & 7) != 0;
            opaque = m.AlphaFlags < 0 || (m.AlphaFlags & 1) == 0;
            if (holes) tested0x200++;
            if (builder.CharacterMaterial(m) is ShaderMaterial character) Character(character, m, at + " character");
            Field(builder.GlowMaterial(m, m.HasUvs1, field: false), at + " character glow", Glow, Glow);
            Field(builder.GlowMaterial(m, m.HasUvs1), at + " glow", Glow, Glow);

            using var mesh = builder.BuildMesh(m, skin: false, instanceColor: true);
            if (mesh.GetSurfaceCount() == 0 || mesh.SurfaceGetMaterial(0) is not ShaderMaterial field) continue;
            int filter = m.TakesCharacterLight() ? ~0 : FieldFilter;
            Field(field, at + " field", ~0, filter);
            Mask(field, at + " outline mask");
            Field(ModelBuilder.FieldCaster(mesh), at + " caster", ~0, filter);
            Field(ModelBuilder.ShellMaterial(mesh), at + " shell", ~0, filter);
            var fade = ModelBuilder.FadeMaterial(field, m);
            Field(fade, at + " fade", ~0, filter);
            Field(ModelBuilder.FadeShell(fade, m), at + " fade shell", ~0, filter);
            using var window = new MeshInstance3D { Mesh = mesh };
            ModelBuilder.UseOwnLights(window, Vector3.Up, 1f);
            if (window.GetSurfaceOverrideMaterial(0) is { } own) { ownLights++; Field(own, at + " own lights", ~0, filter); }
        }
    }

    void Field(Material material, string at, int clampMaps, int filterMaps)
    {
        for (int pass = 0; material is ShaderMaterial sm; material = sm.NextPass, pass++)
            Modes(sm, pass == 0 ? at : $"{at} pass {pass}", clampMaps, filterMaps);
    }

    void Character(ShaderMaterial first, ModelMesh m, string at)
    {
        int detail = ModelBuilder.HasStandardDetail(m) ? 0x3 << 8 : 0;
        for (var sm = first; sm != null; sm = sm.NextPass as ShaderMaterial)
        {
            Modes(sm, at, CharacterClamp | detail, CharacterFilter | detail);
            // a model whose environment map is not in the data keeps the form it asks for, with has_env false
            bool env = sm.GetShaderParameter(ShaderParam.HasEnv).AsBool() || sm.GetShaderParameter(ShaderParam.Glass).AsBool() || m.EnvMap != null;
            bool form = sm.Shader.Code.Contains(ModelBuilder.EnvMapDefine);
            if (form) longEnv++;
            if (env != form) fails.Add($"{at}: {(env ? "environment map or glass in a form without ENV_MAP" : "the ENV_MAP form without environment map or glass")}");
        }
    }

    void Modes(ShaderMaterial sm, string at, int clampMaps, int filterMaps)
    {
        materials++;
        int clamp = sm.GetShaderParameter(ShaderParam.UvClamp).AsInt32(), filter = sm.GetShaderParameter(ShaderParam.UvFilter).AsInt32();
        bool want = (clamp & clampMaps) != 0 || (filter & filterMaps) != 0, form = sm.Shader.Code.Contains(ModelBuilder.MapModesDefine);
        if (form) longModes++;
        want |= sm.Shader.Code.Contains("#define OWN_LIGHTS\n");   // a window's copy: one form for both (ModelBuilder.OwnLightsVariant)
        if (want != form) fails.Add($"{at}: uv_clamp 0x{clamp:x}, uv_filter 0x{filter:x} {(form ? "in the MAP_MODES form" : "in a form without MAP_MODES")}");
        Solid(sm, at);
        Swaps(sm.Shader, at);
        if (formsFile == null) return;
        var code = sm.Shader.Code;
        int nl = code.IndexOf('\n', code.IndexOf("shader_type", StringComparison.Ordinal)) + 1;
        var defines = new List<string>();
        for (; code.AsSpan(nl).StartsWith("#define "); nl = code.IndexOf('\n', nl) + 1) defines.Add(code[(nl + 8)..code.IndexOf('\n', nl)]);
        int mode = code.IndexOf("\nrender_mode ", StringComparison.Ordinal) + 1;
        var key = $"{System.Text.RegularExpressions.Regex.Match(at, "(character|character glow|glow|field|caster|shell|fade|fade shell|own lights|outline mask)( pass \\d)?$").Value}\t{string.Join(' ', defines)}\t{code[mode..code.IndexOf('\n', mode)]}";
        forms[key] = forms.TryGetValue(key, out var seen) ? (seen.Count + 1, seen.At) : (1, at);
    }

    // the mesh the sweep is at: its NiAlphaProperty tests alpha; it does not blend
    bool holes, opaque;

    /// <summary>A material of a mesh with holes, or one that tests alpha, has the test in its code; the opaque field draws
    /// (the mesh's own and its shadow caster) of a mesh without holes have none.</summary>
    void Solid(ShaderMaterial sm, string at)
    {
        string code = sm.Shader.Code;
        bool solid = code.Contains(ModelBuilder.SolidDefine);
        if (solid) solids++;
        bool tests = sm.GetShaderParameter(ShaderParam.AlphaTest).AsBool();
        if (solid && (holes || tests)) fails.Add($"{at}: {(holes ? "the file's alpha test" : "alpha_test set")} in the SOLID form, which has none");
        if (at.EndsWith(" field", StringComparison.Ordinal) || at.EndsWith(" caster", StringComparison.Ordinal))
        {
            if (holes && !tests) fails.Add($"{at}: the file's alpha test is not on the material");
            if (!solid && opaque && !holes && !code.Contains("#define SHIMMER\n")) fails.Add($"{at}: opaque without an alpha test, not in the SOLID form");
        }
        // a faded copy, its depth pass and a fluid's: the camera fade and a hidden trigger mesh keep the holes
        else if (holes && !tests && (code.Contains("#define FADE\n") || code.Contains("#define SHELL\n"))) fails.Add($"{at}: the file's alpha test is not on the faded copy");
    }

    // "-- --forms FILE" writes the forms the models drew in, how many materials in each and the first of them
    string formsFile;
    readonly Dictionary<string, (int Count, string At)> forms = new();

    readonly HashSet<Shader> looked = new();
    HashSet<string> tested;

    /// <summary>shader_compile builds this form.</summary>
    void Tested(string code, string at)
    {
        tested ??= ShaderCompileCheck.FormKeys();
        var key = ShaderCompileCheck.FormKey(code);
        if (!tested.Contains(key)) fails.Add($"{at}: the shader check does not build the form {key}");
    }

    /// <summary>The forms a drawn shader is swapped for in play keep its map code, and the shader check builds them all.</summary>
    void Swaps(Shader shader, string at)
    {
        if (!looked.Add(shader)) return;
        Tested(shader.Code, at);
        foreach (var (what, to) in new[]
        {
            ("per-instance", ModelBuilder.InstanceForm(shader)), ("posed", ModelBuilder.BakedForm(shader)), ("texture transform", ModelBuilder.SeqUvForm(shader)),
            ("fading glow", ModelBuilder.GlowFadeForm(shader, false)), ("fading glow with depth", ModelBuilder.GlowFadeForm(shader, true)),
            ("posed fading glow", ModelBuilder.GlowFadeForm(ModelBuilder.BakedForm(shader), false)),
            ("posed texture transform", ModelBuilder.SeqUvForm(ModelBuilder.BakedForm(shader))),
        })
        {
            if (to == null || to == shader) continue;
            swapped++;
            Tested(to.Code, $"{at}, {what}");
            foreach (var define in new[] { ModelBuilder.MapModesDefine, ModelBuilder.EnvMapDefine, ModelBuilder.SolidDefine })
                if (to.Code.Contains(define) != shader.Code.Contains(define)) fails.Add($"{at}: the {what} form {(to.Code.Contains(define) ? "gains" : "loses")} {define.Trim()}");
        }
    }
}
