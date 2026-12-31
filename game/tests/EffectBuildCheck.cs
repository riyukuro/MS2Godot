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
/// A new effect sets no material value that is its shader's default already (EffectInstance.Start), and draws the same as one
/// that sets them all (res://tests/effect_build.tscn; MS2_DATA, MS2_NIFXML). Every n-th effect file (MS2_BUILD_EVERY, default
/// 8; 1: all) is built twice with the same seed, once with every value set. Right after that no material of the first holds a
/// value equal to the default in the shader's text; then both run side by side, are faded and start again, and at every step
/// each mesh and system draws with the same values in both, a value never set counting as the shader's default. Two effects of one
/// scene share the frames of a flipbook, and the second still has them when the first is gone. The copies have materials of their own
/// here (EffectSameCheck compares those with the shared ones). Quits with 0.
/// </summary>
public partial class EffectBuildCheck : Node
{
    const string Archive = "Resource/Model/Effect";
    /// <summary>What one part (mesh or system) of a later copy of an effect may allocate, its share of the effect's own included.</summary>
    const int PartBytes = 3100;
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static Type Nested(string n) => typeof(EffectInstance).GetNestedType(n, BindingFlags.NonPublic);
    static readonly FieldInfo meshes = typeof(EffectInstance).GetField("meshes", Any), systems = typeof(EffectInstance).GetField("systems", Any),
        shading = Nested("PSys").GetField("Shading", Any), clones = Nested("PSys").GetField("Clones", Any), cloneMeshes = Nested("Clone").GetField("Meshes", Any),
        flips = Nested("MeshState").GetField("Flips", Any), frames = Nested("FlipState").GetField("V", Any);
    static readonly FieldInfo[] mats = new[] { "Mat", "Glow", "Caster" }.Select(n => Nested("MeshState").GetField(n, Any)).ToArray();

    /// <summary>The effect's meshes, the clones of its mesh particles and its quad systems, in one order for both plays.</summary>
    static List<object> Parts(EffectInstance fx)
    {
        var res = new List<object>();
        foreach (var ms in (System.Collections.IEnumerable)meshes.GetValue(fx)) res.Add(ms);
        foreach (var ps in (System.Collections.IEnumerable)systems.GetValue(fx))
        {
            if (shading.GetValue(ps) is { } sm) res.Add(sm);
            if (clones.GetValue(ps) is not Array all) continue;
            foreach (var cl in all)
                if (cl != null) foreach (var ms in (Array)cloneMeshes.GetValue(cl)) res.Add(ms);
        }
        return res;
    }

    static IEnumerable<(string Of, ShaderMaterial Mat)> Materials(object ms)
    {
        foreach (var f in mats) if (f.GetValue(ms) is ShaderMaterial m) yield return (f.Name, m);
    }

    static readonly object[] tracked = typeof(GodotObject).Assembly.GetType("Godot.DisposablesTracker") is { } t
        ? new[] { "GodotObjectInstances", "OtherInstances" }.Select(n => t.GetProperty(n, BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null)).Where(d => d != null).ToArray() : [];

    /// <summary>The sizes of the two tables GodotSharp keeps of all its wrappers. A table that is full is made anew, several MB,
    /// by the call that adds the next wrapper: whichever effect that is, the bytes are not its own.</summary>
    static (int Objects, int Others) Tables()
    {
        int Size(int i)
        {
            var tables = tracked[i].GetType().GetField("_tables", Any).GetValue(tracked[i]);
            return ((Array)tables.GetType().GetField("_buckets", Any).GetValue(tables)).Length;
        }
        return (Size(0), Size(1));
    }

    static string Text(Variant v) => v.VariantType == Variant.Type.Object ? v.AsGodotObject()?.GetInstanceId().ToString() : v.ToString();

