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
/// Headless check (res://tests/effect_dark_decal.tscn, game data): every skill cast effect (CH/Skill, "_cast" in the name)
/// whose meshes or particle systems carry a dark map or a decal map draws them. The client builds the texture colour from
/// the dark map times the base map, then the detail map, then the decal map by its alpha
/// (NiStandardMaterial::HandlePreLightTextureApplication, NiStandardMaterial.cpp:5469-5560, called by
/// MS2StandardMaterial::GeneratePixelShadeTree, ms2standardmaterial.cpp:333); our effect shaders dropped both maps, so the
/// ice sphere cast's ground ring (GitHub issue #38) drew its bright blue base instead of the dark crystal lines and the
/// gold noise ring. Per effect the drawn materials with has_dark / has_decal are counted against the blocks whose map
/// texture loads (the _HO technique blocks draw their own shader and are left out; a master particle's meshes are drawn as
/// clones and only counted), and at least 10 cast effects with such a map must be found. The steps of the first effect
/// whose uv controllers move a dark or decal map allocate 0 B. Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0
/// when all hold, else 1.
/// </summary>
public partial class EffectDarkDecalCheck : Node3D
{
    const string Archive = "Resource/Model/Effect";
    static readonly StringName HasDark = "has_dark", HasDecal = "has_decal";

    public override void _Ready()
    {
        var fails = new List<string>();
        var packs = PackSet.Shared(Settings.DataDir);
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        var builder = new ModelBuilder(spec, packs) { TextureArchives = new[] { ModelBuilder.TextureArchive, Archive } };
        int effects = 0;
        string stepped = null;
        var total = new SortedDictionary<string, (int want, int got)>(StringComparer.Ordinal);
        var masters = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var casts = packs.List(Archive)
            .Where(e => e.StartsWith("ch/skill/", StringComparison.OrdinalIgnoreCase) && e.Contains("_cast", StringComparison.OrdinalIgnoreCase)
                && e.EndsWith(".nif", StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e, StringComparer.Ordinal).ToList();
        foreach (var nif in casts)
        {
            try { Check(nif); }
            catch (Exception e) { fails.Add($"{nif}: {e.GetType().Name} {e.Message}"); }
        }
        foreach (var (k, v) in total) GD.Print($"effect dark decal: {k}: blocks {v.want}, drawn {v.got}");
        foreach (var (k, v) in masters) GD.Print($"effect dark decal: {k} (drawn as clones): blocks {v}");
        GD.Print($"effect dark decal: {casts.Count} cast effects, {effects} with a dark or decal map");
        if (effects < 10) fails.Add($"only {effects} cast effects with a dark or decal map");
        if (stepped == null) fails.Add("no cast effect with a uv controller on a dark or decal map");
        foreach (var f in fails) GD.PrintErr("effect dark decal: FAIL " + f);
        GD.Print(fails.Count == 0 ? "effect dark decal: ok" : $"effect dark decal: {fails.Count} FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);

        void Check(string nif)
        {
            EffectScene sc;
            try { sc = EffectScene.Load(NifFile.Load(spec, packs.Read(Archive, nif))); }
            catch (Exception) { return; }   // the census (EffectDarkDecalCensusTests) skips the files the reader cannot open too
            var want = new SortedDictionary<string, int>(StringComparer.Ordinal);
            void Want(string what, EffectMesh em, string slot, string key)
            {
                if (em.Ho == null && em.Mesh.Maps.TryGetValue(slot, out var m) && m.File != null && builder.Texture(m.File) != null)
                    want[$"{what} {key}"] = want.GetValueOrDefault($"{what} {key}") + 1;
            }
            // a master particle's meshes are drawn only as the particles' clones, built later through the same mesh state
            // (EffectInstance.BuildClone); they are counted apart
            foreach (var em in sc.Meshes)
            {
                var what = em.Master ? "master" : "mesh";
                Want(what, em, "dark", "dark"); Want(what, em, "decal0", "decal");
            }
            foreach (var d in sc.Systems)
                if (d.Emitters.Count > 0 && d.Material?.Mesh != null) { Want("system", d.Material, "dark", "dark"); Want("system", d.Material, "decal0", "decal"); }
            if (want.Count == 0) return;
            effects++;
            foreach (var k in want.Keys.Where(k => k.StartsWith("master ", StringComparison.Ordinal)).ToList())
            {
                masters[k] = masters.GetValueOrDefault(k) + want[k];
                want.Remove(k);
            }
            var fx = new EffectInstance(sc, builder, (float)sc.Duration, 1);
            AddChild(fx);
            var got = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var stack = new Stack<Node>();
            stack.Push(fx);
            while (stack.Count > 0)
            {
                var n = stack.Pop();
                for (int i = 0; i < n.GetChildCount(); i++) stack.Push(n.GetChild(i));
                var (what, material) = n switch
                {
                    MeshInstance3D mi => ("mesh", mi.MaterialOverride),
                    MultiMeshInstance3D mm => ("system", mm.Multimesh?.Mesh?.SurfaceGetMaterial(0)),
                    _ => (null, null),
                };
                if (material is not ShaderMaterial mat) continue;
                if (On(mat, HasDark)) got[$"{what} dark"] = got.GetValueOrDefault($"{what} dark") + 1;
                if (On(mat, HasDecal)) got[$"{what} decal"] = got.GetValueOrDefault($"{what} decal") + 1;
            }
            foreach (var k in want.Keys.Union(got.Keys))
            {
                var t = total.GetValueOrDefault(k);
                total[k] = (t.want + want.GetValueOrDefault(k), t.got + got.GetValueOrDefault(k));
            }
            // the steps of the first effect whose uv controllers move a dark or decal map (AnimateUv, SetRows) allocate nothing
            if (stepped == null && sc.Meshes.Any(em => !em.Master && em.Ho == null && em.Uv.Any(u => u.Slot is "dark" or "decal0")))
            {
                stepped = nif;
                for (int i = 0; i < 10; i++) fx._Process(0.02);
                long bytes = CheckAlloc.Least(() => { for (int i = 0; i < 50; i++) fx._Process(0.02); });
                GD.Print($"effect dark decal: {nif}: 50 steps allocated {bytes} B");
                if (bytes != 0) fails.Add($"{nif}: 50 steps allocated {bytes} B");
            }
            string Show(SortedDictionary<string, int> c) => string.Join(", ", c.Select(x => $"{x.Key} {x.Value}"));
            if (Show(got) != Show(want)) fails.Add($"{nif}: drawn {Show(got)}; the blocks want {Show(want)}");
            fx.QueueFree();
        }
    }

    static bool On(ShaderMaterial mat, StringName p)
    {
        var v = mat.GetShaderParameter(p);
        return v.VariantType == Variant.Type.Bool && (bool)v;
    }
}
