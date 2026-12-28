using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2Godot.Net;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// What an effect with mesh particles costs (res://tests/mesh_particle_cost.tscn, game data). Lists the effects of
/// MS2_PARTICLE_FX (a part of the file's name, default "carparadeblackbean_attack_01_c_additional", what Black Bean keeps on
/// itself for ten seconds in turn: up to 270 particle meshes) that have a mesh particle system, or with MS2_PARTICLE_NPC=id
/// those of that npc's skills: each particle mesh and what moves on it, the most shown at once, the nodes and materials made,
/// the main thread's time a step. In a window also the CPU time of the main and the render thread and the GPU's a frame
/// (ThreadCost), the effect played again as it ends, at MS2_PARTICLE_FPS steps a second (default 60).
/// MS2_PARTICLE_OWN=1: with a material for each particle, as before they shared theirs. MS2_PARTICLE_UNDRAWN=1: moved, not drawn.
/// MS2_PARTICLE_PICTURES=1, in a window: instead each effect is drawn both ways, and all pictures must be the same.
/// </summary>
public partial class MeshParticleCostCheck : Node3D
{
    static readonly double Frame = 1.0 / (double.TryParse(System.Environment.GetEnvironmentVariable("MS2_PARTICLE_FPS"), NumberStyles.Float, CultureInfo.InvariantCulture, out double fps) ? fps : 60);
    readonly List<string> fails = new();

