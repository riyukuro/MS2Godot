using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/effect_preload.tscn) that a field's skill effects are built before their first play:
/// <list type="bullet">
/// <item>the preload (Net.EffectPreload) takes a skill and an npc (its row's skills) and works the list through one effect
/// file per step;</item>
/// <item>after it every nif part's scene is in the model cache and every drawn mesh of it is built (EffectInstance's mesh
/// tables), so the first play neither parses nor builds: the model cache gains no entry and no mesh is built;</item>
/// <item>the preload holds the scenes in the field's lease once each, at the caster's class.</item>
/// </list>
/// MS2_FXPRELOAD_SKILL (default 300001) and MS2_FXPRELOAD_NPC (default 23000101) name what is preloaded. Needs MS2_DATA and
/// MS2_NIFXML (or local.cfg). Quits with 0 when it holds, else 1.
/// </summary>
public partial class EffectPreloadCheck : Node
{
    public override void _Ready()
    {
        var fails = new List<string>();
        bool sweeps = NifCache.TimerSweeps;
        NifCache.TimerSweeps = false;
        try { Run(fails); }
        catch (Exception e) { fails.Add(e.ToString()); }
        NifCache.TimerSweeps = sweeps;
        GD.Print($"effect preload: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    static readonly Type PreloadType = typeof(CombatLayer).Assembly.GetType("Ms2Godot.Net.EffectPreload");
    static readonly FieldInfo Meshes = typeof(EffectInstance).GetField("builtMeshes", BindingFlags.NonPublic | BindingFlags.Static);
    static readonly FieldInfo SkinMeshes = typeof(EffectInstance).GetField("builtSkinMeshes", BindingFlags.NonPublic | BindingFlags.Static);
    static readonly FieldInfo Held = typeof(NifCache.Lease).GetField("held", BindingFlags.NonPublic | BindingFlags.Instance);

    static bool IsBuilt(EffectMesh em)
    {
        foreach (var f in new[] { Meshes, SkinMeshes })
            if (f?.GetValue(null) is System.Runtime.CompilerServices.ConditionalWeakTable<EffectMesh, ArrayMesh> t && t.TryGetValue(em, out _)) return true;
        return false;
    }

    void Run(List<string> fails)
    {
        void Check(bool ok, string what) { if (!ok) fails.Add(what); }
        var packs = PackSet.Shared(Settings.DataDir);
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        NifCache.Clear();
        int skill = int.TryParse(System.Environment.GetEnvironmentVariable("MS2_FXPRELOAD_SKILL"), out var s) ? s : 300001;
        int npc = int.TryParse(System.Environment.GetEnvironmentVariable("MS2_FXPRELOAD_NPC"), out var n) ? n : 23000101;
        if (PreloadType == null) { fails.Add("no effect preload"); return; }

        // the files: the skill's (as the own PC's) and the npc's skills' (as an npc's)
        var skills = SkillTable.For(packs);
        var table = EffectTable.For(packs);
        var row = World.FieldContents.Npcs(packs).Find(npc);
        var mine = EffectPreloadFiles(skills, skill).ToList();
        var theirs = (row?.SkillIds ?? Array.Empty<int>()).SelectMany(id => EffectPreloadFiles(skills, id)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        Check(mine.Count > 0, $"skill {skill} names no effect file");
        Check(theirs.Count > 0, $"npc {npc} names no skill effect file");

        var lease = new NifCache.Lease();
        var mb = new ModelBuilder(spec, packs);
        dynamic pre = Activator.CreateInstance(PreloadType, packs, mb, lease);
        pre.AddSkill(skill, 1, Ms2.Audio.SoundMusicEffectState.CasterMyPc);
        pre.AddNpc(npc);
        var t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        int steps = 0;
        while (pre.Step()) steps++;
        double ms = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        Check(steps == mine.Union(theirs, StringComparer.OrdinalIgnoreCase).Count(), $"{steps} steps for {mine.Union(theirs, StringComparer.OrdinalIgnoreCase).Count()} effect files");

        // every nif part's scene is in the model cache and its drawn meshes are built
        var nifs = mine.Concat(theirs).SelectMany(x => table.Get(x) ?? new List<EffectPart>())
            .Where(p => p.Type == "nif" && p.FilePath != null && p.FilePath.EndsWith(".nif", StringComparison.OrdinalIgnoreCase))
            .Select(p => p.FilePath.Replace('\\', '/').ToLowerInvariant()).Distinct().ToList();
        int scenes = 0, meshes = 0, unbuilt = 0;
        foreach (var nif in nifs)
        {
            var sc = NifCache.Model<EffectScene>(packs, CombatLayer.SceneKey(nif), NifCache.CacheClass.DependTime, null, () => null);
            if (sc == null) { if (packs.Exists(CombatLayer.EffectArchive, nif)) fails.Add($"{nif}: not in the model cache after the preload"); continue; }
            scenes++;
            foreach (var em in sc.Meshes.Where(m => !m.Master)) { meshes++; if (!IsBuilt(em)) unbuilt++; }
        }
        Check(scenes > 0, "no scene preloaded");
        Check(unbuilt == 0, $"{unbuilt} of {meshes} drawn meshes not built by the preload");
        int heldN = (Held?.GetValue(lease) as System.Collections.ICollection)?.Count ?? -1;
        Check(heldN == scenes, $"the lease holds {heldN} entries for {scenes} scenes");

        // the first play through the field's effect layer: no parse, no mesh build
        var parent = new Node3D();
        AddChild(parent);
        var combat = new CombatLayer(packs, mb, table, parent) { Lease = lease };
        var before = NifCache.Count.Models;
        int built0 = BuiltCount();
        t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        foreach (var x in mine) combat.PlayEffect(x, Vector3.Zero, 0f, Ms2.Audio.SoundMusicEffectState.CasterMyPc);
        foreach (var x in theirs) combat.PlayEffect(x, Vector3.Zero, 0f, Ms2.Audio.SoundMusicEffectState.CasterBoss);
        double play = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        Check(NifCache.Count.Models == before, $"the first play parsed {NifCache.Count.Models - before} scenes the preload did not");
        Check(BuiltCount() == built0, $"the first play built {BuiltCount() - built0} meshes the preload did not");
        GD.Print($"effect preload: skill {skill} + npc {npc}: {steps} effect files, {scenes} scenes, {meshes} meshes in {ms:0.0} ms; first play {play:0.0} ms");
        lease.Dispose();
        parent.QueueFree();
        NifCache.Clear();
    }

    /// <summary>The drawn meshes built so far in the mesh tables (both kinds).</summary>
    static int BuiltCount()
    {
        int c = 0;
        foreach (var f in new[] { Meshes, SkinMeshes })
            if (f?.GetValue(null) is System.Runtime.CompilerServices.ConditionalWeakTable<EffectMesh, ArrayMesh> t) c += t.Count();
        return c;
    }

    static IEnumerable<string> EffectPreloadFiles(SkillTable skills, int id)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0, n = skills.MotionCount(id, 1); i < n; i++)
        {
            var mo = skills.Motion(id, 1, i);
            if (mo == null) continue;
            var files = new List<string> { mo.MotionEffect, mo.SplashInvokeEffect, mo.LoopEffect, mo.EndEffect, mo.SplashEndEffect,
                mo.SplashDurationCastEffect, mo.LoopKeepEffect, mo.LoopEndEffect };
            if (mo.TagEffects != null) files.AddRange(mo.TagEffects.Values);
            files.AddRange(mo.HitEffects);
            foreach (var f in files) if (!string.IsNullOrEmpty(f) && seen.Add(f)) yield return f;
        }
    }
}
