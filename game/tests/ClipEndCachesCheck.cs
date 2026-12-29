using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2Godot.Movement;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/clip_end_caches.tscn, game data) that a clip that ends leaves the body's track caches: two
/// bodies with the same clips play one that does not loop to its end and then a loop from its first frame, as the own and the
/// other players go from a bore to their stand. The body as <see cref="ModelBuilder"/> makes it must not clear its caches; the
/// other one takes the engine's default and must clear them, so the check sees the thing it is about. Both must have the same
/// bones after every step: during the clip, at its end, and through the loop. Prints what the loop's first step took in both.
/// What a kept cache could get wrong is a node that is freed or replaced (a gear, hair or face change): the engine keeps no
/// pointer to it, so a mesh freed under a clip that drives it, and the clips after, must run on; a clip added later must drive
/// the mesh that took its place; and no clip of either body may drive a mesh at all, only bones, which no change of gear replaces.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class ClipEndCachesCheck : Node3D
{
    const int Rounds = 6, Steps = 12;

    public override void _Ready()
    {
        var fails = new List<string>();
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var kept = Body(packs, builder, out var anims);
        var plain = Body(packs, builder, out var anims2);
        plain.ClearCacheOnStop = true;   // the engine's default
        string loop = anims.Kf.Where(kv => kv.Value.Cycle == 0).Select(kv => kv.Key).OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault();
        var once = anims.Kf.Where(kv => kv.Value.Cycle != 0).Select(kv => kv.Key).OrderBy(k => k, StringComparer.Ordinal).Take(Rounds).ToList();
        if (loop == null || once.Count < Rounds) { GD.PrintErr($"clip end caches: the body has a loop {loop} and {once.Count} clips that end"); GetTree().Quit(1); return; }
        foreach (var k in once.Append(loop)) { anims.Sequence(k); anims2.Sequence(k); }
        foreach (var a in new[] { kept, plain }) { a.Play(loop); a.Advance(0.01); }
        int keptClears = 0, plainClears = 0, compared = 0;
        kept.CachesCleared += () => keptClears++;
        plain.CachesCleared += () => plainClears++;
        var keptTimes = new List<double>();
        var plainTimes = new List<double>();
        foreach (var k in once)
        {
            double step = kept.GetAnimation(k).Length / Steps;
            foreach (var a in new[] { kept, plain }) { a.Play(k); a.Seek(0, true); }
            for (int i = 0; i < Steps + 2; i++)
            {
                kept.Advance(step); plain.Advance(step);
                Same(kept, plain, $"{k} step {i}", fails); compared++;
            }
            if (kept.IsPlaying() || plain.IsPlaying()) fails.Add($"{k} did not end");
            keptTimes.Add(First(kept, loop));
            plainTimes.Add(First(plain, loop));
            for (int i = 0; i < 4; i++)
            {
                Same(kept, plain, $"{loop} after {k}, step {i}", fails); compared++;
                kept.Advance(0.05); plain.Advance(0.05);
            }
        }
        GD.Print($"clip end caches: {once.Count} clips ended; caches cleared {keptClears} times, by the engine's default {plainClears}; "
            + $"the loop's first step {Median(keptTimes):0} us, by the default {Median(plainTimes):0} us; {compared} poses compared");
        if (keptClears != 0) fails.Add($"the caches were cleared {keptClears} times, want 0");
        if (plainClears < once.Count) fails.Add($"the engine's default cleared them {plainClears} times, want {once.Count}: the check shows nothing");
        FreedMesh(kept, loop, fails);
        OnlyBones(packs, builder, "male", "m_body.nif", fails);
        OnlyBones(packs, builder, "female", "f_body.nif", fails);
        foreach (var f in fails.Take(12)) GD.PrintErr("clip end caches: " + f);
        GD.Print(fails.Count == 0 ? "clip end caches: OK" : "clip end caches: FAIL");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    AnimationPlayer Body(PackSet packs, ModelBuilder builder, out ActionAnims anims)
    {
        var (visual, player, body, bodyDir) = Look.PlayerLook.Build(builder, packs);
        AddChild(visual);
        anims = ActionAnims.Load(packs, builder, body, player, bodyDir);
        player.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        return player;
    }

    /// <summary>A mesh that a clip drives goes while the clip runs, and another takes its name.</summary>
    static void FreedMesh(AnimationPlayer a, string loop, List<string> fails)
    {
        var model = a.GetNode(a.RootNode);
        var old = new MeshInstance3D { Name = "Swapped" };
        model.AddChild(old);
        var lib = a.GetAnimationLibrary("");
        Animation Fade(float to)
        {
            var clip = new Animation { Length = 0.5f };
            int t = clip.AddTrack(Animation.TrackType.Value);
            clip.TrackSetPath(t, "Swapped:transparency");
            clip.TrackInsertKey(t, 0, 0f); clip.TrackInsertKey(t, 0.5, to);
            return clip;
        }
        lib.AddAnimation("fade_a", Fade(0.5f));
        a.Play("fade_a", 0); a.Advance(0.25);
        if (Math.Abs(old.Transparency - 0.25f) > 0.05f) fails.Add($"the clip does not drive the mesh ({old.Transparency})");
        old.Free();
        for (int i = 0; i < 4; i++) a.Advance(0.1);      // through its end
        a.Play(loop, 0); a.Advance(0.1);
        a.Play("fade_a", 0); for (int i = 0; i < 7; i++) a.Advance(0.1);
        var fresh = new MeshInstance3D { Name = "Swapped" };
        model.AddChild(fresh);
        a.Play("fade_a", 0); a.Advance(0.25);
        bool same = Math.Abs(fresh.Transparency - 0.25f) < 0.05f;
        lib.AddAnimation("fade_b", Fade(0.8f));
        a.Play("fade_b", 0); for (int i = 0; i < 7; i++) a.Advance(0.1);
        if (Math.Abs(fresh.Transparency - 0.8f) > 0.05f) fails.Add($"a clip added later does not drive the new mesh ({fresh.Transparency})");
        GD.Print($"clip end caches: a mesh freed under its clip: no fault; the clips there before {(same ? "drive" : "do not drive")} the one in its place, a later clip does");
        a.Play(loop, 0); a.Advance(0.1);
        fresh.Free();
    }

    /// <summary>No sequence of the body has a track of its own on a mesh: all it drives are bones.</summary>
    static void OnlyBones(PackSet packs, ModelBuilder builder, string dir, string nif, List<string> fails)
    {
        var md = builder.LoadModel($"{dir}/{nif}");
        int clips = 0, others = 0;
        foreach (var e in packs.List(ModelBuilder.ModelArchive))
        {
            if (!e.StartsWith(dir + "/", StringComparison.Ordinal) || !e.EndsWith(".kf", StringComparison.Ordinal)) continue;
            using var clip = ModelBuilder.BuildAnimation(builder.LoadKf(e), md, bones: false);
            clips++;
            if (clip.GetTrackCount() > 0 && others++ == 0) fails.Add($"{e} drives {clip.TrackGetPath(0)}, which a change of gear may replace");
        }
        if (clips < 50) fails.Add($"{dir}: only {clips} sequences");
        GD.Print($"clip end caches: {dir}: {clips} sequences, {others} of them drive a mesh");
    }

    static double First(AnimationPlayer a, string loop)
    {
        long t = Stopwatch.GetTimestamp();
        a.Play(loop, 0);
        a.Seek(0, true);
        return Stopwatch.GetElapsedTime(t).TotalMicroseconds;
    }

    static double Median(List<double> v) { v.Sort(); return v[v.Count / 2]; }

    static void Same(AnimationPlayer a, AnimationPlayer b, string when, List<string> fails)
    {
        var x = Bones(a);
        var y = Bones(b);
        if (x.GetBoneCount() != y.GetBoneCount()) { fails.Add($"{when}: {x.GetBoneCount()} and {y.GetBoneCount()} bones"); return; }
        for (int i = 0; i < x.GetBoneCount(); i++)
            if (!x.GetBonePose(i).IsEqualApprox(y.GetBonePose(i))) { fails.Add($"{when}: bone {x.GetBoneName(i)} differs"); return; }
    }

    static Skeleton3D Bones(AnimationPlayer a) => a.GetParent().FindChildren("*", nameof(Skeleton3D), true, false).OfType<Skeleton3D>().First();
}
