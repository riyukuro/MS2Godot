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
/// Headless check (res://tests/clip_keys_check.tscn) of the clips an AnimationPlayer plays from the file's own keys (NativeClips), on
/// every sequence of every kfm (characters, npcs, items, effects) and on the controllers of every nif of the model archives.
/// <list type="bullet">
/// <item>The clip has a track for each part the C# reader finds keys for on the model's bones, and no other.</item>
/// <item>Each track's value is the C# reader's at the frames a sampled clip had its keys at: within 1 unit and 1 degree.</item>
/// <item>A copy of a clip and a player that plays one give the same pose, and the clip outlives what it was read from.</item>
/// </list>
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). MS2_KEYS_FRAMES: frames compared per clip (9). Quits with 0 when all hold, else 1.
/// </summary>
public partial class ClipKeysCheck : Node
{
    static readonly string[] Archives = { "Character", "Npc", "Item", "Effect", "Map" };
    readonly ConcurrentBag<string> fails = new();
    readonly object gate = new();
    readonly Worst position = new("position, units"), rotation = new("rotation, degrees"), scale = new("scale");
    int clips, controllerClips, tracks, values, refused, unread;
    long bytes, readTicks, addTicks, sampleTicks;
    static readonly int Frames = int.TryParse(System.Environment.GetEnvironmentVariable("MS2_KEYS_FRAMES"), out int f) ? f : 9;

    sealed class Worst(string what)
    {
        public readonly string What = what;
        public double Most;
        public string At = "";
        public int Over;
        public void Add(double v, double limit, string at)
        {
            if (!(v <= limit)) Over++;
            if (v <= Most) return;
            Most = v; At = at;
        }
    }

    public override void _Ready()
    {
        try { Run(); }
        catch (Exception x) { fails.Add(x.ToString()); }
        foreach (var f in fails.Take(40)) GD.Print("FAIL " + f);
        GD.Print(fails.IsEmpty ? "clip keys: OK" : $"clip keys: FAILED ({fails.Count})");
        GetTree().Quit(fails.IsEmpty ? 0 : 1);
    }

    void Run()
    {
        if (!NativeClips.On) { fails.Add("the engine does not play the files' keys"); return; }
        var packs = PackSet.Shared(Settings.DataDir);
        var spec = ModelBuilder.SharedSpec(Settings.NifXml);
        var sw = Stopwatch.StartNew();
        var work = new List<(string Archive, string Entry)>();
        foreach (var a in Archives)
            foreach (var e in packs.List("Resource/Model/" + a))
                if (e.EndsWith(".kfm", StringComparison.OrdinalIgnoreCase) || e.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)) work.Add(("Resource/Model/" + a, e));
        Parallel.ForEach(work, new ParallelOptions { MaxDegreeOfParallelism = 8 }, w =>
        {
            try
            {
                if (w.Entry.EndsWith(".kfm", StringComparison.OrdinalIgnoreCase)) Kfm(packs, spec, w.Archive, w.Entry);
                else Controllers(packs, spec, w.Archive, w.Entry);
            }
            catch (Exception x) when (x is IOException or InvalidDataException or ArgumentException or IndexOutOfRangeException or NotSupportedException or KeyNotFoundException) { Interlocked.Increment(ref unread); }
        });
        string I(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
        GD.Print(I($"clip keys: {clips} sequences and {controllerClips} nifs' controllers, {tracks} tracks, {values} values in {sw.Elapsed.TotalSeconds:F0} s; {refused} refused by the engine, {unread} files neither reads"));
        foreach (var w in new[] { position, rotation, scale }) GD.Print(I($"clip keys: {w.What}: largest difference {w.Most:G4} at {w.At}; {w.Over} over the limit"));
        int n = Math.Max(1, clips + controllerClips);
        GD.Print(I($"clip keys: a clip read in {Ms(readTicks) / n:F3} ms, put on an Animation in {Ms(addTicks) / n:F3} ms, {bytes / 1048576.0:F0} MB; sampled in {Ms(sampleTicks) / n:F3} ms at {Frames} frames"));
        Played(packs, spec);
    }

    static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

    void Kfm(PackSet packs, NifSpec spec, string archive, string e)
    {
        var kfm = KfmFile.Load(packs, archive, e);
        string nif = KfmFile.Resolve(e, kfm.Nif);
        if (!packs.Exists(archive, nif)) return;
        var md = ModelData.Load(NifFile.Load(spec, packs.Read(archive, nif)));
        string folder = e[..e.LastIndexOf('/')];
        foreach (var seq in kfm.Sequences)
        {
            string entry = KfmFile.ResolveIn(folder, seq.KfPath);
            if (!packs.Exists(archive, entry)) continue;
            KfAnimation kf;
            try { kf = KfAnimation.Read(spec, packs.Read(archive, entry), seq.Name).On(md, kfm.Root); }
            catch (Exception x) when (x is IOException or InvalidDataException or ArgumentException or IndexOutOfRangeException or NotSupportedException) { Interlocked.Increment(ref unread); continue; }
            Interlocked.Increment(ref clips);
            Compare(kf, md, null, $"{e} {seq.Name}");
        }
    }

