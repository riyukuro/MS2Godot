using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/seq_flip.tscn): the texture flipbooks kf sequences drive (KfAnimation.TextureFlip, an
/// NiFlipController evaluator; NiFlipController::UpdateValue sets the map to the controller's source at the index) draw on
/// the built model. Over every kfm of the Map model archive whose sequences carry one: each flip on a base or glow map the
/// mesh has (ModelBuilder.SeqFlipFrames) has a discrete track on the mesh and on its glow twin, and both materials take the
/// instance form and hold the sources as a texture array with the map's bit in flip_maps. Then the firepot's "on" sequence
/// is played: the drawn index follows the evaluator's step keys, and advancing the player allocates nothing on this thread
/// (the tracks run in the engine; no game code runs per frame).
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when it holds, else 1.
/// </summary>
public partial class SeqFlipCheck : Node
{
    const string MapArchive = "Resource/Model/Map";
    const string Firepot = "common/functobj/ca_functobj_firepot_a01";
    const string Candle = "common/functobj/fa_functobj_candle_a01";

    readonly List<string> fails = new();

    public override void _Ready()
    {
        try { Sweep(); Play(); PlayCandle(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        GD.Print($"seq flip check: {(fails.Count == 0 ? "OK" : "FAIL\n  " + string.Join("\n  ", fails.Take(60)))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    static int TrackOf(Animation anim, string node, string prop)
    {
        var want = new NodePath($"{node}:{prop}");
        for (int t = 0; t < anim.GetTrackCount(); t++)
            if (anim.TrackGetType(t) == Animation.TrackType.Value && anim.TrackGetPath(t) == want) return t;
        return -1;
    }

    /// <summary>The material's flip array of <paramref name="map"/> holds <paramref name="layers"/> layers and its bit is set.</summary>
    static string MaterialWrong(ShaderMaterial sm, int map, int layers)
    {
        if (sm == null) return "no shader material";
        if (!ModelBuilder.HasInstanceParams(sm.Shader)) return "not the instance form";
        string param = map == 0 ? ShaderParam.FlipBaseTex : ShaderParam.FlipGlowTex;
        int bit = map == 0 ? 1 : 2;
        if (sm.GetShaderParameter(param).Obj is not Texture2DArray arr) return $"no {param}";
        if (arr.GetLayers() != layers) return $"{param} has {arr.GetLayers()} layers, want {layers}";
        if ((sm.GetShaderParameter(ShaderParam.FlipMaps).AsInt32() & bit) == 0) return $"flip_maps lacks bit {bit}";
        return null;
    }

    void Sweep()
    {
        GlowPass.Wanted = true;
        var packs = PackSet.Shared(Settings.DataDir);
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        var builder = new ModelBuilder(spec, packs) { TextureArchives = new[] { ModelBuilder.TextureArchive, MapArchive } };
        int models = 0, flips = 0, drawn = 0, twins = 0, skipped = 0;
        foreach (var kfmEntry in packs.List(MapArchive).Where(e => e.EndsWith(".kfm", StringComparison.Ordinal)).OrderBy(e => e, StringComparer.Ordinal))
        {
            string folder = kfmEntry[..kfmEntry.LastIndexOf('/')];
            KfmFile kfm;
            try { kfm = KfmFile.Load(packs.Read(MapArchive, kfmEntry)); } catch (Exception) { continue; }
            string nifEntry = $"{folder}/{Path.GetFileName(kfm.Nif.Replace('\\', '/')).ToLowerInvariant()}";
            if (!packs.Exists(MapArchive, nifEntry)) continue;
            var kfs = new List<(string entry, string seqName, KfAnimation kf)>();
            foreach (var (k, seqName) in kfm.Sequences
                .Select(s => ($"{folder}/{Path.GetFileName(s.KfPath.Replace('\\', '/')).ToLowerInvariant()}", s.Name)).Distinct())
            {
                if (!packs.Exists(MapArchive, k)) continue;
                var kf = KfAnimation.Load(NifFile.Load(spec, packs.Read(MapArchive, k)), seqName);
                if (kf != null && kf.TextureFlip.Count > 0) kfs.Add((k, seqName, kf));
            }
            if (kfs.Count == 0) continue;
            var md = ModelData.Load(NifFile.Load(spec, packs.Read(MapArchive, nifEntry)));
            builder.TextureArchives = new[] { ModelBuilder.TextureArchive, MapArchive };
            var body = builder.Build(md, "M");
            AddChild(body);
            var model = body.GetNode("Model");
            models++;
            foreach (var (entry, seqName, kf) in kfs)
            {
                var anim = ModelBuilder.BuildAnimation(kf, md);
                foreach (var ((node, map), index) in kf.TextureFlip)
                {
                    flips++;
                    string prop = map == 0 ? ModelBuilder.SeqFlipBaseProperty : map == 4 ? ModelBuilder.SeqFlipGlowProperty : null;
                    foreach (var m in md.Meshes.Where(m => m.Name == node).GroupBy(m => ModelBuilder.MeshNodePath(md, m)).Select(g => g.First()))
                    {
                        string path = ModelBuilder.MeshNodePath(md, m), tag = $"{entry}:{seqName} {node} map {map}";
                        var frames = ModelBuilder.SeqFlipFrames(m, map);
                        if (prop == null || frames == null)
                        {
                            skipped++;
                            if (prop != null && TrackOf(anim, path, prop) >= 0) fails.Add($"{tag}: a track on a map the mesh does not flip");
                            continue;
                        }
                        drawn++;
                        int mine = TrackOf(anim, path, prop);
                        if (mine < 0) { fails.Add($"{tag}: no track on the mesh"); continue; }
                        if (anim.ValueTrackGetUpdateMode(mine) != Animation.UpdateMode.Discrete) fails.Add($"{tag}: the track is not discrete");
                        // every key is a source index, and the last is where the evaluator ends
                        int n = anim.TrackGetKeyCount(mine);
                        for (int i = 0; i < n; i++)
                        {
                            float v = (float)anim.TrackGetKeyValue(mine, i);
                            if (v < 0 || v >= frames.Length || v != MathF.Floor(v)) { fails.Add($"{tag}: key {i} is {v}"); break; }
                        }
                        int end = ModelBuilder.FlipIndex(index(kf.Duration), frames.Length);
                        if ((float)anim.TrackGetKeyValue(mine, n - 1) != end) fails.Add($"{tag}: ends on {anim.TrackGetKeyValue(mine, n - 1)}, the evaluator on {end}");
                        var mi = model.GetNodeOrNull<MeshInstance3D>(path);
                        if (mi == null) { fails.Add($"{tag}: no mesh node at {path}"); continue; }
                        if (MaterialWrong(mi.Mesh?.SurfaceGetMaterial(0) as ShaderMaterial, map, frames.Length) is { } w) fails.Add($"{tag}: the mesh's material: {w}");
                        if (!ModelBuilder.HasGlowTwin(m)) continue;
                        var twin = model.GetNodeOrNull<MeshInstance3D>(path + ModelBuilder.GlowSuffix);
                        if (twin == null) continue;   // a glow map the data lacks: no twin
                        twins++;
                        if (TrackOf(anim, path + ModelBuilder.GlowSuffix, prop) < 0) fails.Add($"{tag}: no track on the glow twin");
                        if (MaterialWrong(twin.MaterialOverride as ShaderMaterial, map, frames.Length) is { } tw) fails.Add($"{tag}: the twin's material: {tw}");
                    }
                }
            }
            body.Free();
        }
        GD.Print($"seq flip check: {Settings.DataDir}: {models} models, {flips} sequence/node flips: {drawn} mesh maps drawn ({twins} with a glow twin too), {skipped} skipped (detail map or no such map)");
        if (drawn == 0) fails.Add("no flip drawn");
    }

    /// <summary>The firepot's "on" sequence on the built model: the drawn index at each step, and the allocation of advancing.</summary>
    void Play()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        var builder = new ModelBuilder(spec, packs) { TextureArchives = new[] { ModelBuilder.TextureArchive, MapArchive } };
        var md = ModelData.Load(NifFile.Load(spec, packs.Read(MapArchive, $"{Firepot}/ca_functobj_firepot_a01.nif")));
        var kf = KfAnimation.Load(NifFile.Load(spec, packs.Read(MapArchive, $"{Firepot}/ca_functobj_firepot_a01_on.kf")));
        var body = builder.Build(md, "Firepot");
        AddChild(body);
        var model = body.GetNode("Model");
        var player = model.GetNode<AnimationPlayer>("AnimationPlayer");
        var anim = ModelBuilder.BuildAnimation(kf, md);
        anim.LoopMode = Animation.LoopModeEnum.Linear;
        player.GetAnimationLibrary("").AddAnimation("on", anim);
        var fire = md.Meshes.First(m => m.Name == "iobj_fire:0");
        var mi = model.GetNode<MeshInstance3D>(ModelBuilder.MeshNodePath(md, fire));
        var twin = model.GetNodeOrNull<MeshInstance3D>(ModelBuilder.MeshNodePath(md, fire) + ModelBuilder.GlowSuffix);
        player.Play("on");
        player.Seek(0, true);
        var index = kf.TextureFlip[("iobj_fire:0", 0)];
        int right = 0, steps = 0;
        // halfway between the step keys (1/21 s apart): 0..9
        for (int k = 0; k < 10; k++)
        {
            double t = (k + 0.5) / 21.0;
            player.Seek(t, true);
            steps++;
            float b = mi.GetInstanceShaderParameter("seq_flip_base").AsSingle(), g = mi.GetInstanceShaderParameter("seq_flip_glow").AsSingle();
            float tb = twin?.GetInstanceShaderParameter("seq_flip_base").AsSingle() ?? k;
            int want = ModelBuilder.FlipIndex(index(t), 10);
            if (want == k && b == k && g == k && tb == k) right++;
            else fails.Add($"firepot at {t:0.###} s: base {b}, glow {g}, twin base {tb}, want {k} (evaluator {want})");
        }
        // advancing the playing sequence a frame at a time: nothing on the managed heap (the tracks are applied in the engine)
        player.Seek(0, true);
        long bytes = CheckAlloc.Least(() => { for (int i = 0; i < 600; i++) player.Advance(1.0 / 60.0); });
        GD.Print($"seq flip check: firepot on: {right} of {steps} steps drawn at the evaluator's index on the mesh and its glow twin; advancing 600 frames allocated {bytes} B");
        if (bytes != 0) fails.Add($"advancing the firepot sequence allocated {bytes} B over 600 frames");
        body.Free();
    }

    /// <summary>
    /// Multi-sequence kf regression through FieldNpcs: fa_functobj_candle_a01's Idle_A sits at Seq[1] of idle_a.kf
    /// behind fa_functobj_candle_A01_Off (0.033 s, frame 0). Playing Idle_A via FieldNpcs must run 0.733 s and step
    /// seq_flip_base and seq_flip_glow across 0..10 on Plane and its glow twin.
    /// </summary>
    void PlayCandle()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        var builder = new ModelBuilder(spec, packs) { TextureArchives = new[] { ModelBuilder.TextureArchive, MapArchive } };
        var holder = new Node3D { Name = "CandleHolder" };
        AddChild(holder);
        var fn = new World.FieldNpcs(packs, null, builder);
        var actor = fn.PlaceSpawned(holder, new FieldEntity { Raw = new XEntity { Name = "Candle" } }, "fa_functobj_candle_a01");
        if (actor == null) { fails.Add("candle: PlaceSpawned returned null"); holder.Free(); return; }
        if (!actor.PlayAnimation("Idle_A", true)) { fails.Add("candle: PlayAnimation(Idle_A) returned false"); holder.Free(); return; }
        if (actor.SequenceLength <= 0.7) fails.Add($"candle Idle_A duration {actor.SequenceLength:0.###} s, want > 0.7 s (loaded Seq[0] *_Off?)");
        var md = ModelData.Load(NifFile.Load(spec, packs.Read(MapArchive, $"{Candle}/fa_functobj_candle_a01.nif")));
        var plane = md.Meshes.First(m => m.Name == "Plane");
        var model = actor.Root.GetNode("Body/Model");
        var player = model.GetNode<AnimationPlayer>("AnimationPlayer");
        var mi = model.GetNode<MeshInstance3D>(ModelBuilder.MeshNodePath(md, plane));
        var twin = model.GetNodeOrNull<MeshInstance3D>(ModelBuilder.MeshNodePath(md, plane) + ModelBuilder.GlowSuffix);
        int right = 0, steps = 0;
        for (int k = 0; k <= 10; k++)
        {
            double t = k / 15.0 + 0.01;
            player.Seek(t, true);
            steps++;
            float b = mi.GetInstanceShaderParameter("seq_flip_base").AsSingle(), g = mi.GetInstanceShaderParameter("seq_flip_glow").AsSingle();
            float tb = twin?.GetInstanceShaderParameter("seq_flip_base").AsSingle() ?? k;
            if (b == k && g == k && tb == k) right++;
            else fails.Add($"candle Idle_A at {t:0.###} s: base {b}, glow {g}, twin base {tb}, want {k}");
        }
        GD.Print($"seq flip check: candle Idle_A ({actor.SequenceLength:0.###} s): {right} of {steps} steps drawn on Plane and its glow twin");
        holder.Free();
    }
}