    static string F(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    public override void _Ready() => _ = Guarded();

    async System.Threading.Tasks.Task Guarded()
    {
        try { await Run(); } catch (Exception e) { fails.Add(e.ToString()); }
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "mesh particle cost: ALL OK" : $"mesh particle cost: {fails.Count} failed");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    static void Each(Node n, Action<Node> f) { f(n); for (int i = 0; i < n.GetChildCount(); i++) Each(n.GetChild(i), f); }

    async System.Threading.Tasks.Task Run()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var table = EffectTable.For(packs);
        string want = System.Environment.GetEnvironmentVariable("MS2_PARTICLE_FX") is { Length: > 0 } v ? v : "carparadeblackbean_attack_01_c_additional";
        bool drawn = DisplayServer.GetName() != "headless";
        AddChild(new Camera3D { Current = true, Position = new Vector3(0, 900, 1500), RotationDegrees = new Vector3(-28, 0, 0), Far = 20000 });
        var view = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(view, true);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        HashSet<string> named = null;
        if (System.Environment.GetEnvironmentVariable("MS2_PARTICLE_NPC") is { Length: > 0 } npc)
        {
            named = new(StringComparer.OrdinalIgnoreCase);
            var motions = new SkillTable(packs);
            foreach (int id in new NpcTable(packs).Find(int.Parse(npc, CultureInfo.InvariantCulture)).SkillIds)
                for (int i = 0; i < motions.MotionCount(id, 1); i++)
                {
                    if (motions.Motion(id, 1, i) is not { } m) continue;
                    foreach (var f in new[] { m.MotionEffect, m.EndEffect, m.LoopKeepEffect, m.LoopEndEffect, m.LoopEffect, m.SplashInvokeEffect, m.SplashEndEffect, m.SplashDurationCastEffect }
                                 .Concat(m.TagEffects?.Values ?? Enumerable.Empty<string>()).Concat(m.HitEffects).Concat(m.AttackEffects))
                        if (!string.IsNullOrEmpty(f) && named.Add(f.Replace('\\', '/').ToLowerInvariant())) GD.Print($"mesh particle cost: skill {id} motion {i}: {f}");
                }
        }
        EffectInstance.OwnMaterials = System.Environment.GetEnvironmentVariable("MS2_PARTICLE_OWN") == "1";
        bool pictures = System.Environment.GetEnvironmentVariable("MS2_PARTICLE_PICTURES") == "1";
        bool undrawn = System.Environment.GetEnvironmentVariable("MS2_PARTICLE_UNDRAWN") == "1";   // meshes stepped, not drawn
        int found = 0;
        foreach (var entry in packs.List("Xml").Where(e => e.StartsWith("effect/", StringComparison.Ordinal) && e.EndsWith(".xml", StringComparison.Ordinal)).OrderBy(e => e, StringComparer.Ordinal))
        {
            string xml = entry["effect/".Length..];
            if (named != null ? !named.Contains(xml) : !xml.Contains(want, StringComparison.OrdinalIgnoreCase)) continue;
            var skills = new RegionSkills(packs, builder) { ProcessMode = ProcessModeEnum.Disabled };
            AddChild(skills);
            var on = new Node3D { ProcessMode = ProcessModeEnum.Disabled };
            on.SetMeta(EffectAttach.PlainNodeMeta, true);
            AddChild(on);
            List<EffectInstance> Live() { var l = new List<EffectInstance>(); Each(this, n => { if (n is EffectInstance { Finished: false } e && !n.IsQueuedForDeletion()) l.Add(e); }); return l; }
            skills.SpawnOn(xml, on, 3);
            var parts = Live();
            if (!parts.Any(p => p.PoolScene.Systems.Any(d => d.MasterNodes.Length > 0))) { skills.Free(); on.Free(); continue; }
            found++;
            if (pictures)
            {
                foreach (var p in parts.Select(p => p.PoolScene).Distinct().Where(p => p.Systems.Any(d => d.MasterNodes.Length > 0) && drawnScenes.Add(p)).ToList())
                    await Pictures(xml, p, builder);
                skills.Free(); on.Free();
                continue;
            }
            foreach (var p in parts.Select(p => p.PoolScene).Distinct())
                foreach (var d in p.Systems.Where(d => d.MasterNodes.Length > 0))
                    foreach (var em in d.MasterMeshes.SelectMany(g => g).Select(k => p.Meshes[k]))
                        GD.Print(F($"mesh particle cost:   system {d.Name} world {d.WorldSpace} mesh {em.Mesh.Name}: {em.Mesh.Positions.Length / 3} vertices, blend {em.Mesh.Blend} flags 0x{em.Mesh.AlphaFlags:x} no sort {em.Mesh.NoSort} shimmer {em.Mesh.Shimmer} glow {em.GlowMask} ho {em.Ho != null}; animated: alpha {em.Alpha != null} colours {em.Colors.Count} uv {string.Join(',', em.Uv.Select(u => u.Slot + ":" + u.Operation))} flips {em.Flips.Count} morph {em.Morph != null}; billboard {p.Nodes[em.Node].Billboard}"));
            int most = 0, steps = 0; double ms = 0, worst = 0, render = 0, gpu = 0; int frames = 0;
            var draws = new List<double>();
            int length = drawn ? 1500 : 400;
            var cost = new ThreadCost(); ThreadCost.FindRenderThread();
            for (int i = 0; i < length; i++)
            {
                var live = Live();
                if (live.Count == 0) { skills.EndEffectsOn(on); skills.SpawnOn(xml, on, 3); live = Live(); }
                long t0 = Stopwatch.GetTimestamp();
                foreach (var fx in live) fx._Process(Frame);
                if (undrawn) Each(this, n => { if (n is MeshInstance3D { Layers: not 0 } m) m.Layers = 0; });
                double step = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
                if (i > 60) { ms += step; worst = Math.Max(worst, step); steps++; }
                most = Math.Max(most, live.Sum(f => f.VisibleCloneCount));
                if (!drawn) continue;
                if (i == 300) cost.Begin(); else if (i > 300) cost.Frame(view);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (i > 60 && i < 300) { double r = RenderingServer.ViewportGetMeasuredRenderTimeCpu(view); render += r; draws.Add(r); gpu += RenderingServer.ViewportGetMeasuredRenderTimeGpu(view); frames++; }
            }
            if (drawn) GD.Print($"mesh particle cost:   by thread, {(EffectInstance.OwnMaterials ? "a material each" : "shared materials")}: {cost.End()}");
            int meshes = 0; var mats = new HashSet<ulong>();
            Each(on, n => Count(n)); Each(skills, n => Count(n));
            void Count(Node n) { if (n is MeshInstance3D m) { meshes++; if (m.MaterialOverride is { } o) mats.Add(o.GetInstanceId()); } }
            draws.Sort();
            GD.Print(F($"mesh particle cost: {xml}: {parts.Count} parts, most {most} particle meshes shown, {meshes} mesh nodes, {mats.Count} materials; main {ms / steps:F3} ms a step, worst {worst:F2}")
                + (drawn ? F($"; render {render / frames:F3} (p99 {draws[(int)(draws.Count * .99)]:F3}) gpu {gpu / frames:F3} ms, draws {RenderingServer.ViewportGetRenderInfo(view, RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.DrawCallsInFrame)}") : ""));
            skills.Free(); on.Free();
        }
        if (found == 0) fails.Add($"no effect named *{want}* has a mesh particle system");
        if (pictures) GD.Print($"mesh particle cost: {drawnScenes.Count} scenes drawn both ways, {compared} pictures, {withClones} of them with particle meshes, {different} different, {blank} scenes that showed nothing");
    }

