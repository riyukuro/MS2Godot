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
/// Headless check (res://tests/anim_keys.tscn) of the keys ModelBuilder.BuildAnimation gives a sequence's bone tracks, on every
/// sequence of the first 12 hostile mob models (npc 21000000 to 21099999, one per kfm).
/// <list type="bullet">
/// <item>A channel whose every frame is the same value holds one key; a track of more keys has two that differ.</item>
/// <item>Each bone track, sampled at each frame of the clip, is the kf channel's value at that time (rotation up to sign): the
/// keys still say what the kf says.</item>
/// <item>Two copies of each model, one playing the built sequences and one the same sequences with every one-key track
/// written out as a key per frame (the old build), run the same sequences in the same order with the mobs' 0.12 s cross-fade,
/// both advanced by hand in the same steps (mid-fade included): every bone's pose is the same on both at every step.</item>
/// </list>
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when all hold, else 1.
/// </summary>
public partial class AnimKeysCheck : Node3D
{
    const string Archive = "Resource/Model/Npc";
    const int Kinds = 12;
    const float Tol = 1e-4f;
    readonly List<string> fails = new();
    int seqs, tracks, oneKey, steps;

    static bool Near(Vector3 a, Vector3 b) => (a - b).Length() <= Tol * Math.Max(1f, b.Length());
    static bool Near(Quaternion a, Quaternion b) => Math.Abs(a.Dot(b)) >= 1f - Tol;
    static Quaternion Q(Quat q) => new Quaternion((float)q.X, (float)q.Y, (float)q.Z, (float)q.W).Normalized();

    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var table = new Ms2.Formats.World.NpcTable(packs);
        var kfms = new Dictionary<string, string>();
        foreach (var e in packs.List(Archive))
            if (e.EndsWith(".kfm", StringComparison.OrdinalIgnoreCase)) kfms[Path.GetFileNameWithoutExtension(e).ToLowerInvariant()] = e;
        var rows = table.Rows.Where(r => r.Id >= 21000000 && r.Id < 21100000 && r.Friendly == 0 && !string.IsNullOrEmpty(r.Kfm)
                                        && kfms.ContainsKey(r.Kfm.ToLowerInvariant()))
            .GroupBy(r => r.Kfm.ToLowerInvariant()).Select(g => g.First()).OrderBy(r => r.Id).Take(Kinds).ToList();
        if (rows.Count < Kinds) fails.Add($"only {rows.Count} mob models found");
        foreach (var row in rows)
        {
            string kfmEntry = kfms[row.Kfm.ToLowerInvariant()];
            string folder = kfmEntry[..kfmEntry.LastIndexOf('/')];
            var kfm = KfmFile.Load(packs.Read(Archive, kfmEntry));
            string nif = $"{folder}/{kfm.Nif.Replace('\\', '/').TrimStart('.', '/').ToLowerInvariant()}";
            if (!packs.Exists(Archive, nif)) { fails.Add($"{row.Id}: no {nif}"); continue; }
            var md = builder.LoadModel(Archive, nif);
            var built = builder.Build(md, $"built{row.Id}");
            var full = builder.Build(md, $"full{row.Id}");
            AddChild(built); AddChild(full);
            var pb = built.GetNode<AnimationPlayer>("Model/AnimationPlayer");
            var pf = full.GetNode<AnimationPlayer>("Model/AnimationPlayer");
            var names = new List<string>();
            foreach (var seq in kfm.Sequences)
            {
                string entry = $"{folder}/{Path.GetFileName(seq.KfPath.Replace('\\', '/')).ToLowerInvariant()}";
                if (!packs.Exists(Archive, entry)) continue;
                var kf = KfAnimation.Load(NifFile.Load(builder.Spec, packs.Read(Archive, entry)), seq.Name);
                if (kf == null) continue;
                var a = ModelBuilder.BuildAnimation(kf, md);
                CheckKeys($"{row.Id} {seq.Name}", kf, md, a);
                string name = $"s{seq.Id}";
                pb.GetAnimationLibrary("").AddAnimation(name, a);
                pf.GetAnimationLibrary("").AddAnimation(name, KeyPerFrame(a, kf.Duration));
                names.Add(name);
                seqs++;
            }
            if (names.Count > 0) ComparePlay($"{row.Id}", pf, pb, full.GetNode<Skeleton3D>("Model/" + ModelBuilder.SkeletonName),
                built.GetNode<Skeleton3D>("Model/" + ModelBuilder.SkeletonName), names);
        }
        if (oneKey == 0) fails.Add("no one-key track: nothing tested");
        GD.Print($"anim keys: {rows.Count} models, {seqs} sequences, {tracks} bone tracks, {oneKey} one-key, {steps} pose steps");
        foreach (var f in fails.Take(40)) GD.PrintErr("anim keys FAIL: " + f);
        GD.Print(fails.Count == 0 ? "anim keys: PASS" : $"anim keys: {fails.Count} FAIL");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    /// <summary>Key counts, and each bone track sampled at each frame against the kf channel at that time.</summary>
    void CheckKeys(string what, KfAnimation kf, ModelData md, Animation a)
    {
        int nfr = Math.Max(2, (int)Math.Round(kf.Duration * 30.0) + 1);
        for (int tr = 0; tr < a.GetTrackCount(); tr++)
        {
            var type = a.TrackGetType(tr);
            if (type == Animation.TrackType.Value) continue;
            tracks++;
            string node = a.TrackGetPath(tr).GetConcatenatedSubNames();
            var ch = kf.Channels[node];
            int keys = a.TrackGetKeyCount(tr);
            if (keys == 1) oneKey++;
            else
            {
                bool differ = false;
                var v0 = a.TrackGetKeyValue(tr, 0);
                for (int k = 1; k < keys && !differ; k++) differ = !a.TrackGetKeyValue(tr, k).Equals(v0);
                if (!differ) { fails.Add($"{what}: {node} {type} holds {keys} copies of one value"); continue; }
            }
            // a channel with a non-finite frame takes the rest there (KfNanCheck's subject)
            if (!Finite(ch, kf.Duration)) continue;
            for (int f = 0; f < nfr; f++)
            {
                double t = kf.Duration * f / (nfr - 1);
                bool ok = type switch
                {
                    Animation.TrackType.Position3D => Near(a.PositionTrackInterpolate(tr, t), new Vector3((float)ch.T(t).X, (float)ch.T(t).Y, (float)ch.T(t).Z)),
                    Animation.TrackType.Rotation3D => Near(a.RotationTrackInterpolate(tr, t), Q(ch.R(t))),
                    Animation.TrackType.Scale3D => ch.S == null || Near(a.ScaleTrackInterpolate(tr, t), Vector3.One * (float)ch.S(t)),
                    _ => true,
                };
                if (!ok) { fails.Add($"{what}: {node} {type} at {t:F3} s is not the kf's value"); break; }
            }
        }
    }

