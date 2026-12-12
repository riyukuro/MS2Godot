using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/effect_one_one_blend.tscn, game data): an effect particle system blended ONE / ONE (NiAlphaProperty
/// source and destination factor ONE) adds its colour unweighted by its opacity, as D3D does (NiDX9RenderState::ApplyAlpha,
/// NiDX9RenderState.cpp:450-464): its quad shader blends premultiplied with ALPHA 0, so dst + rgb. A SRCALPHA / ONE system keeps
/// blend_add and a SRCALPHA / INVSRCALPHA one blend_mix. The fireworks above the concert stage (every system ONE / ONE, the key
/// alpha fading to 0 with the colour lit) drew a faint sparkle in place of the starburst while weighted. The effects are built and
/// stepped 1 s, and every non-shimmer system's quad shader is read. Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0
/// when all hold, else 1.
/// </summary>
public partial class EffectOneOneBlendCheck : Node3D
{
    const string Archive = "Resource/Model/Effect";
    static readonly string[] Effects =
    {
        "ch/common/eff_common_firework.nif", "npc/common/eff_npc_dead_01.nif", "bg/common/eff_com_portal_b.nif",
        "item/enchant/eff_bladeenchant_level3_type1.nif", "npc/skill/balrog/eff_balrog_attack_01_b.nif",
        "npc/skill/yetitwoheadgreen/eff_yetitwoheadgreen_attack_02_h.nif",
    };

    public override void _Ready()
    {
        var fails = new List<string>();
        var packs = PackSet.Shared(Settings.DataDir);
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        var builder = new ModelBuilder(spec, packs) { TextureArchives = new[] { ModelBuilder.TextureArchive, Archive } };
        var systemsF = typeof(EffectInstance).GetField("systems", BindingFlags.NonPublic | BindingFlags.Instance);
        var seen = new Dictionary<BlendForm, int>();
        int firework = 0;
        foreach (var nif in Effects)
        {
            try
            {
                var sc = EffectScene.Load(NifFile.Load(spec, packs.Read(Archive, nif)));
                var fx = new EffectInstance(sc, builder, 3, 1);
                AddChild(fx);
                fx.FileSpace = Transform3D.Identity;
                for (int step = 0; step < 10; step++) fx._Process(0.1);
                foreach (var ps in (IList)systemsF.GetValue(fx))
                {
                    var tp = ps.GetType();
                    var def = (ParticleSystemDef)tp.GetField("Def").GetValue(ps);
                    if (def.Material.Mesh.Shimmer || def.Blend == BlendForm.Opaque) continue;
                    var node = (MultiMeshInstance3D)tp.GetField("Node").GetValue(ps);
                    if ((node.Multimesh?.Mesh as QuadMesh)?.Material is not ShaderMaterial sm || sm.Shader == null)
                    {
                        fails.Add($"{nif}: {def.Name} has no quad shader");
                        continue;
                    }
                    string code = sm.Shader.Code;
                    bool premul = code.Contains("blend_premul_alpha"), add = code.Contains("blend_add"), mix = code.Contains("blend_mix");
                    bool zero = code.Contains("ALPHA = 0.0;");
                    bool ok = def.Blend switch
                    {
                        BlendForm.AddUnweighted => premul && zero && !add && !mix,
                        BlendForm.Add => add && !premul && !zero,
                        _ => mix && !premul && !zero,
                    };
                    if (!ok) fails.Add($"{nif}: {def.Name} flags {def.AlphaFlags} ({def.Blend}) premul={premul} add={add} mix={mix} alpha0={zero}");
                    seen[def.Blend] = seen.GetValueOrDefault(def.Blend) + 1;
                    if (nif.Contains("firework")) firework++;
                    if (nif.Contains("firework") && def.Blend != BlendForm.AddUnweighted) fails.Add($"{nif}: {def.Name} is {def.Blend}, not ONE / ONE");
                }
                fx.QueueFree();
            }
            catch (Exception e) { fails.Add($"{nif}: {e.GetType().Name} {e.Message}"); }
        }
        if (firework != 12) fails.Add($"{firework} firework systems read, not 12");
        if (seen.GetValueOrDefault(BlendForm.Add) + seen.GetValueOrDefault(BlendForm.Mix) == 0) fails.Add("no weighted system was read (the control)");
        GD.Print($"effect one one blend: {seen.GetValueOrDefault(BlendForm.AddUnweighted)} ONE / ONE, {seen.GetValueOrDefault(BlendForm.Add)} add, {seen.GetValueOrDefault(BlendForm.Mix)} mix systems read");
        foreach (var f in fails) GD.PrintErr("effect one one blend: FAIL " + f);
        GD.Print(fails.Count == 0 ? "effect one one blend: ok" : $"effect one one blend: {fails.Count} FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
