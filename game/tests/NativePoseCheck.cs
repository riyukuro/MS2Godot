using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;

namespace Ms2Godot.Tests;

/// <summary>
/// The engine's poses against the skeleton route's for the npc models (res://tests/native_pose_check.tscn; headless does, no
/// frame is drawn). For every MS2_NPOSE_STEP-th kfm (default 1, all) and each of its sequences: each palette entry the engine
/// gives at up to seven times of the clip against the bones composed here from <see cref="ModelBuilder.SampleChannel"/>'s
/// values, the clip's missing parts filled as <see cref="AnimBake"/> fills them. An error is how far it puts the entry's own
/// vertex box's corners from where they belong, taken against the model's size. A model's own controllers, which play beside its
/// sequences, are held against the same reader bone by bone. Then the fades and loop modes on one model.
/// Quits with 0 when nothing is past the tolerance and the engine refused no clip the C# reader reads.
/// </summary>
public partial class NativePoseCheck : Node
{
    const string Archive = "Resource/Model/Npc";
    readonly ConcurrentBag<string> fails = new();
    long models, clips, poses, refused, skeletonParts, bytes, buildTicks, addTicks;
    readonly ConcurrentDictionary<string, int> reasons = new();
    readonly object gate = new();
    double worst, worstShare; string worstAt = "", worstShareAt = "";
    double worstBone; string worstBoneAt = "";
    int ownModels, ownBones; double worstOwn; string worstOwnAt = "";