    /// <summary>A copy of the clip with each one-key bone track written out as the same key at every frame time, the build
    /// before tracks were cut to one key.</summary>
    static Animation KeyPerFrame(Animation a, double duration)
    {
        var c = (Animation)a.Duplicate(true);
        int nfr = Math.Max(2, (int)Math.Round(duration * 30.0) + 1);
        for (int tr = 0; tr < c.GetTrackCount(); tr++)
        {
            var type = c.TrackGetType(tr);
            if (type == Animation.TrackType.Value || c.TrackGetKeyCount(tr) != 1) continue;
            var v = c.TrackGetKeyValue(tr, 0);
            for (int f = 1; f < nfr; f++)
            {
                double t = duration * f / (nfr - 1);
                if (type == Animation.TrackType.Position3D) c.PositionTrackInsertKey(tr, t, (Vector3)v);
                else if (type == Animation.TrackType.Rotation3D) c.RotationTrackInsertKey(tr, t, (Quaternion)v);
                else c.ScaleTrackInsertKey(tr, t, (Vector3)v);
            }
        }
        return c;
    }

    static bool Finite(KfChannel ch, double duration)
    {
        int nfr = Math.Max(2, (int)Math.Round(duration * 30.0) + 1);
        for (int f = 0; f < nfr; f++)
        {
            double t = duration * f / (nfr - 1);
            if (ch.S != null && !double.IsFinite(ch.S(t))) return false;
            if (ch.T != null && !double.IsFinite(ch.T(t).X + ch.T(t).Y + ch.T(t).Z)) return false;
            if (ch.R != null && !double.IsFinite(ch.R(t).X + ch.R(t).Y + ch.R(t).Z + ch.R(t).W)) return false;
        }
        return true;
    }

    /// <summary>Both players run every sequence in turn, each started 0.4 s after the last with a 0.12 s cross-fade, advanced by
    /// hand in 0.03 s steps; every bone's pose is compared after each step.</summary>
    void ComparePlay(string what, AnimationPlayer pf, AnimationPlayer pd, Skeleton3D sf, Skeleton3D sd, List<string> names)
    {
        pf.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        pd.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        foreach (var name in names.Concat(names.AsEnumerable().Reverse()))
        {
            pf.Play(name, 0.12); pd.Play(name, 0.12);
            for (int s = 0; s < 14; s++)
            {
                pf.Advance(0.03); pd.Advance(0.03);
                steps++;
                for (int bn = 0; bn < sf.GetBoneCount(); bn++)
                    if (!Near(sf.GetBonePosePosition(bn), sd.GetBonePosePosition(bn)) || !Near(sf.GetBonePoseRotation(bn), sd.GetBonePoseRotation(bn))
                        || !Near(sf.GetBonePoseScale(bn), sd.GetBonePoseScale(bn)))
                    {
                        fails.Add($"{what} {name} step {s}: bone {sf.GetBoneName(bn)} pose {sd.GetBonePose(bn)} not {sf.GetBonePose(bn)}");
                        goto next;
                    }
            }
            next:;
        }
    }
}
