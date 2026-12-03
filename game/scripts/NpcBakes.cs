using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Cache;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;

namespace Ms2Godot;

/// <summary>
/// The npc models' baked clips (<see cref="AnimBake"/>, <see cref="Settings.BakedNpcAnimation"/>), one bake per model kfm,
/// kept in the per-install cache beside the UI code and the atlases (<see cref="CacheStore"/>, keyed by the Npc archive's
/// stamps, the bake's form and the build). A model baked before is read from there at its first use, on the caller's
/// thread (as the model itself is); a model not baked yet is baked on a worker thread, one at a time, from its first use,
/// and its npcs take the skeleton route until the bake is there (<see cref="Get"/> null meanwhile).
/// </summary>
public sealed class NpcBakes
{
    const string Archive = "Resource/Model/Npc";

    readonly PackSet packs;
    readonly ModelBuilder mb;
    readonly CacheStore store;
    readonly string config, build;
    readonly Dictionary<string, Task<AnimBake>> work = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, AnimBake> ready = new(StringComparer.OrdinalIgnoreCase);
    Task chain = Task.CompletedTask;

    /// <summary>Models baked here, read from the cache, refused (their npcs stay on the skeleton route), and the bake time.</summary>
    public static int Baked, FromCache, Refused;
    public static double BakeMs;
    public static long CacheBytes;
    /// <summary>Time spent reading bakes from the cache on the caller's thread.</summary>
    public static double ReadMs;

    /// <summary>A model not baked yet is baked before <see cref="Get"/> returns (the checks; MS2_ANIM_BAKE_WAIT=1).</summary>
    public static bool Blocking = System.Environment.GetEnvironmentVariable("MS2_ANIM_BAKE_WAIT") == "1";

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PackSet, NpcBakes> sets = new();

    public static NpcBakes Of(PackSet packs, ModelBuilder mb)
    {
        lock (sets)
        {
            if (sets.TryGetValue(packs, out var s)) return s;
            s = new NpcBakes(packs, mb);
            sets.Add(packs, s);
            return s;
        }
    }

    NpcBakes(PackSet packs, ModelBuilder mb)
    {
        this.packs = packs;
        this.mb = mb;
        build = CacheStore.Build(typeof(AnimBake).Assembly);
        try
        {
            var pack = Path.Combine(packs.DataDir, "Resource", "Model", "Npc.m2d");
            config = UiCode.Stamps.Hash(pack) + "," + UiCode.Stamps.Hash(Path.ChangeExtension(pack, ".m2h"))
                     + $",bake{AnimBake.Version},tol{AnimBake.MidTolerance}";
            store = new CacheStore(Path.GetDirectoryName(UiCode.DllPath(packs.DataDir)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning("npc bake cache: " + e.Message);
        }
    }

    static string Piece(string kfmEntry) => "animbake-" + kfmEntry.Replace('\\', '/').Replace('/', '_').ToLowerInvariant();

    /// <summary>
    /// The model's bake when it is ready (its texture and meshes made, on this the main thread); null while it is being
    /// baked (the first call starts it) and when it was refused. <paramref name="folder"/>: the kfm's folder in the Npc
    /// archive (its kf entries).
    /// </summary>
    public AnimBake Get(string kfmEntry, ModelData md, KfmFile kfm, string folder)
    {
        if (string.IsNullOrEmpty(kfmEntry) || md == null || kfm == null) return null;
        if (ready.TryGetValue(kfmEntry, out var done)) return done;
        if (!work.TryGetValue(kfmEntry, out var t) && Cached(kfmEntry, md) is { } cached)
            work[kfmEntry] = t = Task.FromResult(cached);
        if (t == null)
        {
            var seqs = kfm.Sequences.ToArray();
            int idle = kfm.ByName("Idle_A")?.Id ?? -1;
            var tcs = new TaskCompletionSource<AnimBake>(TaskCreationOptions.RunContinuationsAsynchronously);
            chain = chain.ContinueWith(_ =>
            {
                try { tcs.SetResult(Load(kfmEntry, md, seqs, idle, folder)); }
                catch (Exception e) { EngineCalls.Warn($"npc bake {kfmEntry}: {e.Message}"); tcs.SetResult(null); }
            }, TaskScheduler.Default);
            work[kfmEntry] = t = tcs.Task;
        }
        if (!t.IsCompleted && Blocking) t.Wait();
        if (!t.IsCompleted) return null;
        var b = t.Result;
        string why = b == null ? "failed" : b.Refused;
        if (b != null && b.Refused == null && !b.Finish(mb)) { b = null; why = "no texture or mesh"; }
        if (b != null && b.Refused != null) b = null;
        GD.Print($"npc bake: {kfmEntry}: {(b != null ? $"baked route, {b.TexWidth}x{b.TexHeight}" : "skeleton route, " + why)}");
        return ready[kfmEntry] = b;
    }

    /// <summary>Waits for every bake started so far (for the checks and the setup's bake).</summary>
    public void Wait() => chain.Wait();

    /// <summary>The model's bake as the cache holds it, null when it holds none for this data and build.</summary>
    AnimBake Cached(string kfmEntry, ModelData md)
    {
        string piece = Piece(kfmEntry), key = CacheStore.Key(piece, config ?? "", build);
        if (store == null || !store.Current(piece, key) || store.Read(piece, key) is not { } body) return null;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var c = AnimBake.Deserialize(md, body);
        lock (sets) ReadMs += sw.Elapsed.TotalMilliseconds;
        if (c == null) return null;
        System.Threading.Interlocked.Increment(ref FromCache);
        if (c.Refused != null) System.Threading.Interlocked.Increment(ref Refused);
        return c;
    }

    /// <summary>The bake from the cache, else baked (and written there). Worker thread.</summary>
    AnimBake Load(string kfmEntry, ModelData md, KfmFile.Sequence[] seqs, int idle, string folder)
    {
        if (Cached(kfmEntry, md) is { } c) return c;
        string piece = Piece(kfmEntry), key = CacheStore.Key(piece, config ?? "", build);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var clips = new List<(int, KfAnimation, int)>();
        foreach (var seq in seqs)
        {
            string entry = $"{folder}/{Path.GetFileName(seq.KfPath.Replace('\\', '/')).ToLowerInvariant()}";
            if (!packs.Exists(Archive, entry)) continue;
            try
            {
                var kf = KfAnimation.Load(NifFile.Load(mb.Spec, packs.Read(Archive, entry)));
                clips.Add((seq.Id, kf, AnimBake.LoopOf(seq.Name, kf.Cycle)));
            }
            catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or IndexOutOfRangeException or NotSupportedException)
            {
                // a kf the skeleton route cannot load either: that sequence is missing on both routes
            }
        }
        var b = AnimBake.Compute(md, clips, idle);
        lock (sets) BakeMs += sw.Elapsed.TotalMilliseconds;
        System.Threading.Interlocked.Increment(ref Baked);
        if (b.Refused != null) System.Threading.Interlocked.Increment(ref Refused);
        if (store != null)
        {
            var bytes = b.Serialize();
            System.Threading.Interlocked.Add(ref CacheBytes, bytes.Length);
            try { store.Write(piece, key, bytes); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { EngineCalls.Warn($"npc bake cache {piece}: {e.Message}"); }
        }
        return b;
    }
}