    void Controllers(PackSet packs, NifSpec spec, string archive, string e)
    {
        var nif = NifFile.Load(spec, packs.Read(archive, e));
        foreach (bool started in archive.EndsWith("Effect") ? new[] { false, true } : new[] { false })
        {
            if (KfAnimation.FromControllers(nif, started: started) is not { } kf) return;
            var md = ModelData.Load(nif);
            var nodes = new List<NativeClips.Node>();
            foreach (var m in md.Meshes)
                if (!m.Skinned && kf.MeshTargets.Contains(m.Name) && md.BoneIndex(m.Name) < 0 && !nodes.Exists(n => n.Name == m.Name)) nodes.Add(new(m.Name, $"mesh{nodes.Count}", m.Local));
            Interlocked.Increment(ref controllerClips);
            Compare(kf, md, nodes, started ? e + " started" : e);
        }
    }

    void Compare(KfAnimation kf, ModelData md, List<NativeClips.Node> nodes, string at)
    {
        long t0 = Stopwatch.GetTimestamp();
        using var keys = NativeClips.Read(kf, md, nodes);
        long t1 = Stopwatch.GetTimestamp();
        if (keys == null) { Interlocked.Increment(ref refused); fails.Add($"{at}: the engine does not read it"); return; }
        using var anim = ModelBuilder.NewClip(kf);
        keys.AddTo(anim);
        Interlocked.Add(ref addTicks, Stopwatch.GetTimestamp() - t1);
        Interlocked.Add(ref readTicks, t1 - t0);
        Interlocked.Add(ref bytes, keys.Bytes);
        var of = new Dictionary<(string, Animation.TrackType), int>();
        for (int i = 0; i < anim.GetTrackCount(); i++)
        {
            using var p = anim.TrackGetPath(i);
            if (!of.TryAdd((p.ToString(), anim.TrackGetType(i)), i)) fails.Add($"{at}: two tracks {p} {anim.TrackGetType(i)}");
        }
        int nfr = Math.Min(Frames, ModelBuilder.FrameCount(kf)), seen = 0;
        var bad = new bool[nfr];
        foreach (var (node, ch) in kf.Channels)
        {
            int bone = md.BoneIndex(node);
            string path;
            ModelBuilder.ChannelKeys want;
            t0 = Stopwatch.GetTimestamp();
            if (bone >= 0) { path = $"{ModelBuilder.SkeletonName}:{md.Bones[bone].SkeletonName}"; want = ModelBuilder.SampleChannel(kf, md, ch, bone, nfr, bad); }
            else if (nodes?.Find(n => n.Name == node) is { Path: not null } mesh) { path = mesh.Path; want = Mesh(kf, ch, nfr); }
            else continue;
            Interlocked.Add(ref sampleTicks, Stopwatch.GetTimestamp() - t0);
            int Track(Animation.TrackType type, bool wanted)
            {
                bool have = of.TryGetValue((path, type), out int tr);
                if (have != wanted) fails.Add($"{at} {node}: {type} {(have ? "is" : "is not")} in the clip");
                if (have) { seen++; Interlocked.Increment(ref tracks); }
                return have && wanted ? tr : -1;
            }
            int pt = Track(Animation.TrackType.Position3D, want.Position != null), rt = Track(Animation.TrackType.Rotation3D, want.Rotation != null), st = Track(Animation.TrackType.Scale3D, want.Scale != null);
            double dp = 0, dr = 0, ds = 0, tp = 0, tr0 = 0, ts = 0;
            for (int f = 0; f < nfr; f++)
            {
                double t = kf.Duration * f / (nfr - 1);
                if (pt >= 0 && anim.PositionTrackInterpolate(pt, t).DistanceTo(want.Position[f]) is var a && !(a <= dp)) { dp = a; tp = t; }
                if (rt >= 0 && Degrees(anim.RotationTrackInterpolate(rt, t), want.Rotation[f]) is var b && !(b <= dr)) { dr = b; tr0 = t; }
                if (st >= 0 && anim.ScaleTrackInterpolate(st, t).DistanceTo(want.Scale[f]) is var c && !(c <= ds)) { ds = c; ts = t; }
            }
            Interlocked.Add(ref values, nfr * ((pt >= 0 ? 1 : 0) + (rt >= 0 ? 1 : 0) + (st >= 0 ? 1 : 0)));
            lock (gate)
            {
                position.Add(dp, 1, FormattableString.Invariant($"{at} {node} t {tp:F3} of {kf.Duration:F3}"));
                rotation.Add(dr, 1, FormattableString.Invariant($"{at} {node} t {tr0:F3} of {kf.Duration:F3}"));
                scale.Add(ds, 0.01, FormattableString.Invariant($"{at} {node} t {ts:F3} of {kf.Duration:F3}"));
            }
            if (!(dp <= 1)) fails.Add(FormattableString.Invariant($"{at} {node} t {tp:F3} of {kf.Duration:F3}: {dp:G4} units off"));
            if (!(dr <= 1)) fails.Add(FormattableString.Invariant($"{at} {node} t {tr0:F3} of {kf.Duration:F3}: {dr:G4} degrees off"));
            if (!(ds <= 0.01)) fails.Add(FormattableString.Invariant($"{at} {node} t {ts:F3} of {kf.Duration:F3}: scale {ds:G4} off"));
        }
        if (seen != of.Count) fails.Add($"{at}: {of.Count - seen} tracks for nothing the file moves");
    }

