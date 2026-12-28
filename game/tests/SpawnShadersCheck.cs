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
/// with its glow pass. Prints the pipelines each one had made, by who asked. Then two bosses appear in the game's own layer of the others
/// (<see cref="RemoteLayer"/>), with the effects and signs they come with. Quits with 0 when no draw had to wait for one, else 1.
/// </summary>
public partial class SpawnShadersCheck : Node3D
{
    const string Archive = "Resource/Model/Npc";
    const int Each = 6, Frames = 12, First = 30;
    static readonly RenderingServer.RenderingInfo[] Compilations =
    {
        RenderingServer.RenderingInfo.PipelineCompilationsMesh, RenderingServer.RenderingInfo.PipelineCompilationsSurface,
        RenderingServer.RenderingInfo.PipelineCompilationsDraw, RenderingServer.RenderingInfo.PipelineCompilationsSpecialization,
    };

    static ulong[] Compiled() => Compilations.Select(RenderingServer.GetRenderingInfo).ToArray();

    readonly List<(string Name, bool Glow, ModelData Data)> models = new();
    ModelBuilder builder;
    Task ready;
    Node3D body;
    ulong[] before;
    int frame, at = -1, shown, bad;
    long last;
    double worst;

    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        GlowPass.Wanted = true;
        RendererSettings.SetDisplayColours(GetViewport(), true);
        var camera = new Camera3D { Position = new Vector3(0, 300, 600), Far = 10000, Current = true, Compositor = new Compositor { CompositorEffects = new Godot.Collections.Array<CompositorEffect> { new Ms2Bloom() } } };
        AddChild(camera);
        camera.LookAt(new Vector3(0, 80, 0));
        GlowPass.Attach(this, camera);
        AddChild(new DirectionalLight3D { ShadowEnabled = true, RotationDegrees = new Vector3(-60, 30, 0) });
        AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(4000, 4000) } });
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        builder = new ModelBuilder(spec, packs) { TextureArchives = new[] { ModelBuilder.TextureArchive, Archive } };
        ModelBuilder.LoadShaderFiles();
        var known = new HashSet<string>();
        int glow = 0, plain = 0;
        foreach (var nif in packs.List(Archive).Where(static e => e.EndsWith(".nif", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            if (glow >= Each && plain >= Each) break;
            ModelData md;
            try { md = ModelData.Load(NifFile.Load(spec, packs.Read(Archive, nif))); } catch (Exception) { continue; }
            if (md.Meshes.Count == 0) continue;
            bool g = md.Meshes.Any(ModelBuilder.HasGlowTwin);
            if ((g ? glow : plain) >= Each) continue;
            if (!md.Meshes.Select(static m => $"{m.Blend} {m.ZWrite} {ModelBuilder.HasGlowTwin(m)} {m.EnvMap != null} {m.Skinned} {ModelBuilder.CullDefine(m)}").Where(known.Add).Any()) continue;
            models.Add((nif, g, md));
            if (g) glow++; else plain++;
        }
        GD.Print($"spawn shaders: {glow} models with a glow map, {plain} without");
    }

    public override void _Process(double delta)
    {
        frame++;
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (last != 0 && shown > 0) worst = Math.Max(worst, System.Diagnostics.Stopwatch.GetElapsedTime(last, now).TotalMilliseconds);
        last = now;
        if (frame < First) return;   // the renderer has drawn: it knows which passes a pipeline is for
        if (body != null)
        {
            if (++shown < Frames) return;
            var made = Compiled().Zip(before, static (a, b) => a - b).ToArray();
            // the general pipelines alone hold a draw back; the specialised ones are made beside it
            bool ok = made[1] == 0 && made[2] == 0;
            if (!ok) bad++;
            GD.Print($"spawn shaders: {(ok ? "ok " : "BAD")} {(models[at].Glow ? "glow " : "plain")} surface {made[1]}, draw {made[2]}, special {made[3]}, longest frame {worst:0.0} ms: {models[at].Name}");
            body.Free();
            body = null;
            shown = 0;
            worst = 0;
        }
        if (ready == null)
        {
            if (++at >= models.Count)
            {
                bool all = bad == 0 && models.Count >= Each;
                GD.Print($"spawn shaders: {models.Count} models, {bad} with a pipeline made at their first draw: {(all ? "OK" : "FAIL")}");
                SetProcess(false);
                _ = Bosses(all);
                return;
            }
            var md = models[at].Data;
            // the fade's forms too, which play does not wait for: what is counted then is the first draw's alone
            ready = Task.Run(async () => { await ModelBuilder.ReadyShaders(md, plain: true, baked: false); await Task.Delay(100); });
            return;
        }
        if (!ready.IsCompleted) return;
        ready = null;
        before = Compiled();
        body = builder.Build(models[at].Data, "Body");
        AddChild(body);
    }
}
