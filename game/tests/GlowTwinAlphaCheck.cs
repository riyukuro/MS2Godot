using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/glow_twin_alpha.tscn): the glow pass twin of a mesh follows the alpha a kf sequence drives.
/// The client's glow pass reads the mesh's own NiMaterialProperty (MS2GlowMaterial -> HandleMS2FinalPixelOutputs), so
/// NiAlphaController::Update's SetAlpha that hides a mesh hides its glow. Here the mesh and its twin are two instances,
/// so BuildAnimation puts the seq_alpha value track on both.
/// Over every kfm of the Effect, Map and Npc model archives: for each sequence/mesh alpha, a mesh the glow pass takes
/// (ModelBuilder.HasGlowTwin) has a twin node in the built model whose material declares seq_alpha, and the animation holds
/// a track on it with the keys of the mesh's own; a mesh without a twin has no such track.
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when it holds, else 1.
/// </summary>
public partial class GlowTwinAlphaCheck : Node
{
    static readonly string[] Archives = { "Resource/Model/Effect", "Resource/Model/Map", "Resource/Model/Npc" };

    readonly List<string> fails = new();

    public override void _Ready()
    {
        try { Sweep(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        GD.Print($"glow twin alpha check: {(fails.Count == 0 ? "OK" : "FAIL\n  " + string.Join("\n  ", fails.Take(60)))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    /// <summary>The seq_alpha track of the animation at node path <paramref name="node"/>, or -1.</summary>
    static int TrackOf(Animation anim, string node)
    {
        var want = new NodePath($"{node}:{ModelBuilder.SeqAlphaProperty}");
        for (int t = 0; t < anim.GetTrackCount(); t++)
            if (anim.TrackGetType(t) == Animation.TrackType.Value && anim.TrackGetPath(t) == want) return t;
        return -1;
    }

    static bool SameKeys(Animation anim, int a, int b)
    {
        int n = anim.TrackGetKeyCount(a);
        if (n != anim.TrackGetKeyCount(b)) return false;
        for (int i = 0; i < n; i++)
            if (anim.TrackGetKeyTime(a, i) != anim.TrackGetKeyTime(b, i) || (float)anim.TrackGetKeyValue(a, i) != (float)anim.TrackGetKeyValue(b, i)) return false;
        return true;
    }

    void Sweep()
    {
        GlowPass.Wanted = true;
        var packs = PackSet.Shared(Settings.DataDir);
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        var builder = new ModelBuilder(spec, packs);
        int models = 0, pairs = 0, glowPairs = 0, hides = 0, plain = 0, noMap = 0, opaque = 0, bad = 0;
        foreach (var archive in Archives)
            foreach (var kfmEntry in packs.List(archive).Where(e => e.EndsWith(".kfm", StringComparison.Ordinal)).OrderBy(e => e, StringComparer.Ordinal))
            {
                string folder = kfmEntry[..kfmEntry.LastIndexOf('/')];
                KfmFile kfm;
                try { kfm = KfmFile.Load(packs.Read(archive, kfmEntry)); } catch (Exception) { continue; }
                string nifEntry = $"{folder}/{Path.GetFileName(kfm.Nif.Replace('\\', '/')).ToLowerInvariant()}";
                if (!packs.Exists(archive, nifEntry)) continue;
                var kfs = new List<(string entry, KfAnimation kf)>();
                foreach (var (k, seqName) in kfm.Sequences.Select(s => ($"{folder}/{Path.GetFileName(s.KfPath.Replace('\\', '/')).ToLowerInvariant()}", s.Name)).Distinct())
                {
                    if (!packs.Exists(archive, k)) continue;
                    var kf = KfAnimation.Load(NifFile.Load(spec, packs.Read(archive, k)), seqName);
                    if (kf.MaterialAlpha.Count > 0) kfs.Add((k, kf));
                }
                if (kfs.Count == 0) continue;
                var md = ModelData.Load(NifFile.Load(spec, packs.Read(archive, nifEntry)));
                builder.TextureArchives = new[] { ModelBuilder.TextureArchive, archive };   // as the field's loaders: the model's own archive too
                var body = builder.Build(md, "M");
                AddChild(body);
                var model = body.GetNode("Model");
                models++;
                foreach (var (entry, kf) in kfs)
                {
                    var anim = ModelBuilder.BuildAnimation(kf, md);
                    foreach (var (node, alpha) in kf.MaterialAlpha)
                        foreach (var m in md.Meshes.Where(m => m.Name == node).GroupBy(m => ModelBuilder.MeshNodePath(md, m)).Select(g => g.First()))
                        {
                            pairs++;
                            string path = ModelBuilder.MeshNodePath(md, m), twinPath = path + ModelBuilder.GlowSuffix, tag = $"{archive}/{entry} {m.Name}";
                            int mine = TrackOf(anim, path), twin = TrackOf(anim, twinPath);
                            if (mine < 0) { fails.Add($"{tag}: no seq_alpha track on the mesh"); bad++; continue; }
                            // the track lands only on a material that declares seq_alpha: the character shader's INSTANCE_PARAMS form
                            if (model.GetNodeOrNull<MeshInstance3D>(path)?.Mesh?.SurfaceGetMaterial(0) is ShaderMaterial dm && ModelBuilder.IsCharacterShader(dm.Shader)
                                && !ModelBuilder.HasInstanceParams(dm.Shader)) { fails.Add($"{tag}: the mesh's material has no seq_alpha"); bad++; }
                            // SetNodeAlpha leaves a material with an NiAlphaController alone, one a sequence drives included
                            if (model.GetNodeOrNull<MeshInstance3D>(path) is { } drawn && drawn.HasMeta(NodeFade.Meta)) { fails.Add($"{tag}: the node fade takes a mesh whose alpha a sequence drives"); bad++; }
                            if (m.Blend == BlendForm.Opaque) opaque++;
                            var node3d = model.GetNodeOrNull<MeshInstance3D>(twinPath);
                            if (!ModelBuilder.HasGlowTwin(m))
                            {
                                plain++;
                                if (twin >= 0) { fails.Add($"{tag}: a twin track on a mesh with no glow twin"); bad++; }
                                continue;
                            }
                            glowPairs++;
                            double lo = double.MaxValue;
                            for (int i = 0; i <= 16; i++) lo = Math.Min(lo, alpha(kf.Duration * i / 16));
                            if (lo < m.MaterialAlpha - 0.002) hides++;
                            if (node3d == null && builder.Texture(m.Textures["glow"]) == null) { noMap++; continue; }   // a glow map the data lacks: no twin
                            if (node3d == null) { fails.Add($"{tag}: the built model has no twin at {twinPath}"); bad++; }
                            else if (!ModelBuilder.HasInstanceParams((node3d.MaterialOverride as ShaderMaterial)?.Shader)) { fails.Add($"{tag}: the twin's material has no seq_alpha"); bad++; }
                            else if (twin < 0) { fails.Add($"{tag}: the twin has no seq_alpha track (stored {m.MaterialAlpha:0.##}, sequence min {lo:0.##})"); bad++; }
                            else if (!SameKeys(anim, mine, twin)) { fails.Add($"{tag}: the twin's keys differ from the mesh's"); bad++; }
                        }
                }
                body.Free();
            }
        GD.Print($"glow twin alpha check: {Settings.DataDir}: {models} models, {pairs} sequence/mesh alphas: {glowPairs} with a glow twin ({hides} of them take the alpha below the stored one), {plain} without, {noMap} more whose glow map is not in the data; {opaque} opaque meshes among them; {bad} wrong");
        if (glowPairs == 0) fails.Add("no sequence/mesh alpha with a glow twin");
    }
}
