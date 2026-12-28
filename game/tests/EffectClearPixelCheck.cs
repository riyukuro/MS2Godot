using System;
using System.Collections;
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
/// Scene check (res://tests/effect_clear_pixel.tscn, needs a renderer) that an effect's pixel that ends early because its opacity
/// is 0 (EffectInstance's mesh, quad and glow mask shaders) leaves the picture as it was: the drop effects and a share of all effects
/// are drawn at two times over a grey ground, once as they are and once with the early ends taken out and the point
/// filter read as it was before (the half texel of a linear sampler), and the pictures are held against each other. "--every n" sets the
/// share, "--shots folder" keeps the pairs that differ. Quits with 0 when all hold, else 1.
/// </summary>
public partial class EffectClearPixelCheck : Node
{
    const string Archive = "Resource/Model/Effect";
    const int Side = 160, Views = 32, Settle = 3;
    static readonly double[] Times = { 0.4, 1.3 };
    const string WasPoint = @"vec4 map_was(sampler2D s, vec2 o, int cl, int fl) {
    if (fl != 0) return map_tex(s, o, cl, fl);
    vec2 n = vec2(max(textureSize(s, 0), ivec2(1)));
    return textureLod(s, (floor(map_hold(o, cl, textureSize(s, 0)) * n) + 0.5) / n, 0.0);
}
";

    static string Arg(string name) => Array.IndexOf(TestHooks.Args(), name) is >= 0 and var i ? TestHooks.Args()[i + 1] : null;

    readonly SubViewport[] views = new SubViewport[Views];
    readonly Camera3D[] cameras = new Camera3D[Views];
    readonly EffectInstance[] shown = new EffectInstance[Views];
    readonly string[] names = new string[Views];
    readonly Image[] first = new Image[Views];
    readonly Dictionary<Shader, Shader> was = new();
    readonly List<(ShaderMaterial Mat, Shader Is)> swapped = new();
    readonly List<string> fails = new();
    readonly FieldInfo meshesF = typeof(EffectInstance).GetField("meshes", BindingFlags.NonPublic | BindingFlags.Instance);
    PackSet packs;
    NifSpec spec;
    ModelBuilder builder;
    List<string> entries;
    int next, time, waited = -30 /* new views take a few frames to be whole */, drawn, compared, lit, worst;
    bool before;

    // the shader without its early ends, or null when it has none
    Shader Was(Shader s)
    {
        if (was.TryGetValue(s, out var w)) return w;
        var lines = s.Code.Split('\n');
        var kept = lines.Where(static l => !(l.Contains("discard;") && l.Contains("block_clear("))).ToArray();
        if (kept.Length < lines.Length)
        {
            string code = string.Join('\n', kept);
            int body = code.IndexOf("void fragment() {", StringComparison.Ordinal);
            w = new Shader { Code = code[..body] + WasPoint + code[body..].Replace("map_tex(", "map_was(") };
        }
        return was[s] = w;
    }

    public override void _Ready()
    {
        GlowPass.Wanted = true;
        packs = PackSet.Shared(Settings.DataDir);
        spec = ModelBuilder.SharedSpec(Settings.NifXml);
        builder = new ModelBuilder(spec, packs) { TextureArchives = new[] { ModelBuilder.TextureArchive, Archive } };
        int every = Arg("--every")?.ToInt() ?? 25;
        entries = packs.List(Archive).Where(static e => e.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)).OrderBy(static e => e, StringComparer.Ordinal)
            .Where((e, i) => i % every == 0 || e.Contains("eff_dropeffect", StringComparison.OrdinalIgnoreCase)).ToList();
        for (int i = 0; i < Views; i++)
        {
            AddChild(views[i] = new SubViewport { Size = new Vector2I(Side, Side), OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always });
            views[i].AddChild(cameras[i] = new Camera3D { Current = true, Projection = Camera3D.ProjectionType.Orthogonal, Far = 40000, CullMask = uint.MaxValue });
            views[i].AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.35f, 0.4f, 0.3f) } });
        }
        Fill();
    }

    void Fill()
    {
        for (int i = 0; i < Views; i++)
        {
            shown[i]?.Free();
            shown[i] = null;
            while (shown[i] == null && next < entries.Count)
            {
                string entry = names[i] = entries[next++];
                EffectScene scene;
                try { scene = EffectScene.Load(NifFile.Load(spec, packs.Read(Archive, entry))); }
                catch (Exception) { continue; }   // the loader's own tests name these
                var fx = shown[i] = new EffectInstance(scene, builder, 60, 1) { ProcessMode = ProcessModeEnum.Disabled, Release = static _ => { } };
                views[i].AddChild(fx);
                Step(fx, Times[0]);
                Frame(i, fx);
                drawn++;
            }
        }
        time = 0;
        before = false;
    }

    static void Step(EffectInstance fx, double by) { for (double t = 0; t < by; t += 1.0 / 30) fx.StepBy(1f / 30); }

    void Frame(int i, EffectInstance fx)
    {
        var box = new Aabb();
        bool any = false;
        foreach (var n in fx.FindChildren("*", nameof(MeshInstance3D), true, false))
        {
            if (n is not MeshInstance3D { Mesh: not null } m || !m.IsVisibleInTree()) continue;
            var b = m.GlobalTransform * m.GetAabb();
            if (!b.IsFinite()) continue;
            box = any ? box.Merge(b) : b;
            any = true;
        }
        float size = Mathf.Clamp(box.Size.Length(), 10, 8000);
        cameras[i].Size = size;
        cameras[i].Position = box.GetCenter() + new Vector3(0, 0.5f, 0.86f) * 10000;
        cameras[i].LookAt(box.GetCenter());
    }

    void Swap(ShaderMaterial mat)
    {
        if (mat?.Shader is not { } s || Was(s) is not { } w) return;
        swapped.Add((mat, s));
        mat.Shader = w;
    }

    void Swap()
    {
        foreach (var fx in shown)
        {
            if (fx == null) continue;
            foreach (var ms in (IEnumerable)meshesF.GetValue(fx))
                foreach (var f in new[] { "Mat", "Glow" })
                    Swap(ms.GetType().GetField(f).GetValue(ms) as ShaderMaterial);
            foreach (var n in fx.FindChildren("*", nameof(MultiMeshInstance3D), true, false))
                if (n is MultiMeshInstance3D { Multimesh.Mesh: QuadMesh quad }) Swap(quad.Material as ShaderMaterial);
        }
    }

    public override void _Process(double delta)
    {
        if (++waited < Settle) return;
        waited = 0;
        if (!before)
        {
            for (int i = 0; i < Views; i++) first[i] = shown[i] == null ? null : views[i].GetTexture().GetImage();
            Swap();
            before = true;
            return;
        }
        for (int i = 0; i < Views; i++) if (shown[i] != null) Compare(i, first[i], views[i].GetTexture().GetImage());
        foreach (var (mat, s) in swapped) mat.Shader = s;
        swapped.Clear();
        before = false;
        if (++time < Times.Length) { foreach (var fx in shown) if (fx != null) Step(fx, Times[time] - Times[time - 1]); return; }
        if (next < entries.Count) { Fill(); return; }
        GD.Print($"effect clear pixel: {drawn} effects, {compared} pairs of pictures, {lit} with something drawn, {was.Values.Count(static w => w != null)} shaders held against themselves without the early end, worst step {worst} of 255");
        if (drawn == 0 || lit < compared / 3) fails.Add("too few effects were drawn");
        foreach (var f in fails) GD.Print("effect clear pixel: FAIL " + f);
        GD.Print(fails.Count == 0 ? "effect clear pixel: OK" : $"effect clear pixel: {fails.Count} FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
        SetProcess(false);
    }

    void Compare(int i, Image a, Image b)
    {
        a.Convert(Image.Format.Rgb8);
        b.Convert(Image.Format.Rgb8);
        byte[] p = a.GetData(), q = b.GetData();
        int far = 0, max = 0, seen = 0;
        for (int k = 0; k < p.Length; k++)
        {
            int d = Math.Abs(p[k] - q[k]);
            if (d > 2) far++;
            max = Math.Max(max, d);
            if (Math.Abs(p[k] - p[k % 3]) > 8) seen++;
        }
        compared++;
        if (seen > 30) lit++;
        worst = Math.Max(worst, max);
        // a point filtered map's texel edge can fall on the other side of a pixel's middle here and there
        if (far <= 60) return;
        fails.Add($"{names[i]} at {Times[time]} s: {far} values differ, by up to {max}");
        if (Arg("--shots") is { } dir) { a.SavePng($"{dir}/{next}-{i}-{time}-is.png"); b.SavePng($"{dir}/{next}-{i}-{time}-was.png"); }
    }
}
