using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// What is not drawn writes no material values, and is drawn again with the right ones (EffectInstance.Idle, CatchUpValues;
/// res://tests/effect_idle_values.tscn; MS2_DATA, MS2_NIFXML). Every n-th effect file (MS2_IDLE_EVERY, default 8; 1: all; MS2_IDLE_PART=i/n: the i-th of n shares of them) runs
/// twice with the same seed, side by side: one writes the values of every mesh and particle system at every step, the other
/// those of what it draws. On the way the effects take a node factor and lose it, fade out, and start again, as attached and
/// reused ones do. At every step, and right after each of those calls, each mesh and system that is drawn has the same value in every parameter
/// of its material and of its glow and shadow twins in both; and over a step a mesh or system that stays undrawn keeps all of its. Quits with 0.
/// </summary>
public partial class EffectIdleValuesCheck : Node
{
    const string Archive = "Resource/Model/Effect";
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly Type state = typeof(EffectInstance).GetNestedType("MeshState", BindingFlags.NonPublic), system = typeof(EffectInstance).GetNestedType("PSys", BindingFlags.NonPublic),
        clone = typeof(EffectInstance).GetNestedType("Clone", BindingFlags.NonPublic);
    static readonly FieldInfo meshes = typeof(EffectInstance).GetField("meshes", Any), systems = typeof(EffectInstance).GetField("systems", Any),
        drawn = state.GetField("Drawn", Any), shared = state.GetField("Shared", Any), shading = system.GetField("Shading", Any), count = system.GetField("Count", Any), on = system.GetField("Shown", Any),
        clones = system.GetField("Clones", Any), cloneMeshes = clone.GetField("Meshes", Any);
    static readonly FieldInfo[] mats = { state.GetField("Mat", Any), state.GetField("Glow", Any), state.GetField("Caster", Any) };

    readonly record struct Part(object State, bool Drawn, bool Shared);

    /// <summary>The effect's meshes, the live clones of its mesh particles and its quad systems, in one order for both plays.</summary>
    static List<Part> Parts(EffectInstance fx)
    {
        var res = new List<Part>();
        foreach (var ms in (System.Collections.IEnumerable)meshes.GetValue(fx)) res.Add(new Part(ms, (bool)drawn.GetValue(ms), false));
        foreach (var ps in (System.Collections.IEnumerable)systems.GetValue(fx))
        {
            if (shading.GetValue(ps) is { } sm) res.Add(new Part(sm, (int)count.GetValue(ps) > 0 && (bool)on.GetValue(ps), false));
            if (clones.GetValue(ps) is not Array all) continue;
            foreach (var cl in all)
                if (cl != null) foreach (var ms in (Array)cloneMeshes.GetValue(cl)) res.Add(new Part(ms, (bool)drawn.GetValue(ms), (bool)shared.GetValue(ms)));
        }
        return res;
    }

    static readonly FieldInfo each = state.GetField("Each", Any), twinMesh = state.GetField("Twin", Any), mesh = state.GetField("Node", Any);
    static readonly StringName[] own = new[] { "alpha", "tint", "mat_diffuse", "mat_ambient", "ho_emi", "ho_spec" }
        .Concat(new[] { "base", "glow", "detail", "normal", "dark", "decal" }.SelectMany(m => new[] { m + "_r0", m + "_r1" })).Select(n => new StringName(n)).ToArray();
    static readonly Dictionary<Shader, StringName[]> names = new();

    /// <summary>Every parameter of its materials and its instances, as text.</summary>
    static List<string> Values(object ms)
    {
        var res = new List<string>();
        foreach (var f in mats)
        {
            if (f.GetValue(ms) is not ShaderMaterial m) continue;
            if (!names.TryGetValue(m.Shader, out var list)) names[m.Shader] = list = MaterialCopy.UniformNames(m.Shader).ToArray();
            foreach (var n in list)
            {
                using var v = ShaderDefault.Get(m, n);
                res.Add($"{f.Name}.{n}={(v.VariantType == Variant.Type.Object ? v.AsGodotObject()?.GetInstanceId().ToString() : v.ToString())}");
            }
        }
        // a mesh particle's clone has its moving values on its instances, the materials being shared
        if (each.GetValue(ms) != null)
            foreach (var f in new[] { mesh, twinMesh })
                if (f.GetValue(ms) is MeshInstance3D node)
                    foreach (var n in own) res.Add($"{f.Name}'s {n}={RenderingServer.InstanceGeometryGetShaderParameter(node.GetInstance(), n)}");
        return res;
    }