    // MS2_PARTICLE_OWN=1 with the pictures: a material each in both worlds, what differs then is the picture's own chance
    static readonly bool bothOwn = System.Environment.GetEnvironmentVariable("MS2_PARTICLE_OWN") == "1";
    readonly HashSet<Ms2.Formats.Model.EffectScene> drawnScenes = new();
    int compared, withClones, different, blank;

    /// <summary>One scene of an effect in two worlds of its own, with a material for each clone and with shared ones, the same
    /// random numbers and steps: every picture must be the same to the last bit, on all layers (colour, glow mask, shimmer).</summary>
    async System.Threading.Tasks.Task Pictures(string xml, Ms2.Formats.Model.EffectScene scene, ModelBuilder builder)
    {
        var views = new SubViewport[2]; var fx = new EffectInstance[2];
        for (int k = 0; k < 2; k++)
        {
            views[k] = new SubViewport { Size = new Vector2I(480, 360), OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
            AddChild(views[k]);
            using var env = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.35f, 0.3f, 0.45f) };
            views[k].AddChild(new Camera3D { Current = true, Position = new Vector3(0, 700, 1100), RotationDegrees = new Vector3(-28, 0, 0), Far = 20000, CullMask = 0xFFFFF, Environment = env });
            EffectInstance.OwnMaterials = k == 0 || bothOwn;
            fx[k] = new EffectInstance(scene, builder, 0, 7) { ProcessMode = ProcessModeEnum.Disabled };
            views[k].AddChild(fx[k]);
        }
        bool any = false; int first = -1, off = 0, max = 0;
        for (int i = 0; i < 150; i++)
        {
            for (int k = 0; k < 2; k++) { EffectInstance.OwnMaterials = k == 0 || bothOwn; if (IsInstanceValid(fx[k])) fx[k]._Process(1 / 40.0); }
            if (i % 10 != 9) continue;
            // draws at exactly the same depth (planes of several particles at one point) have no order of their own in the
            // renderer: here each has one, the same in both worlds
            for (int k = 0; k < 2; k++) { int at = 0; Each(views[k], n => { if (n is GeometryInstance3D g) g.SortingOffset = ++at * 0.002f; }); }
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var a = views[0].GetTexture().GetImage(); using var b = views[1].GetTexture().GetImage();
            byte[] x = a.GetData(), y = b.GetData();
            compared++;
            if (fx[1].VisibleCloneCount > 0) withClones++;
            int n = 0;
            for (int j = 0; j < x.Length; j++) { if (x[j] != y[j]) { n++; max = Math.Max(max, Math.Abs(x[j] - y[j])); } }
            for (int j = 4; j < x.Length && !any; j++) any = x[j] != x[j % 4];
            if (n == 0) continue;
            different++; off += n;
            if (first < 0) { first = i; if (System.Environment.GetEnvironmentVariable("MS2_PARTICLE_SHOT") is { Length: > 0 } to) { a.SavePng(to + "-own.png"); b.SavePng(to + "-shared.png"); } }
        }
        if (!any) blank++;
        if (first >= 0) fails.Add($"{xml}: the pictures differ from step {first} on, {off} values, at most by {max}");
        EffectInstance.OwnMaterials = false;
        foreach (var v in views) v.QueueFree();
    }
}
