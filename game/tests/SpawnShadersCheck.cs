using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;

namespace Ms2Godot.Tests;

/// <summary>
/// Scene check (res://tests/spawn_shaders.tscn), with a renderer: a monster that appears in play has no pipeline compiled at its first
/// draw. Monsters with a glow map and without one, each with a set of forms the ones before did not have, are read and readied as a
/// spawn does (a worker, <see cref="ModelBuilder.ReadyShaders(ModelData, bool, bool)"/>), then built and drawn by a view set as a field's
/// with its glow pass, then given the chaos light layer of a hit. The first ones were readied before there was a field, as the character
/// list does with the bodies it shows; one draws a heat haze, for which its view is drawn the first time. Before them the own player is
/// dressed on the main thread, as a field's load does it, and hit: its first draw is the load's, the hit's forms are counted. Prints the
/// pipelines each one had made, by who asked. Then two bosses appear in the game's own layer of the others (<see cref="RemoteLayer"/>), with the effects and signs they come with. Quits with 0 when no draw had to wait for one, else 1.
/// </summary>
public partial class SpawnShadersCheck : Node3D
{
    const string Archive = "Resource/Model/Npc";
    const int Each = 6, Frames = 12, First = 30, Listed = 4, Quiet = 60;
    static readonly RenderingServer.RenderingInfo[] Compilations =
    {
        RenderingServer.RenderingInfo.PipelineCompilationsMesh, RenderingServer.RenderingInfo.PipelineCompilationsSurface,
        RenderingServer.RenderingInfo.PipelineCompilationsDraw, RenderingServer.RenderingInfo.PipelineCompilationsSpecialization,
    };

    static ulong[] Compiled() => Compilations.Select(RenderingServer.GetRenderingInfo).ToArray();

    readonly List<(string Name, bool Glow, ModelData Data)> models = new();
    ModelBuilder builder;
    Camera3D camera;
    Task ready, listed;
    Node3D body;
    ulong[] before;
    readonly List<Net.ChaosLayers.Layer> layers = new();
    bool hit;
    int frame, at = -1, shown, bad, taking, quiet;
    ulong lastMade;
    PackSet packs;
    long last;
    double worst;

