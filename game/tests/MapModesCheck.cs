using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/map_modes_check.tscn, game data) of the forms the model materials draw in: the clamp and filter
/// modes of a map (field_uv's uv_clamp and uv_filter) are code only in the MAP_MODES form, the environment map and the glass of
/// character_lit only in its ENV_MAP form. A material that carries such a mode in a plain form would draw its map wrapped and
/// trilinear, or without its reflection, with no error; a material without one in the long form costs the graphics card for
/// nothing. Known models of both kinds and every <see cref="Step"/>th model of the archives are built as a field mesh and as a
/// character mesh, with their glow, fade, shell, shadow and own-light copies, and every material's values are held against its code.
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when all hold, else 1.
/// </summary>
public partial class MapModesCheck : Node
{
    const int Step = 97;
    static readonly string[] Archives = { "Resource/Model/Map", "Resource/Model/Item", "Resource/Model/Effect", "Resource/Model/Npc", "Resource/Model/Character" };
    static readonly (string Archive, string Nif)[] Known =
    {
        ("Resource/Model/Effect", "item/enchant/eff_staffenchant_type1_level2.nif"), // clamped maps
        ("Resource/Model/Effect", "item/eff_dropeffect_elite.nif"),
        ("Resource/Model/Item", "0/02/10200095_f_livelytwintail_a.nif"), // bilinear without mips
        ("Resource/Model/Item", "0/02/10200042_f_wonderbanny_a.nif"),
    };

    // two bits a map in uv_clamp and uv_filter: field_lit samples all of them under CHARACTER, else not the normal, colour
    // override and hair maps (5, 7, 8); field_glow the base, detail and glow map; character_lit clamps the base and glow map and
    // filters the detail and character maps besides
    const int FieldFilter = ~(0x3 << 10 | 0x3 << 14 | 0x3 << 16), Glow = 0x3 | 0x3 << 4 | 0x3 << 8;
    const int CharacterClamp = 0x3 | 0x3 << 4, CharacterFilter = 0x3 | 0x3 << 4 | 0x3 << 10 | 0x3 << 12 | 0x3 << 14 | 0x3 << 16;

    readonly List<string> fails = new();
    int models, unread, materials, longModes, longEnv, ownLights;

    public override void _Ready()
    {
        var clock = Stopwatch.StartNew();
        try { Sweep(); }
        catch (Exception e) { fails.Add($"{e.InnerException ?? e}"); }
        if (materials < 1000) fails.Add($"only {materials} materials looked at");
        if (longModes == 0 || longModes == materials) fails.Add($"{longModes} of {materials} materials in the MAP_MODES form: the sweep holds one kind only");
        if (longEnv == 0) fails.Add("no character material with an environment map or glass in the sweep");
        if (ownLights == 0) fails.Add("no own-light copy in the sweep");
        for (int i = 0; i < fails.Count && i < 40; i++) GD.PrintErr("map modes: FAIL " + fails[i]);
        GD.Print($"map modes: {(fails.Count == 0 ? "PASS" : $"FAIL ({fails.Count})")}: {models} models ({unread} not read), {materials} materials, "
            + $"{longModes} MAP_MODES, {longEnv} ENV_MAP, {ownLights} own-light copies, {clock.Elapsed.TotalSeconds:F1} s");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    void Sweep()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        var builder = new ModelBuilder(spec, packs);
        foreach (var (archive, nif) in Known)
            if (packs.Exists(archive, nif)) Model(packs, spec, builder, archive, nif);
            else fails.Add($"{nif}: not in this data");
        foreach (var archive in Archives)
        {
            var files = packs.List(archive).Where(static f => f.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)).OrderBy(static f => f, StringComparer.Ordinal).ToArray();
            int from = materials, modes = longModes;
            for (int i = 0; i < files.Length; i += Step) Model(packs, spec, builder, archive, files[i]);
            GD.Print($"map modes: {archive}: {longModes - modes} of {materials - from} materials in the MAP_MODES form");
        }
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
            if (builder.CharacterMaterial(m) is ShaderMaterial character) Character(character, at + " character");
            Field(builder.GlowMaterial(m, m.HasUvs1, field: false), at + " character glow", Glow, Glow);
            Field(builder.GlowMaterial(m, m.HasUvs1), at + " glow", Glow, Glow);

            using var mesh = builder.BuildMesh(m, skin: false, instanceColor: true);
            if (mesh.GetSurfaceCount() == 0 || mesh.SurfaceGetMaterial(0) is not ShaderMaterial field) continue;
            int filter = m.TakesCharacterLight() ? ~0 : FieldFilter;
            Field(field, at + " field", ~0, filter);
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

    void Character(ShaderMaterial first, string at)
    {
        for (var sm = first; sm != null; sm = sm.NextPass as ShaderMaterial)
        {
            // the detail map's modes count where the form reads one, which the material does not say: left out here
            Modes(sm, at, CharacterClamp, CharacterFilter, 0x3 << 8);
            bool env = sm.GetShaderParameter(ShaderParam.HasEnv).AsBool() || sm.GetShaderParameter(ShaderParam.Glass).AsBool();
            bool form = sm.Shader.Code.Contains(ModelBuilder.EnvMapDefine);
            if (form) longEnv++;
            if (env && !form) fails.Add($"{at}: environment map or glass in a form without ENV_MAP");
        }
    }

    void Modes(ShaderMaterial sm, string at, int clampMaps, int filterMaps, int either = 0)
    {
        materials++;
        int clamp = sm.GetShaderParameter(ShaderParam.UvClamp).AsInt32(), filter = sm.GetShaderParameter(ShaderParam.UvFilter).AsInt32();
        bool want = (clamp & clampMaps) != 0 || (filter & filterMaps) != 0, form = sm.Shader.Code.Contains(ModelBuilder.MapModesDefine);
        if (form) longModes++;
        if (want == form || form && ((clamp | filter) & either) != 0) return;
        fails.Add($"{at}: uv_clamp 0x{clamp:x}, uv_filter 0x{filter:x} {(form ? "in the MAP_MODES form" : "in a form without MAP_MODES")}");
    }
}