    static double Degrees(Quaternion a, Quaternion b)
    {
        // the sine: a cosine near 1 cannot tell a small angle from none in single precision
        var d = a.Normalized().Inverse() * b.Normalized();
        return Mathf.RadToDeg(2 * Math.Atan2(Math.Sqrt((double)d.X * d.X + (double)d.Y * d.Y + (double)d.Z * d.Z), Math.Abs((double)d.W)));
    }

    /// <summary>A rigid mesh's channel at the frames, as a sampled clip's node tracks had them.</summary>
    static ModelBuilder.ChannelKeys Mesh(KfAnimation kf, KfChannel ch, int nfr)
    {
        T[] All<T>(Func<double, T> at) => Enumerable.Range(0, nfr).Select(f => at(kf.Duration * f / (nfr - 1))).ToArray();
        return new(ch.T == null ? null : All(t => { var v = ch.T(t); return new Vector3((float)v.X, (float)v.Y, (float)v.Z); }),
            ch.R == null ? null : All(t => { var q = ch.R(t); return new Quaternion((float)q.X, (float)q.Y, (float)q.Z, (float)q.W).Normalized(); }),
            ch.S == null ? null : All(t => Vector3.One * (float)ch.S(t)));
    }

    /// <summary>The first character's own sequences on a skeleton: a player at a time, a copy of the clip, and both after the
    /// first clip and what it was read from are gone.</summary>
    void Played(PackSet packs, NifSpec spec)
    {
        const string archive = "Resource/Model/Character";
        string e = packs.List(archive).Where(x => x.EndsWith(".kfm", StringComparison.OrdinalIgnoreCase)).OrderBy(x => x, StringComparer.Ordinal).First();
        var kfm = KfmFile.Load(packs, archive, e);
        var md = ModelData.Load(NifFile.Load(spec, packs.Read(archive, KfmFile.Resolve(e, kfm.Nif))));
        var model = new Node3D { Name = "Model" };
        var skel = new Skeleton3D { Name = ModelBuilder.SkeletonName };
        ModelBuilder.AddBones(skel, md);
        ModelBuilder.SetRests(skel, md);
        model.AddChild(skel);
        var player = new AnimationPlayer { Name = "AnimationPlayer", CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual };
        model.AddChild(player);
        AddChild(model);
        player.RootNode = "..";
        var lib = new AnimationLibrary();
        player.AddAnimationLibrary("", lib);
        int poses = 0;
        double most = 0;
        foreach (var seq in kfm.Sequences.Where(s => packs.Exists(archive, KfmFile.ResolveIn(e[..e.LastIndexOf('/')], s.KfPath))).Take(12))
        {
            var kf = KfAnimation.Read(spec, packs.Read(archive, KfmFile.ResolveIn(e[..e.LastIndexOf('/')], seq.KfPath)), seq.Name).On(md, kfm.Root);
            var first = ClipCache.Build(kf, md);
            var copy = (Animation)first.Duplicate();
            if (copy.GetTrackCount() != first.GetTrackCount() || copy.GetTrackCount() == 0) fails.Add($"{seq.Name}: a copy has {copy.GetTrackCount()} tracks of {first.GetTrackCount()}");
            first.Dispose();
            GC.Collect(); GC.WaitForPendingFinalizers();
            lib.AddAnimation("a", copy);
            player.Play("a");
            foreach (double part in new[] { 0.0, 0.31, 0.77 })
            {
                double t = kf.Duration * part;
                player.Seek(t, true);
                foreach (var (node, ch) in kf.Channels)
                {
                    int bone = md.BoneIndex(node);
                    if (bone < 0) continue;
                    int b = skel.FindBone(md.Bones[bone].SkeletonName);
                    poses++;
                    if (ch.T != null) { var v = ch.T(t); most = Math.Max(most, skel.GetBonePosePosition(b).DistanceTo(new Vector3((float)v.X, (float)v.Y, (float)v.Z))); }
                    if (ch.R != null) { var q = ch.R(t); most = Math.Max(most, Degrees(skel.GetBonePoseRotation(b), new Quaternion((float)q.X, (float)q.Y, (float)q.Z, (float)q.W))); }
                }
            }
            player.Stop();
            lib.RemoveAnimation("a");
            copy.Dispose();
        }
        GD.Print(FormattableString.Invariant($"clip keys: {poses} bones played from copies, largest difference {most:G4} units or degrees"));
        if (poses == 0 || !(most <= 0.1)) fails.Add($"a played copy differs: {most}");
        model.QueueFree();
    }
}