    public override void _Ready()
    {
        packs = PackSet.Shared(Settings.DataDir);
        models.Add(("the own player", false, null));
        RendererSettings.SetDisplayColours(GetViewport(), true);
        camera = new Camera3D { Position = new Vector3(0, 300, 600), Far = 10000, Current = true, Compositor = new Compositor { CompositorEffects = new Godot.Collections.Array<CompositorEffect> { new Ms2Bloom() } } };
        AddChild(camera);
        camera.LookAt(new Vector3(0, 80, 0));
        AddChild(new DirectionalLight3D { ShadowEnabled = true, RotationDegrees = new Vector3(-60, 30, 0) });
        AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(4000, 4000) } });
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        builder = new ModelBuilder(spec, packs) { TextureArchives = new[] { ModelBuilder.TextureArchive, Archive } };
        ModelBuilder.LoadShaderFiles();
        var known = new HashSet<string>();
        int glow = 0, plain = 0;
        bool haze = false;
        foreach (var nif in packs.List(Archive).Where(static e => e.EndsWith(".nif", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            if (glow >= Each && plain >= Each && haze) break;
            ModelData md;
            try { md = ModelData.Load(NifFile.Load(spec, packs.Read(Archive, nif))); } catch (Exception) { continue; }
            if (md.Meshes.Count == 0) continue;
            if (!haze && md.Meshes.Any(static m => m.Shimmer))
            {
                haze = true;
                models.Add((nif + " (haze)", md.Meshes.Any(static m => m.Textures.ContainsKey("glow")), md));
                continue;
            }
            bool g = md.Meshes.Any(static m => m.Textures.ContainsKey("glow"));
            if ((g ? glow : plain) >= Each) continue;
            if (!md.Meshes.Select(static m => $"{m.Blend} {m.ZWrite} {m.Textures.ContainsKey("glow")} {m.EnvMap != null} {m.Skinned} {ModelBuilder.CullDefine(m)}").Where(known.Add).Any()) continue;
            models.Add((nif, g, md));
            if (g) glow++; else plain++;
        }
        GD.Print($"spawn shaders: {glow} models with a glow map, {plain} without, {(haze ? 1 : 0)} with a haze");
    }

    public override void _Process(double delta)
    {
        frame++;
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (last != 0 && shown > 0) worst = Math.Max(worst, System.Diagnostics.Stopwatch.GetElapsedTime(last, now).TotalMilliseconds);
        last = now;
        if (frame < First) return;   // the renderer has drawn: it knows which passes a pipeline is for
        if (listed == null)
        {
            // the character list: no field yet, no glow pass
            var first = models.Skip(1).Take(Listed).Select(static m => m.Data).ToArray();
            listed = Task.Run(async () => { foreach (var md in first) await ModelBuilder.ReadyShaders(md, plain: true, baked: false); });
            return;
        }
        if (!GlowPass.Wanted)
        {
            if (!listed.IsCompleted) return;
            GlowPass.Wanted = true;
            GlowPass.Attach(this, camera);
            ShimmerPass.Attach(this, camera).Enabled = true;
            frame = 0;
            return;
        }
        if (body != null)
        {
            if (++shown < Frames) return;
            if (at == 0 && !hit)
            {
                // the load's draws and the workers' forms: over when nothing was made for a while
                ulong sum = Compiled().Aggregate(0ul, static (a, b) => a + b);
                quiet = sum == lastMade ? quiet + 1 : 0;
                lastMade = sum;
                if (quiet < Quiet) return;
                before = Compiled();
            }
            var made = Compiled().Zip(before, static (a, b) => a - b).ToArray();
            // the general pipelines alone hold a draw back; the specialised ones are made beside it
            bool ok = made[1] == 0 && made[2] == 0;
            if (!ok) bad++;
            GD.Print($"spawn shaders: {(ok ? "ok " : "BAD")} {(models[at].Glow ? "glow " : "plain")} surface {made[1]}, draw {made[2]}, special {made[3]}, longest frame {worst:0.0} ms: {(hit ? "hit " : "")}{models[at].Name}");
            if (!ok) GD.Print("spawn shaders:   new in the tree: " + string.Join("; ", NewForms(body)));
            if (!hit)
            {
                hit = true;
                shown = 0;
                worst = 0;
                before = Compiled();
                Hit(body);
                if (layers.Count > 0) taking++;
                return;
            }
            foreach (var layer in layers) Net.ChaosLayers.Remove(layer);
            layers.Clear();
            hit = false;
            body.Free();
            body = null;
            shown = 0;
            worst = 0;
        }
        if (ready == null)
        {
            if (++at >= models.Count)
            {
                bool all = bad == 0 && models.Count > Each && taking > 0;
                GD.Print($"spawn shaders: {models.Count} models, {taking} of them take a hit's layer, {bad} times a pipeline made at the first draw or the hit, {ShaderStore.DrawCount} forms compiled ahead: {(all ? "OK" : "FAIL")}");
                SetProcess(false);
                _ = Bosses(all);
                return;
            }
            var md = models[at].Data;
            // the fade's forms too, which play does not wait for: what is counted then is the first draw's alone
            // a listed one is not readied again: the game keeps the model it has read
            ready = at == 0 ? Task.CompletedTask : at <= Listed ? listed : Task.Run(async () => { await ModelBuilder.ReadyShaders(md, plain: true, baked: false); await Task.Delay(100); });
            return;
        }
        if (!ready.IsCompleted) return;
        ready = null;
        before = Compiled();
        body = at == 0 ? Look.PlayerLook.Build(new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs), packs).visual : builder.Build(models[at].Data, "Body");
        AddChild(body);
    }

    // what ChaosLightEffect does with the body of an actor that is hit
    void Hit(Node n)
    {
        if (n is MeshInstance3D mi && mi.HasMeta(Net.ChaosLayers.Meta))
            layers.Add(Net.ChaosLayers.Add(mi, 1, new Ms2.Formats.World.ChaosLightValues { Boost = 1, Exponent = 1, Dimmer = 1, R = 1, G = 1, B = 1 }));
        for (int i = 0; i < n.GetChildCount(); i++) Hit(n.GetChild(i));
    }
}