    public override void _Ready()
    {
        var fails = new List<string>();
        int files = 0, unread = 0, atDefault = 0, set = 0, all = 0, steps = 0, compared = 0, shared = 0, own = 0, counted = 0, tableGrew = 0;
        long bytes = 0, bytesAll = 0, warmBytes = 0, parts = 0;
        EffectInstance.OwnMaterials = true;
        try
        {
            var packs = PackSet.Shared(Settings.DataDir);
            var spec = ModelBuilder.SharedSpec(Settings.NifXml);
            var builder = new ModelBuilder(spec, packs) { TextureArchives = [.. FieldBuilder.FieldTextureArchives] };
            int every = int.TryParse(System.Environment.GetEnvironmentVariable("MS2_BUILD_EVERY"), out int e) ? e : 8;
            var list = packs.List(Archive).Where(n => n.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal).ToList();
            for (int k = 0; k < list.Count; k += every)
            {
                string name = list[k];
                EffectScene scene;
                try { scene = EffectScene.Load(NifFile.Load(spec, packs.Read(Archive, name))); }
                catch (Exception) { unread++; continue; }
                if (scene.Meshes.Count == 0 && scene.Systems.Count == 0) continue;
                files++;
                bool mirror = files % 3 == 0, casts = files % 2 == 0;
                bool grew = false;
                EffectInstance Make(bool everything)
                {
                    EffectInstance.WriteDefaults = everything;
                    var before = Tables();
                    long at = GC.GetAllocatedBytesForCurrentThread();
                    var fx = new EffectInstance(scene, builder, 6, 1);
                    at = GC.GetAllocatedBytesForCurrentThread() - at;
                    if (Tables() != before) grew = true;
                    if (everything) bytesAll += warmBytes = at; else bytes += at;
                    AddChild(fx);
                    fx.SetProcess(false);
                    fx.FileSpace = mirror ? new Transform3D(Basis.FromScale(new Vector3(-1, 1, 1)), Vector3.Zero) : Transform3D.Identity;
                    if (casts) fx.CastShadows();
                    return fx;
                }
                var warm = Make(true);   // the first one of a scene fills what they all share, and is not counted
                bytesAll -= warmBytes;
                long bytesWas = bytes, bytesAllWas = bytesAll;
                grew = false;
                var pair = new[] { Make(true), Make(false) };

                if (grew) { tableGrew++; bytes = bytesWas; bytesAll = bytesAllWas; }   // neither of the two is counted, nor its parts
                else { counted++; parts += Parts(pair[1]).Count; }
                foreach (var ms in Parts(pair[1]))
                    foreach (var (of, mat) in Materials(ms))
                        foreach (var (n, d) in ShaderDefault.Of(mat.Shader))
                        {
                            using var v = mat.GetShaderParameter(n);
                            if (v.VariantType == Variant.Type.Nil) continue;
                            set++;
                            if (Text(v) != Text(d) || v.VariantType == Variant.Type.Vector3 && v.AsVector3() != d.AsVector3()) continue;   // a row a rounding away from the identity is a value
                            if (atDefault++ < 5) fails.Add($"{name}: a new {of} material is given {n}={Text(v)}, its shader's default");
                        }
                foreach (var ms in Parts(pair[0]))
                    foreach (var (_, mat) in Materials(ms))
                        foreach (var n in ShaderDefault.Of(mat.Shader).Keys) { using var v = mat.GetShaderParameter(n); if (v.VariantType != Variant.Type.Nil) all++; }

                // the frames of the flipbooks: one list for all effects of the scene
                var first = Parts(warm); var second = Parts(pair[1]);
                for (int i = 0; i < Math.Min(first.Count, second.Count); i++)
                    if (flips.GetValue(first[i]) is Array fa && flips.GetValue(second[i]) is Array fb)
                        for (int j = 0; j < fa.Length; j++) if (ReferenceEquals(frames.GetValue(fa.GetValue(j)), frames.GetValue(fb.GetValue(j)))) shared++; else own++;
                RemoveChild(warm); warm.Free();

                bool Same(string at)
                {
                    var a = Parts(pair[0]); var b = Parts(pair[1]);
                    if (a.Count != b.Count) { fails.Add($"{name} {at}: {a.Count} parts and {b.Count}"); return false; }
                    for (int i = 0; i < a.Count; i++)
                        foreach (var ((of, x), (_, y)) in Materials(a[i]).Zip(Materials(b[i])))
                        {
                            compared++;
                            if (x.Shader != y.Shader) { fails.Add($"{name} {at}: part {i}'s {of} has another shader"); return false; }
                            foreach (var n in MaterialCopy.UniformNames(x.Shader))
                            {
                                using var v = ShaderDefault.Get(x, n); using var w = ShaderDefault.Get(y, n);
                                if (Text(v) != Text(w)) { fails.Add($"{name} {at}: part {i}'s {of} draws with {n}={Text(w)}, want {Text(v)}"); return false; }
                            }
                        }
                    return true;
                }
                void Both(Action<EffectInstance> act) { for (int w = 0; w < 2; w++) { EffectInstance.WriteDefaults = w == 0; act(pair[w]); } }
                bool ok = Same("new");
                for (int s = 0; s < 40 && ok && !pair[0].Finished && !pair[1].Finished; s++)
                {
                    if (s is 10 or 14) Both(fx => fx.ExternalAlpha = s == 10 ? 0.5f : 1);
                    if (s == 20) Both(fx => fx.StartFadeOut(1));
                    if (s == 28) Both(fx => fx.Restart(0));
                    Both(fx => fx._Process(1.0 / 15));
                    if (pair[0].Finished || pair[1].Finished) break;
                    steps++;
                    ok = Same($"step {s}");
                }
                foreach (var fx in pair) if (IsInstanceValid(fx) && !fx.IsQueuedForDeletion()) { RemoveChild(fx); fx.QueueFree(); }
            }
            if (own > 0) fails.Add($"{own} flipbooks have frames of their own in a second effect of the scene");
            if (bytes / Math.Max(parts, 1) > PartBytes) fails.Add($"{bytes / Math.Max(parts, 1)} B allocated for each part of a new effect, at most {PartBytes}");
            if (compared < 1000 || shared < 10 || tableGrew > counted / 20) fails.Add("too little for the check");
        }
        catch (Exception e) { fails.Add(e.ToString()); }
        EffectInstance.WriteDefaults = EffectInstance.OwnMaterials = false;
        GD.Print($"effect build: {files} files ({unread} not read): {set} values set on new materials, {atDefault} of them the shader's default (all written: {all}); "
            + $"{bytes / Math.Max(counted, 1)} B an effect ({bytesAll / Math.Max(counted, 1)} B), {tableGrew} not counted (a wrapper table grew), {bytes / Math.Max(parts, 1)} B a part; {shared} flipbooks share their frames; {steps} steps, {compared} materials compared");
        foreach (var f in fails.Take(20)) GD.PrintErr("effect build: FAIL " + f);
        GD.Print(fails.Count == 0 ? "effect build: PASS" : $"effect build: FAIL ({fails.Count})");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
