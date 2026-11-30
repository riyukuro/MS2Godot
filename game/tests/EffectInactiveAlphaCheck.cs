using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/effect_inactive_alpha.tscn, game data): an effect mesh whose NiAlphaController is not active
/// keeps its material's static alpha at setup and on every frame (NiAlphaController::Update returns on DontDoUpdate,
/// NiAlphaController.cpp:42-56; CNifEffect never starts animations), while a mesh with an active controller still fades.
/// The effects run for 3 s in 0.1 s steps (a death effect, the enchant glows, a flipbook cube) and the "alpha" parameter of
/// every drawn mesh's material is read each step. Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when all hold, else 1.
/// </summary>
public partial class EffectInactiveAlphaCheck : Node3D
{
    const string Archive = "Resource/Model/Effect";
    static readonly string[] Effects =
    {
        "npc/common/eff_npc_dead_01.nif", "bg/common/eff_cube_change_green.nif", "item/enchant/eff_bladeenchant_level3_type1.nif",
        "item/enchant/eff_largeswordenchant_type1_level0.nif", "npc/skill/balrog/eff_balrog_attack_01_b.nif",
        "npc/skill/yetitwoheadgreen/eff_yetitwoheadgreen_attack_02_h.nif", "bg/common/eff_com_portal_b.nif",
    };

    public override void _Ready()
    {
        var fails = new List<string>();
        var packs = PackSet.Shared(Settings.DataDir);
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        var builder = new ModelBuilder(spec, packs) { TextureArchives = new[] { ModelBuilder.TextureArchive, Archive } };
        int held = 0, faded = 0;
        foreach (var nif in Effects)
        {
            try
            {
                var sc = EffectScene.Load(NifFile.Load(spec, packs.Read(Archive, nif)));
                // by mesh name: the static alpha of each inactive-controller mesh (a name that also has an active one is left out)
                var still = new Dictionary<string, float>();
                var live = new HashSet<string>();
                foreach (var m in sc.Meshes.Where(m => !m.Master))
                {
                    if (m.Alpha == null) continue;
                    if (m.AlphaCtl.Active) live.Add(m.Mesh.Name ?? "mesh");
                    else still[m.Mesh.Name ?? "mesh"] = m.Mesh.MaterialAlpha;
                }
                foreach (var n in live) still.Remove(n);
                var fx = new EffectInstance(sc, builder, 3, 1);
                AddChild(fx);
                fx.FileSpace = Transform3D.Identity;
                var nodes = new List<MeshInstance3D>();
                Collect(fx, nodes);
                var seen = new Dictionary<string, float>();
                for (int step = 0; step <= 30; step++)
                {
                    foreach (var n in nodes)
                    {
                        if (n.MaterialOverride is not ShaderMaterial sm) continue;
                        string name = n.Name.ToString();
                        float a = (float)sm.GetShaderParameter("alpha");
                        if (still.TryGetValue(name, out var want))
                        {
                            held++;
                            if (Math.Abs(a - want) > 1e-4f) fails.Add($"{nif}: {name} alpha {a} at step {step}, static {want}");
                        }
                        else if (live.Contains(name))
                        {
                            if (seen.TryGetValue(name, out var first) && Math.Abs(a - first) > 0.02f) faded++;
                            seen.TryAdd(name, a);
                        }
                    }
                    fx._Process(0.1);
                }
                fx.QueueFree();
            }
            catch (Exception e) { fails.Add($"{nif}: {e.GetType().Name} {e.Message}"); }
        }
        if (held == 0) fails.Add("no inactive-alpha mesh was read");
        if (faded == 0) fails.Add("no active-alpha mesh faded (the control)");
        GD.Print($"effect inactive alpha: {held} readings held at the static alpha, {faded} active fades seen");
        foreach (var f in fails) GD.PrintErr("effect inactive alpha: FAIL " + f);
        GD.Print(fails.Count == 0 ? "effect inactive alpha: ok" : $"effect inactive alpha: {fails.Count} FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    static void Collect(Node n, List<MeshInstance3D> into)
    {
        if (n is MeshInstance3D m) into.Add(m);
        for (int i = 0; i < n.GetChildCount(); i++) Collect(n.GetChild(i), into);
    }
}