    public override void _Ready()
    {
        try { Run(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        foreach (var f in fails.OrderBy(x => x).Take(40)) GD.PrintErr("FAIL " + f);
        GD.Print(fails.IsEmpty ? "native poses: ALL OK" : $"native poses: {fails.Count} failed");
        GetTree().Quit(fails.IsEmpty ? 0 : 1);
    }

    static string Env(string name, string or) => System.Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : or;

    void Run()
    {
        Settings.NativeNpcPoses = true;
        if (!NativePoses.On) { fails.Add("this engine has no pose module"); return; }
        var packs = PackSet.Shared(Settings.DataDir);
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        int step = int.Parse(Env("MS2_NPOSE_STEP", "1"), CultureInfo.InvariantCulture);
        var kfms = packs.List(Archive).Where(e => e.EndsWith(".kfm", StringComparison.OrdinalIgnoreCase)).Where((_, i) => i % step == 0).ToArray();
        var sw = Stopwatch.StartNew();
        Parallel.ForEach(kfms, new ParallelOptions { MaxDegreeOfParallelism = int.Parse(Env("MS2_NPOSE_THREADS", "8"), CultureInfo.InvariantCulture) }, e =>
        {
            try { Model(packs, spec, e); }
            catch (Exception x) { fails.Add($"{e}: {x}"); }
        });
        GD.Print(string.Create(CultureInfo.InvariantCulture, $"native poses: {models} models of {kfms.Length} kfm, {clips} clips, {poses} poses in {sw.Elapsed.TotalSeconds:F0} s; {refused} models refused, {skeletonParts} with a part on the skeleton"));
        foreach (var r in reasons) GD.Print($"native poses: refused {r.Value} x {r.Key}");
        GD.Print(string.Create(CultureInfo.InvariantCulture, $"native poses: largest error {worst:G4} units at {worstAt}"));
        GD.Print(string.Create(CultureInfo.InvariantCulture, $"native poses: largest share of the model's size {worstShare:G4} at {worstShareAt}"));
        GD.Print(string.Create(CultureInfo.InvariantCulture, $"native poses: of it by the bones themselves {worstBone:G4} units at {worstBoneAt}"));
        GD.Print(string.Create(CultureInfo.InvariantCulture, $"native poses: a model made in {Ms(buildTicks) / Math.Max(1, models):F3} ms, a clip added in {Ms(addTicks) / Math.Max(1, clips):F3} ms (its bound too), {bytes / 1048576.0:F0} MB of clips"));
        GD.Print(string.Create(CultureInfo.InvariantCulture, $"native poses: {ownModels} models play {ownBones} controllers of their own, largest error {worstOwn:G4} at {worstOwnAt}"));
        if (ownModels == 0) fails.Add("no model plays its own controllers, the check shows nothing of them");
        Fades(packs, spec);
        Stays(packs, spec, "23000088_b_pinkbean", "Attack_02_C", "Attack_03_D", "Yoyo_Move_Point06");
        Stays(packs, spec, "23000041_b_bullarmorred", "Attack_03_A", "Jump_A", "Weapon_01");
    }

    static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

    static List<(int Seq, string Name, byte[] Raw, KfAnimation Kf)> Read(PackSet packs, NifSpec spec, string kfmEntry, KfmFile kfm, ModelData md)
    {
        string folder = kfmEntry[..kfmEntry.LastIndexOf('/')];
        var l = new List<(int, string, byte[], KfAnimation)>();
        foreach (var seq in kfm.Sequences)
        {
            string entry = KfmFile.ResolveIn(folder, seq.KfPath);
            if (!packs.Exists(Archive, entry) || l.Any(c => c.Item1 == seq.Id)) continue;
            var raw = packs.Read(Archive, entry);
            try { l.Add((seq.Id, seq.Name, raw, KfAnimation.Read(spec, raw, seq.Name).On(md, kfm.Root))); }
            catch (Exception x) when (x is IOException or InvalidDataException or ArgumentException or IndexOutOfRangeException or NotSupportedException) { }
        }
        return l;
    }

    void Model(PackSet packs, NifSpec spec, string e)
    {
        var kfm = KfmFile.Load(packs, Archive, e);
        string nif = KfmFile.Resolve(e, kfm.Nif);
        if (!packs.Exists(Archive, nif)) return;
        var md = ModelData.Load(NifFile.Load(spec, packs.Read(Archive, nif)));
        long t0 = Stopwatch.GetTimestamp();
        var b = AnimBake.MakeLive(md, kfm.Root);
        Interlocked.Add(ref buildTicks, Stopwatch.GetTimestamp() - t0);
        Interlocked.Increment(ref models);
        if (b.Refused != null) { Interlocked.Increment(ref refused); reasons.AddOrUpdate(b.Refused.Split(':')[0], 1, (_, n) => n + 1); return; }
        if (b.PosesSkeleton) Interlocked.Increment(ref skeletonParts);
        var list = Read(packs, spec, e, kfm, md);
        t0 = Stopwatch.GetTimestamp();
        foreach (var (seq, name, raw, _) in list) b.AddClip(seq, raw, name);
        Interlocked.Add(ref addTicks, Stopwatch.GetTimestamp() - t0);
        int idle = kfm.ByName("Idle_A")?.Id ?? -1;
        Interlocked.Add(ref bytes, b.LiveBytes);
        foreach (var c in list) if (!b.TryClip(c.Seq, out _)) fails.Add($"{e} {c.Name}: the engine does not read it");
        Compare(b, md, list, idle, e);
        if (md.Controlled.Count > 0 && FreeControllers.Of(packs, spec, Archive, e[..e.LastIndexOf('/')], nif, kfm, md) is { } own) Own(b, md, own, e);
        GC.KeepAlive(b);
    }

    /// <summary>The nif's own controllers beside no sequence: every bone in its parent against the reader's value, or the model's own place.</summary>
    unsafe void Own(AnimBake b, ModelData md, KfAnimation own, string at)
    {
        b.SetFree(own);
        const int nfr = 8;
        var bad = new bool[nfr];
        var pose = new NativePoses.Pose[md.Bones.Count];
        var tracks = new Dictionary<int, ModelBuilder.ChannelKeys>();
        foreach (var (node, ch) in own.Channels) if (md.BoneIndex(node) is >= 0 and var bone) tracks[bone] = ModelBuilder.SampleChannel(own, md, ch, bone, nfr, bad);
        var s = new NativePoses.State { Model = b.Live.Own.Pointer, Active = 1 };
        double most = 0; string where = "";
        for (int f = 0; f < nfr - 1; f++)   // the last frame is the first of a loop
        {
            double time = own.Duration * f / (nfr - 1);
            NativePoses.Bones(&s, time, pose);
            foreach (var (bone, t) in tracks)
            {
                int up = md.Bones[bone].Parent;
                var over = up < 0 ? Transform3D.Identity : pose[up].Transform;
                var rest = ModelBuilder.ToGodot(md.Bones[bone].Rest);
                float sc = t.Scale?[f].X ?? (float)md.Bones[bone].Rest.S;
                var q = (t.Rotation?[f] ?? rest.Basis.Orthonormalized().GetRotationQuaternion()).Normalized();
                var want = over * new Transform3D(new Basis(q).Scaled(new Vector3(sc, sc, sc)), t.Position?[f] ?? rest.Origin);
                var got = pose[bone].Transform;
                // a turn as what it does ten units from the bone
                double err = got.Origin.DistanceTo(want.Origin);
                for (int k = 0; k < 3; k++) err = Math.Max(err, 10 * got.Basis[k].DistanceTo(want.Basis[k]));
                if (!(err <= most)) { most = err; where = $"{at} {md.Bones[bone].Name} t {time:F3}"; }
            }
        }
        if (!(most < 0.1)) fails.Add(string.Create(CultureInfo.InvariantCulture, $"own controllers, {where}: {most:G4} off"));
        lock (gate) { ownModels++; ownBones += tracks.Count; if (!(most <= worstOwn)) { worstOwn = most; worstOwnAt = where; } }
    }

    unsafe void Compare(AnimBake b, ModelData md, List<(int Seq, string Name, byte[] Raw, KfAnimation Kf)> list, int idle, string at)
    {
        int nb = md.Bones.Count, ne = b.Entries.Count;
        var fill = new (Vector3 P, Quaternion Q, float S)[nb];
        for (int i = 0; i < nb; i++)
        {
            var rest = md.Bones[i].Rest;
            var x = ModelBuilder.ToGodot(rest.S == 0 ? rest with { S = 1 } : rest);
            fill[i] = (x.Origin, x.Basis.GetRotationQuaternion(), rest.S == 0 ? 0f : x.Basis.Scale.X);
        }
        var have = new bool[nb * 3];
        var bad = new bool[64];
        foreach (var c in list.Where(c => c.Seq == idle))
            foreach (var (node, ch) in c.Kf.Channels)
            {
                int bone = md.BoneIndex(node);
                if (bone < 0) continue;
                var t = ModelBuilder.SampleChannel(c.Kf, md, ch, bone, 2, bad);
                if (t.Position != null && !have[bone * 3]) { have[bone * 3] = true; fill[bone].P = t.Position[0]; }
                if (t.Rotation != null && !have[bone * 3 + 1]) { have[bone * 3 + 1] = true; fill[bone].Q = t.Rotation[0]; }
                if (t.Scale != null && !have[bone * 3 + 2]) { have[bone * 3 + 2] = true; fill[bone].S = t.Scale[0].X; }
            }
        float size = 1f;
        for (int k = 0; k < ne; k++) if (b.EntryUsed[k]) size = Math.Max(size, (b.EntryMax[k] - b.EntryMin[k]).Length());
        var global = new Transform3D[nb];
        var done = new bool[nb];
        var pal = new float[ne * 8];
        var tracks = new ModelBuilder.ChannelKeys[nb];
        double worst0 = 0, bone0 = 0; string at0 = "", boneAt0 = "";
        var bones = new NativePoses.Pose[nb];
        foreach (var c in list)
        {
            if (!b.TryClip(c.Seq, out var clip)) continue;
            Interlocked.Increment(ref clips);
            int nfr = Math.Min(7, ModelBuilder.FrameCount(c.Kf));
            Array.Clear(tracks);
            foreach (var (node, ch) in c.Kf.Channels)
                if (md.BoneIndex(node) is >= 0 and var bone) tracks[bone] = ModelBuilder.SampleChannel(c.Kf, md, ch, bone, nfr, bad);
            var s = new NativePoses.State { Model = b.Live.Own.Pointer, Active = 1 };
            for (int f = 0; f < nfr; f++)
            {
                double time = c.Kf.Duration * f / (nfr - 1);
                s.Cur = new NativePoses.Playing { Clip = clip.Native, Phase = time, Rate = 1, Loop = AnimBake.LoopHold };
                NativePoses.PaletteOf(&s, 0, pal);
                Interlocked.Increment(ref poses);
                Array.Clear(done);
                Transform3D Global(int i)
                {
                    if (done[i]) return global[i];
                    var q = (tracks[i].Rotation?[f] ?? fill[i].Q).Normalized();
                    float sc = tracks[i].Scale?[f].X ?? fill[i].S;
                    var x = new Transform3D(new Basis(q).Scaled(new Vector3(sc, sc, sc)), tracks[i].Position?[f] ?? fill[i].P);
                    done[i] = true;
                    return global[i] = md.Bones[i].Parent is >= 0 and var p ? Global(p) * x : x;
                }
                NativePoses.Bones(&s, 0, bones);
                // the bones alone, each with the whole bind of its parts: what is left of an error is the bones', the rest
                // is a bind the palette cannot hold exactly (turned, moved and scaled evenly is all it has, as the engine's)
                for (int k = 0; k < ne; k++)
                {
                    if (!b.EntryUsed[k]) continue;
                    var bone = bones[b.Entries[k].Bone];
                    var by = new Transform3D(new Basis(bone.Q.Normalized()).Scaled(new Vector3(bone.S, bone.S, bone.S)), bone.T) * b.Entries[k].Bind;
                    var to = Global(b.Entries[k].Bone) * b.Entries[k].Bind;
                    double err = Math.Max((by * b.EntryMin[k]).DistanceTo(to * b.EntryMin[k]), (by * b.EntryMax[k]).DistanceTo(to * b.EntryMax[k]));
                    if (!(err <= bone0)) { bone0 = err; boneAt0 = $"{at} {c.Name} {md.Bones[b.Entries[k].Bone].Name} t {time:F3}"; }
                }
                for (int k = 0; k < ne; k++)
                {
                    if (!b.EntryUsed[k]) continue;
                    var want = Global(b.Entries[k].Bone) * b.Entries[k].Bind;
                    int o = k * 8;
                    float sc = pal[o + 7] * 2 - 1;
                    var have1 = new Transform3D(new Basis(new Quaternion(pal[o] * 2 - 1, pal[o + 1] * 2 - 1, pal[o + 2] * 2 - 1, pal[o + 3] * 2 - 1).Normalized()).Scaled(new Vector3(sc, sc, sc)), new Vector3(pal[o + 4], pal[o + 5], pal[o + 6]));
                    double err = Math.Max((have1 * b.EntryMin[k]).DistanceTo(want * b.EntryMin[k]), (have1 * b.EntryMax[k]).DistanceTo(want * b.EntryMax[k]));
                    if (!(err <= worst0)) { worst0 = err; at0 = $"{at} {c.Name} {md.Bones[b.Entries[k].Bone].Name} t {time:F3} (scale {sc:G4})"; }
                }
            }
        }
        double share = worst0 / size;
        if (!(share < 0.01) && !(worst0 < 0.05)) fails.Add(string.Create(CultureInfo.InvariantCulture, $"{at0}: {worst0:G4} units off, the model's largest part is {size:F0}"));
        lock (gate)
        {
            if (!(worst0 <= worst)) { worst = worst0; worstAt = at0; }
            if (!(bone0 <= worstBone)) { worstBone = bone0; worstBoneAt = boneAt0; }
            if (!(share <= worstShare)) { worstShare = share; worstShareAt = at0; }
        }
    }

    /// <summary>A bone <paramref name="first"/> moves and <paramref name="then"/> has no keys for: through the fade it goes on with
    /// the first sequence, and after it stands where that left it, whatever plays next without it.</summary>
    unsafe void Stays(PackSet packs, NifSpec spec, string model, string first, string then, string node)
    {
        string e = packs.List(Archive).FirstOrDefault(x => x.EndsWith("/" + model + ".kfm", StringComparison.OrdinalIgnoreCase));
        if (e == null) { GD.Print($"SKIPPED {model}: this data has none"); return; }
        var kfm = KfmFile.Load(packs, Archive, e);
        var md = ModelData.Load(NifFile.Load(spec, packs.Read(Archive, KfmFile.Resolve(e, kfm.Nif))));
        var list = Read(packs, spec, e, kfm, md);
        (int Seq, string Name, byte[] Raw, KfAnimation Kf) Of(string name) => list.First(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
        var a = Of(first); var z = Of(then); var idle = Of("Idle_A");
        int bone = md.BoneIndex(node), up = md.Bones[bone].Parent;
        if (a.Kf.Channels[node].T == null || z.Kf.Channels.TryGetValue(node, out var zc) && zc.T != null) { fails.Add($"{model}: {node} is not left out by {then}"); return; }
        var b = AnimBake.MakeLive(md, kfm.Root, meshes: false);
        // the order the files are read in must not show: the sequence after is read first
        foreach (var c in new[] { z, a, idle }) b.AddClip(c.Seq, c.Raw, c.Name);
        var one = new NativePoses.EntryDesc[1];
        AnimBake.EntryOf(bone, Transform3D.Identity, out one[0]);
        BakedPlayer Body() => new(b, Array.Empty<Rid>(), NativePoses.Slot.Of(b.Live, one), Array.Empty<BakedPlayer.Part>());
        var p = Body(); var still = Body();
        Vector3 Local(BakedPlayer of, double now) => up < 0 ? of.BoneGlobal(bone, now).Origin : of.BoneGlobal(up, now).AffineInverse() * of.BoneGlobal(bone, now).Origin;
        Vector3 At(double t) { still.Mirror(a.Seq, t, 0, false, 0, 0, AnimBake.LoopHold); return Local(still, 0); }
        double left = a.Kf.Duration * 0.5;
        p.Mirror(a.Seq, 0, 1, true, 10, 0, AnimBake.LoopHold);
        double now = 10 + left;
        p.Mirror(z.Seq, 0, 1, true, now, 0.2f, AnimBake.LoopHold);
        void Is(string what, double at, Vector3 want)
        {
            var got = Local(p, at);
            if (!(got.DistanceTo(want) < 0.05f)) fails.Add($"{model} {first} -> {then}, {what}: {node} at {got}, not {want}");
        }
        Is("fade start", now, At(left));
        Is("in the fade", now + 0.1, At(left + 0.1));
        Is("after it", now + 0.5, At(left + 0.2));
        var stood = At(left + 0.2);
        p.Mirror(z.Seq, 0, 1, true, now + 1, 0.1f, AnimBake.LoopHold);
        Is("the same again", now + 1.5, stood);
        var next = Body();
        next.Stand(p.Left(now + 2));
        next.Mirror(z.Seq, 0, 1, true, now + 2, 0, AnimBake.LoopHold);
        p.Leave();
        p = next;
        Is("on the body's next place", now + 2.1, stood);
        // 300 changes of clip: what the engine keeps goes again
        for (int k = 0; k < 300; k++) p.Mirror(k % 2 == 0 ? idle.Seq : z.Seq, 0, 1, true, now + 3 + k * 0.05, 0.02f, AnimBake.LoopHold);
        var rest = md.Bones[bone].Rest;
        GD.Print($"native poses: {model} {node} after {first} stays at {stood} (the model has it at {ModelBuilder.ToGodot(rest).Origin})");
        if (stood.DistanceTo(ModelBuilder.ToGodot(rest).Origin) < 1f) fails.Add($"{model}: {node} does not leave its rest, the check shows nothing");
        p.Leave(); still.Leave();
        NativePoses.Clock(AnimClock.Now);
        GC.KeepAlive(b);
    }

    /// <summary>Loop, hold, ping-pong, speed and the fade between two clips, on the Black Bean's idle and first attack.</summary>
    unsafe void Fades(PackSet packs, NifSpec spec)
    {
        string e = packs.List(Archive).First(x => x.EndsWith(".kfm", StringComparison.OrdinalIgnoreCase) && x.Contains("23000089_b_blackbean", StringComparison.OrdinalIgnoreCase));
        var kfm = KfmFile.Load(packs, Archive, e);
        var md = ModelData.Load(NifFile.Load(spec, packs.Read(Archive, KfmFile.Resolve(e, kfm.Nif))));
        var b = AnimBake.MakeLive(md, kfm.Root);
        var list = Read(packs, spec, e, kfm, md);
        foreach (var c in list) b.AddClip(c.Seq, c.Raw, c.Name);
        int idleSeq = list.First(c => c.Name.StartsWith("Idle", StringComparison.OrdinalIgnoreCase)).Seq;
        if (!b.TryClip(idleSeq, out var idle) || !b.TryClip(list.First(c => c.Name.StartsWith("Attack", StringComparison.OrdinalIgnoreCase)).Seq, out var attack)) { fails.Add("no idle or attack clip"); return; }
        int nb = md.Bones.Count;
        NativePoses.Pose[] At(NativePoses.State s, double now) { var o = new NativePoses.Pose[nb]; NativePoses.Bones(&s, now, o); return o; }
        NativePoses.State Of(AnimBake.Clip c, double phase, double start, double rate, int loop) =>
            new() { Model = b.Live.Own.Pointer, Active = 1, Cur = new() { Clip = c.Native, Phase = phase, Start = start, Rate = rate, Loop = loop } };
        void Same(string what, NativePoses.Pose[] x, NativePoses.Pose[] y)
        {
            double d = 0;
            for (int i = 0; i < nb; i++) d = Math.Max(d, Math.Max(x[i].T.DistanceTo(y[i].T), 100 * (1 - Math.Abs(x[i].Q.Dot(y[i].Q)))));
            if (!(d < 0.02)) fails.Add($"{what}: poses {d:G4} apart");
        }
        var still = (AnimBake.Clip c, double t) => At(Of(c, t, 0, 0, AnimBake.LoopHold), 0);
        double len = b.Clips[attack.SeqId].Duration, dur = list.First(c => c.Seq == attack.SeqId).Kf.Duration;
        Same("speed", At(Of(attack, 0.1, 5, 1.5, AnimBake.LoopHold), 5.2), still(attack, 0.4));
        Same("hold", At(Of(attack, 0, 0, 1, AnimBake.LoopHold), len + 3), still(attack, dur));
        Same("loop", At(Of(attack, 0, 0, 1, AnimBake.LoopRepeat), dur + 0.25), still(attack, 0.25));
        Same("ping-pong", At(Of(attack, 0, 0, 1, AnimBake.LoopPingPong), dur + 0.25), still(attack, dur - 0.25));
        Same("backwards", At(Of(attack, 0.5, 0, -1, AnimBake.LoopRepeat), 0.75), still(attack, dur - 0.25));
        var fade = Of(attack, 0, 10, 1, AnimBake.LoopHold);
        fade.Prev = new() { Clip = idle.Native, Phase = 0.3, Start = 10, Rate = 1, Loop = AnimBake.LoopRepeat };
        fade.FadeStart = 10; fade.FadeLength = 0.2;
        // what only the attack moves is the attack's from the start
        var old = still(idle, 0.3); var young = still(attack, 0); var at10 = At(fade, 10);
        var idleKf = list.First(c => c.Seq == idleSeq).Kf; var attackKf = list.First(c => c.Seq == attack.SeqId).Kf;
        KfChannel Ch(KfAnimation kf, int i) => kf.Channels.TryGetValue(md.Bones[i].Name, out var ch) ? ch : null;
        for (int i = 0; i < nb; i++)
            if (md.Bones[i].Parent < 0 && at10[i].T.DistanceTo(Ch(attackKf, i)?.T != null && Ch(idleKf, i)?.T == null ? young[i].T : old[i].T) > 0.01f)
                fails.Add($"fade start: {md.Bones[i].Name} at {at10[i].T}");
        Same("fade end", At(fade, 10.2), still(attack, 0.2));
        // halfway: a root bone's own pose is the middle of the two
        var mid = At(fade, 10.1); var from = still(idle, 0.4); var to = still(attack, 0.1);
        for (int i = 0; i < nb; i++)
            if (md.Bones[i].Parent < 0 && mid[i].T.DistanceTo((from[i].T + to[i].T) * 0.5f) > 0.01f) fails.Add($"fade middle: {md.Bones[i].Name} at {mid[i].T}");
        // one bone read alone (the bones above it only) is the bone of the whole body, in a fade and in one clip
        var alone = Of(attack, 0, 10, 1, AnimBake.LoopHold); var clip = At(alone, 10.1);
        for (int i = 0; i < nb; i++)
        {
            foreach (var (got, all) in new[] { (NativePoses.Bone(&fade, 10.1, i), mid[i]), (NativePoses.Bone(&alone, 10.1, i), clip[i]) })
                if (!(got.T.DistanceTo(all.T) < 1e-3f && Math.Abs(got.Q.Dot(all.Q)) > 0.99999f && Math.Abs(got.S - all.S) < 1e-4f)) fails.Add($"one bone {md.Bones[i].Name}: {got.T} {got.Q} {got.S}, all {all.T} {all.Q} {all.S}");
        }
        Costs();
        void Costs()
        {
            var into = new NativePoses.Pose[nb];
            int deep = 0, most = 0;
            for (int i = 0; i < nb; i++) { int n = 0; for (int p = i; p >= 0; p = md.Bones[p].Parent) n++; if (n > most) (most, deep) = (n, i); }
            var one = Of(attack, 0, 10, 1, AnimBake.LoopHold);
            const int times = 4000;
            double single = double.MaxValue, whole = double.MaxValue;
            for (int round = 0; round < 5; round++)   // the best of five: another program's share of the core is not the module's cost
            {
                long t0 = Stopwatch.GetTimestamp();
                for (int k = 0; k < times; k++) NativePoses.Bone(&one, 10 + k * 1e-4, deep);
                long t1 = Stopwatch.GetTimestamp();
                for (int k = 0; k < times; k++) NativePoses.Bones(&one, 10 + k * 1e-4, into);
                single = Math.Min(single, Ms(t1 - t0) * 1000 / times); whole = Math.Min(whole, Ms(Stopwatch.GetTimestamp() - t1) * 1000 / times);
            }
            GD.Print(string.Create(CultureInfo.InvariantCulture, $"native poses: one bone under {most - 1} others read in {single:F2} us, all {nb} in {whole:F2} us"));
            if (!(single < whole * 0.6)) fails.Add(string.Create(CultureInfo.InvariantCulture, $"one bone of {nb} costs {single:F2} us, all of them {whole:F2} us"));
        }
        GD.Print($"native poses: loops, hold, speed and fades checked on {nb} bones");
        GC.KeepAlive(b);
    }
}