    public override void _Ready()
    {
        var fails = new List<string>();
        int files = 0, steps = 0, compared = 0, undrawn = 0, again = 0, unread = 0, saved = 0, total = 0;
        try
        {
            var packs = PackSet.Shared(Settings.DataDir);
            var spec = ModelBuilder.SharedSpec(Settings.NifXml);
            var builder = new ModelBuilder(spec, packs) { TextureArchives = [.. FieldBuilder.FieldTextureArchives] };
            int every = int.TryParse(System.Environment.GetEnvironmentVariable("MS2_IDLE_EVERY"), out int e) ? e : 8;
            var all = packs.List(Archive).Where(n => n.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal).ToList();
            var part = (System.Environment.GetEnvironmentVariable("MS2_IDLE_PART") ?? "0/1").Split('/').Select(int.Parse).ToArray();
            for (int k = part[0] * every; k < all.Count; k += every * part[1])
            {
                string name = all[k];
                EffectScene scene;
                try { scene = EffectScene.Load(NifFile.Load(spec, packs.Read(Archive, name))); }
                catch (Exception) { unread++; continue; }
                if (scene.Meshes.Count == 0 && scene.Systems.Count == 0) continue;
                files++;
                var pair = new EffectInstance[2];   // writes everything, and what it draws
                for (int w = 0; w < 2; w++)
                {
                    EffectInstance.WriteIdle = w == 0;
                    AddChild(pair[w] = new EffectInstance(scene, builder, 6, 1));
                    pair[w].SetProcess(false);
                    pair[w].FileSpace = Transform3D.Identity;
                    if (files % 2 == 0) pair[w].CastShadows();
                }
                void Both(Action<EffectInstance> act) { for (int w = 0; w < 2; w++) { EffectInstance.WriteIdle = w == 0; act(pair[w]); } }

                string at = "";
                bool Same()
                {
                    var a = Parts(pair[0]); var b = Parts(pair[1]);
                    if (a.Count != b.Count) { fails.Add($"{name} {at}: {a.Count} parts and {b.Count}"); return false; }
                    for (int i = 0; i < a.Count; i++)
                    {
                        if (a[i].Drawn != b[i].Drawn) { fails.Add($"{name} {at}: part {i} is drawn in one play only"); return false; }
                        if (!b[i].Drawn) continue;
                        compared++;
                        var va = Values(a[i].State); var vb = Values(b[i].State);
                        for (int j = 0; j < va.Count; j++) if (va[j] != vb[j]) { fails.Add($"{name} {at}: part {i} has {vb[j]} for {va[j]}"); return false; }
                    }
                    return true;
                }
                bool ok = true;
                for (int s = 0; s < 150 && ok && !pair[0].Finished && !pair[1].Finished; s++)
                {
                    at = $"step {s}";
                    // a factor for a while, then a fade and a new start, then a factor taken away between two steps
                    if (s is 20 or 24 or 90) Both(fx => fx.ExternalAlpha = s == 24 ? 0 : 0.5f);
                    if (s is 30 or 95) Both(fx => fx.ExternalAlpha = 1);
                    if (s == 45) Both(fx => fx.StartFadeOut(3));
                    if (s == 60) Both(fx => fx.Restart(0));
                    if (s is 20 or 24 or 30 or 60 or 90 or 95) ok = Same();
                    var before = Parts(pair[1]).Where(p => !p.Drawn && !p.Shared).ToDictionary(p => p.State, p => Values(p.State));
                    var full = Parts(pair[0]).Where(p => !p.Drawn && !p.Shared).ToDictionary(p => p.State, p => Values(p.State));
                    Both(fx => fx._Process(1.0 / 15));
                    if (pair[0].Finished || pair[1].Finished) break;
                    steps++;
                    ok = ok && Same();
                    foreach (var p in Parts(pair[1]))
                    {
                        if (!before.TryGetValue(p.State, out var was)) continue;
                        if (p.Drawn) { again++; continue; }
                        undrawn++;
                        var now = Values(p.State);
                        for (int j = 0; j < now.Count && ok; j++) if (now[j] != was[j]) { fails.Add($"{name} {at}: undrawn, and {was[j]} went to {now[j]}"); ok = false; }
                    }
                    foreach (var p in Parts(pair[0]))
                        if (!p.Drawn && full.TryGetValue(p.State, out var was)) { var now = Values(p.State); for (int j = 0; j < now.Count; j++) { total++; if (now[j] != was[j]) saved++; } }
                }
                foreach (var fx in pair) if (IsInstanceValid(fx) && !fx.IsQueuedForDeletion()) { RemoveChild(fx); fx.QueueFree(); }
            }
            GD.Print($"effect idle values: {files} of {all.Count} files ({unread} not read), {steps} steps, {compared} drawn parts compared, {undrawn} undrawn part steps of which nothing was written "
                + $"(written the old way: {saved} values), {again} parts drawn again");
            if (undrawn < 1000 || saved < 1000 || again < 100) fails.Add("too little for the check");
        }
        catch (Exception e) { fails.Add(e.ToString()); }
        EffectInstance.WriteIdle = false;
        foreach (var f in fails.Take(20)) GD.PrintErr("effect idle values: FAIL " + f);
        GD.Print(fails.Count == 0 ? "effect idle values: PASS" : $"effect idle values: FAIL ({fails.Count})");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
