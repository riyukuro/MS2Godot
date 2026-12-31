using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2Godot.Movement;

namespace Ms2Godot.Net;

/// <summary>
/// Other players' bodies on the engine's poses (<see cref="NativePoses"/>): the engine evaluates the client's own keyframe files for
/// them once a frame and the vertex shader moves their meshes, so neither the skeleton's pose nor the skin is made on the main
/// thread. There is one model per body (male, female); a clip joins it from its kf when it is first asked for. Each thing a player
/// wears keeps the bones and binds of its own skin: the player's row in the pose texture holds these tables one after another, and
/// each mesh is told where its own starts, so a mesh is the same for everyone who wears it. The player's AnimationPlayer stays its
/// clock: while posed it holds a copy of the body's library whose clips have no bone track (<see cref="BakedPlayer.Mirror"/> follows
/// its clip, position, speed and blend), and the bones something hangs on (a weapon, an effect) are set from the pose each frame.
///
/// A player goes onto the poses at a quiet moment (no blend running) and back to the skeleton at once when its look changes (an
/// item, the face, the skin colour, a glow, a craft or held model) or an effect changes its materials (a texture override, a
/// chaos light layer, a hit flash). What cannot leave the skeleton stays there (<see cref="Refusals"/>). An engine without the module
/// draws every player by the skeleton (<see cref="On"/>).
/// </summary>
public sealed partial class RemotePoses : Node
{
    /// <summary>The route is on: asked for (<see cref="Settings.NativePlayerPoses"/>) and this engine has it.</summary>
    public static bool On => Settings.NativePlayerPoses && NativePoses.Bodies;

    // ---- counters (the census and the perf gate's remotes case) ----
    public static int BodiesMade, BodiesRefused, ItemsMade, ItemsRefused, ItemsWaited, SwapsIn, SwapsOut, ClipsRead, ClipsReadOnMain;
    public static double SwapMs, MaxSwapMs, ProcessMs, MaxProcessMs, ClipMs, MaxClipMs;
    public static long ProcessFrames;
    /// <summary>A swap-in's main thread time by step (sum, worst): where a swap's hitch goes.</summary>
    public static readonly string[] StepNames = { "blocked", "plan", "forms", "face_release", "meshes", "library", "player", "mirror", "face_restore", "attach" };
    public static readonly double[] StepMs = new double[10], StepWorst = new double[10];
    /// <summary>The swap tries that did not swap (a blocked player, meshes still being made) and the bytes they allocated.</summary>
    public static long Retries, RetryBytes;
    public static long PosedFrames, SkeletonFrames;
    public static readonly Dictionary<string, int> Refusals = new();

    /// <summary>The players on the poses now and in all (for the checks and the census).</summary>
    public int PosedNow { get; private set; }
    public int SlotCount => slots.Count;

    /// <summary>Every player is on the poses and no body is being made: the swaps a spawn starts are done (the perf gate's
    /// remotes window starts after them).</summary>
    public bool Settled
    {
        get
        {
            foreach (var b in bodies) if (b is { Ready: false, Failed: false }) return false;
            return PosedNow == slots.Count;
        }
    }

    /// <summary>The counters as one line (the census) and as an object (the perf gate's remotes case).</summary>
    public string Line()
    {
        string refusals;
        lock (Refusals) refusals = Refusals.Count == 0 ? "-" : string.Join(",", System.Linq.Enumerable.Select(Refusals, kv => $"{kv.Key.Replace(' ', '_')}:{kv.Value}"));
        double frames = Math.Max(1, PosedFrames + SkeletonFrames);
        return string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"poses slots {slots.Count} posed {PosedNow} posed_share {PosedFrames / frames:F3} bodies {BodiesMade} refused_bodies {BodiesRefused} " +
            $"clips {ClipsRead} clips_on_main {ClipsReadOnMain} clip_ms {ClipMs / Math.Max(1, ClipsReadOnMain):F3} clip_worst {MaxClipMs:F2} items {ItemsMade} items_refused {ItemsRefused} items_waited {ItemsWaited} swaps_in {SwapsIn} swaps_out {SwapsOut} " +
            $"swap_ms {SwapMs / Math.Max(1, SwapsIn + SwapsOut):F3} swap_worst {MaxSwapMs:F2} process_ms {ProcessMs / Math.Max(1, ProcessFrames):F3} process_worst {MaxProcessMs:F2} steps {StepsLine()} refusals {refusals}");
    }

    /// <summary>The swap-in steps as name:mean/worst (ms).</summary>
    static string StepsLine()
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < StepNames.Length; i++)
            sb.Append(System.Globalization.CultureInfo.InvariantCulture, $"{(i == 0 ? "" : ",")}{StepNames[i]}:{StepMs[i] / Math.Max(1, SwapsIn):F3}/{StepWorst[i]:F2}");
        return sb.ToString();
    }

    static void Lap(int step, ref long t)
    {
        long n = System.Diagnostics.Stopwatch.GetTimestamp();
        double ms = System.Diagnostics.Stopwatch.GetElapsedTime(t, n).TotalMilliseconds;
        t = n;
        StepMs[step] += ms;
        if (ms > StepWorst[step]) StepWorst[step] = ms;
    }

    public System.Text.Json.Nodes.JsonObject Report()
    {
        var o = new System.Text.Json.Nodes.JsonObject
        {
            ["slots"] = slots.Count, ["posed"] = PosedNow,
            ["posed_share"] = Math.Round((double)PosedFrames / Math.Max(1, PosedFrames + SkeletonFrames), 3),
            ["bodies"] = BodiesMade, ["refused_bodies"] = BodiesRefused, ["clips"] = ClipsRead, ["clips_on_main"] = ClipsReadOnMain,
            ["clip_worst_ms"] = Math.Round(MaxClipMs, 2),
            ["items"] = ItemsMade, ["items_refused"] = ItemsRefused, ["items_waited"] = ItemsWaited, ["swaps_in"] = SwapsIn, ["swaps_out"] = SwapsOut,
            ["swap_ms"] = Math.Round(SwapMs / Math.Max(1, SwapsIn + SwapsOut), 3), ["swap_worst_ms"] = Math.Round(MaxSwapMs, 2),
            ["process_ms"] = Math.Round(ProcessMs / Math.Max(1, ProcessFrames), 3), ["process_worst_ms"] = Math.Round(MaxProcessMs, 2),
        };
        var steps = new System.Text.Json.Nodes.JsonObject();
        for (int i = 0; i < StepNames.Length; i++)
            steps[StepNames[i]] = new System.Text.Json.Nodes.JsonObject { ["mean_ms"] = Math.Round(StepMs[i] / Math.Max(1, SwapsIn), 3), ["worst_ms"] = Math.Round(StepWorst[i], 2) };
        o["swap_steps"] = steps;
        o["retries"] = Retries; o["retry_bytes"] = RetryBytes / Math.Max(1, Retries);
        var r = new System.Text.Json.Nodes.JsonObject();
        lock (Refusals) foreach (var kv in Refusals) r[kv.Key] = kv.Value;
        o["refusals"] = r;
        return o;
    }

    static void Refuse(string why) { lock (Refusals) Refusals[why] = Refusals.TryGetValue(why, out int n) ? n + 1 : 1; }

    public static void ResetCounters()
    {
        BodiesMade = BodiesRefused = ItemsMade = ItemsRefused = ItemsWaited = SwapsIn = SwapsOut = ClipsRead = ClipsReadOnMain = 0;
        SwapMs = MaxSwapMs = ProcessMs = MaxProcessMs = ClipMs = MaxClipMs = 0; ProcessFrames = 0; PosedFrames = SkeletonFrames = 0;
        Array.Clear(StepMs); Array.Clear(StepWorst); Retries = RetryBytes = 0;
        lock (Refusals) Refusals.Clear();
    }

    /// <summary>The main thread time a frame gives the swaps.</summary>
    const double SwapBudgetMs = 1.0;
    const int SwapsPerFrame = 2;
    /// <summary>Seconds between the resyncs of a posed player's clip position with its AnimationPlayer's.</summary>
    const double ResyncEvery = 2.0;
    /// <summary>The worn meshes a body keeps before those nobody wears any more are let go.</summary>
    const int PiecesKept = 256;

    readonly PackSet packs;

    public RemotePoses(PackSet packs)
    {
        Name = "RemotePoses";
        ProcessPriority = 500;   // after the players' AnimationPlayers (0), before the effect dummies that follow bones (1000)
        this.packs = packs;
        Task.Run(PrepareCode);
    }

    /// <summary>
    /// This route's code compiled on a worker at the field's load (worker thread): the first spawn's frames would otherwise compile
    /// it on the main thread. A method the main thread reaches first is compiled there as before.
    /// </summary>
    static void PrepareCode() => CodeAhead.Compile(typeof(RemotePoses), typeof(AnimClock));

    // ---- bodies ----

    internal sealed class Body
    {
        public byte Gender;
        public AnimationLibrary Lib;
        public string Dir;
        /// <summary>The model in the engine; made by a worker (<see cref="Work"/>), null while it is.</summary>
        public AnimBake Bake;
        public Task<AnimBake> Work;
        public bool Failed;
        public bool Ready => Bake != null;
        // a clip's number in the model by its key in the library, and the key by number. The numbers are given on the main thread; a
        // worker reads the clips of numbers it was handed
        public readonly Dictionary<string, int> Seq = new(StringComparer.Ordinal);
        public readonly List<string> Keys = new();
        public readonly List<int> LoopOf = new();
        /// <summary>The library with no bone track the posed players play: each clip of <see cref="Lib"/>.</summary>
        public AnimationLibrary Free;
        public readonly List<Godot.Animation> PoseFree = new();
        public AnimationLibrary.AnimationAddedEventHandler Added;
        public readonly Dictionary<Mesh, Piece> Pieces = new();
        public readonly Dictionary<Material, OwnCopy> Own = new();
    }

    /// <summary>A worn mesh in the form the pose shader draws.</summary>
    internal sealed class Piece
    {
        public ArrayMesh Mesh;
        public ModelMesh Source;   // the model mesh it is of (the hit pick reads it, ActorPick)
        public Aabb Box;           // at rest, in the body's space
        public string Refused;
        public Task<ArrayMesh> Work;
        public int Users;
    }

    internal sealed class OwnCopy { public ShaderMaterial Copy; public int Refs; }

    // by gender (the two bodies): an array, so the first spawn compiles no byte-keyed dictionary
    readonly Body[] bodies = new Body[2];

    bool BodyOf(byte gender, out Body b)
    {
        b = gender < bodies.Length ? bodies[gender] : null;
        return b != null;
    }
    readonly List<Slot> slots = new();
    static readonly Dictionary<ulong, Slot> byVisual = new();

    /// <summary>A body's first player: a worker makes its model in the engine and reads the clips its library has by now.</summary>
    public void Register(byte gender, ModelData md, AnimationLibrary lib, string dir)
    {
        if (gender >= bodies.Length || bodies[gender] != null || md == null || lib == null) return;
        var b = new Body { Gender = gender, Lib = lib, Dir = dir, Free = new AnimationLibrary() };
        bodies[gender] = b;
        var first = new List<(int, string)>();
        // the idle pose is what a clip leaves out: its clip goes in before the others
        first.Add((Number(b, "idle_a"), "idle_a"));
        foreach (var name in lib.GetAnimationList())
        {
            string key = name;
            Put(b, name, key);
            if (key != "idle_a") first.Add((b.Seq[key], key));
        }
        // a sequence the body loads later (at its first play) joins at once: the player that loads it plays it the same frame
        b.Added = name => { if (!b.Free.HasAnimation(name)) Put(b, name, name); };
        lib.AnimationAdded += b.Added;
        b.Work = Task.Run(() =>
        {
            if (!EngineCalls.Enter()) return null;
            AnimBake made;
            try { made = AnimBake.MakeLive(md, null, meshes: false); }
            finally { EngineCalls.Leave(); }
            if (made.Refused == null) foreach (var (id, key) in first) ReadClip(made, dir, id, key);
            return made;
        });
    }

    static int Number(Body b, string key)
    {
        if (b.Seq.TryGetValue(key, out int id)) return id;
        b.Seq[key] = id = b.Keys.Count;
        b.Keys.Add(key);
        b.LoopOf.Add(-2);
        return id;
    }

    /// <summary>One clip of the body's library into the one without bone tracks.</summary>
    static void Put(Body b, StringName name, string key)
    {
        Number(b, key);
        if (b.Lib.GetAnimation(name) is not { } a) return;
        var c = (Godot.Animation)a.Duplicate();
        for (int t = c.GetTrackCount() - 1; t >= 0; t--)
            if (c.TrackGetType(t) is Godot.Animation.TrackType.Position3D or Godot.Animation.TrackType.Rotation3D or Godot.Animation.TrackType.Scale3D)
                c.RemoveTrack(t);
        b.Free.AddAnimation(name, c);
        b.PoseFree.Add(c);
    }

    /// <summary>The sequence of the library's key <paramref name="key"/> (a cast's has "cast_" in front) from its kf into the engine's
    /// model. Any thread; twice does no harm.</summary>
    bool ReadClip(AnimBake bake, string dir, int id, string key)
    {
        string stem = key.StartsWith("cast_", StringComparison.Ordinal) ? key[5..] : key;
        string entry = BodySequences.Entry(dir, stem);
        try { bake.AddClip(id, ActionAnims.SharedFile(packs, entry) ?? packs.Read(ModelBuilder.ModelArchive, entry), stem); }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or KeyNotFoundException) { EngineCalls.WarnOnce("pc clip " + dir + key, $"native poses: {dir}/{stem}: {e.Message}"); }
        System.Threading.Interlocked.Increment(ref ClipsRead);
        return bake.TryClip(id, out _);
    }

    /// <summary>The clip <paramref name="key"/> is in the engine: read here when no worker was asked for it before.</summary>
    bool HasClip(Body b, string key, out int id)
    {
        id = -1;
        if (key == null || b.Bake == null || !b.Seq.TryGetValue(key, out id)) return false;
        if (b.Bake.TryClip(id, out _)) return true;
        if (b.LoopOf[id] == NoClip) return false;
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        bool read = ReadClip(b.Bake, b.Dir, id, key);
        if (!read) b.LoopOf[id] = NoClip;
        double ms = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        ClipsReadOnMain++; ClipMs += ms; if (ms > MaxClipMs) MaxClipMs = ms;
        return read;
    }

    const int NoClip = -3;   // Body.LoopOf: the engine reads no such sequence

    /// <summary>The skill sequences a player of the body is expected to play (its casts made ready at its spawn,
    /// RemoteLayer.PrefetchCasts), or a rider's with no <paramref name="prefix"/>: a worker reads them. Its task, null when
    /// none of them is new.</summary>
    public Task Expect(byte gender, List<string> seqs, string prefix = "cast_")
    {
        if (seqs == null || seqs.Count == 0 || !BodyOf(gender, out var b)) return null;
        List<(int, string)> want = null;
        foreach (var seq in seqs)
        {
            if (string.IsNullOrEmpty(seq)) continue;
            string key = prefix + seq.ToLowerInvariant();
            if (!b.Seq.ContainsKey(key)) (want ??= new()).Add((Number(b, key), key));
        }
        if (want == null) return null;
        var made = b.Work;
        return made.ContinueWith(_ =>
        {
            if (made.IsCompletedSuccessfully && made.Result is { Refused: null } bake) foreach (var (id, key) in want) ReadClip(bake, b.Dir, id, key);
        }, TaskScheduler.Default);
    }

    /// <summary>The body's model once its worker is done.</summary>
    void Take(Body b)
    {
        if (b.Bake != null || b.Failed || !b.Work.IsCompleted) return;
        var made = b.Work.IsCompletedSuccessfully ? b.Work.Result : null;
        if (made is not { Refused: null })
        {
            string why = made?.Refused ?? b.Work.Exception?.GetBaseException().Message ?? "failed";
            Refuse("body: " + why);
            GD.PushWarning($"native poses: the {b.Dir} body stays on the skeleton: {why}");
            BodiesRefused++;
            b.Failed = true;
            return;
        }
        b.Bake = made;
        BodiesMade++;
    }


    // ---- players ----

    /// <summary>One other player's body: on the engine's poses or the skeleton.</summary>
    internal sealed class Slot
    {
        internal RemotePoses Owner;
        internal RemotePc Pc;
        internal Node3D Visual;
        internal Skeleton3D Skel;
        internal byte Gender;
        internal Look.FaceTexture Face;
        internal Body Body;
        internal BakedPlayer Player;
        /// <summary>How the clips stood when the player went back to its skeleton, for the next time it is posed.</summary>
        internal (AnimBake Of, NativePoses.Pose[] Poses) Left;
        internal readonly List<Saved> Saved = new();
        // each mesh's skeleton path as it was before its first swap (read once: the getter makes a NodePath a time)
        internal readonly Dictionary<MeshInstance3D, NodePath> SkelPaths = new();
        internal readonly List<(BoneAttachment3D Att, int Bone)> Atts = new();
        internal int SkelChildren = -1;
        // the last play: when, its blend and speed (the quiet test)
        internal double BegunAt = double.NegativeInfinity;
        internal float BegunBlend;
        internal double RetryAt;
        internal bool MirrorDue;
        internal float MirrorFade;
        internal int ResyncFrames;
        internal double NextResync;
        internal float SeenSpeed;
        // the clip of the last play (Begun): the AnimationPlayer's assigned one, read without its StringName getter; null
        // until the first play after the swap, when the getter is read once
        internal string Key;
        internal bool Gone;
        public bool Baked => Player != null;

        /// <summary>The player played <paramref name="key"/> with a blend of <paramref name="blend"/> seconds (RemotePc's
        /// SequenceBegun, after the AnimationPlayer's Play).</summary>
        public void Begun(string key, float blend) => Owner.Begun(this, key, blend);

        /// <summary>Back to the skeleton now (something is about to change the look or read the bones as the skeleton
        /// route makes them).</summary>
        public void Unbake() => Owner.Unbake(this);

        /// <summary>A bone attachment on the skeleton was pointed at another bone (a weapon drawn or sheathed,
        /// EquipApplier.WeaponRig): the attachments' bones are read again at the next frame.</summary>
        public void Rescan() => SkelChildren = -1;
    }

    internal sealed class Saved
    {
        public MeshInstance3D Mi;
        public Mesh Mesh;
        public Skin Skin;
        public NodePath Skeleton;
        public Aabb Aabb;
        public Material Override;
        public Material[] Surfaces;
        public bool HadFade;
        public Variant Fade;
        public readonly List<Material> OwnSources = new();
        public Piece Piece;
    }

    static readonly NodePath NoSkeleton = new("");
    /// <summary>The AnimationPlayer's default library's name (one wrapper, not one per swap).</summary>
    static readonly StringName DefaultLib = new("");

    internal Slot Add(RemotePc pc, Node3D visual, byte gender, Look.FaceTexture face)
    {
        if (pc == null || visual == null) return null;
        var skel = visual.GetNodeOrNull<Skeleton3D>($"Model/{ModelBuilder.SkeletonName}");
        if (skel == null) return null;
        var s = new Slot { Owner = this, Pc = pc, Visual = visual, Skel = skel, Gender = gender, Face = face };
        slots.Add(s);
        byVisual[visual.GetInstanceId()] = s;
        return s;
    }

    /// <summary>The player's face texture changed (its face item): kept for the swaps.</summary>
    internal static void SetFace(Slot s, Look.FaceTexture face) { if (s != null) s.Face = face; }

    /// <summary>The player left: its references are let go (its nodes go with it, nothing is restored).</summary>
    internal void Remove(Slot s)
    {
        if (s == null || s.Gone) return;
        s.Gone = true;
        slots.Remove(s);
        byVisual.Remove(s.Visual.GetInstanceId());
        if (s.Player != null) { BakedPlayer.Unbind(s.Skel); KeepCopies(s); ReleaseRefs(s); s.Player.Leave(); s.Player = null; BoostMaterials.Swapped(s.Visual); }
    }

    static readonly StringName CopiesMeta = "posed_copies";

    /// <summary>The own material copies of a player that left stay until its nodes are gone: a mesh instance that is freed after
    /// its material is asked for it once more, and the engine logs an error for each.</summary>
    static void KeepCopies(Slot s)
    {
        if (s.Body == null || !GodotObject.IsInstanceValid(s.Visual)) return;
        using var kept = new Godot.Collections.Array();   // perf-ok: once per player that leaves
        foreach (var sv in s.Saved)
            foreach (var m in sv.OwnSources)
                if (s.Body.Own.TryGetValue(m, out var o) && o.Copy != null) kept.Add(o.Copy);
        if (kept.Count > 0) s.Visual.SetMeta(CopiesMeta, kept);
    }

    /// <summary>The player whose body <paramref name="n"/> is or is under goes back to the skeleton (an effect is about to
    /// change its materials).</summary>
    public static void Leave(Node n)
    {
        if (byVisual.Count == 0) return;
        for (int depth = 0; n != null && depth < 8; depth++, n = n.GetParent())
            if (byVisual.TryGetValue(n.GetInstanceId(), out var s)) { s.Owner.Unbake(s); return; }
    }

    void Begun(Slot s, string key, float blend)
    {
        s.BegunAt = AnimClock.Now;
        s.BegunBlend = blend;
        s.Key = key;
        if (s.Player == null) return;
        if (HasClip(s.Body, key, out _)) { s.MirrorDue = true; s.MirrorFade = blend; s.ResyncFrames = 2; }
        // a clip the pose module cannot play: the player blends from the posed clip's bone tracks, so the skeleton route
        // takes over before the player processes
        else Unbake(s);
    }

    public override void _Process(double delta)
    {
        long tp = System.Diagnostics.Stopwatch.GetTimestamp();
        AnimClock.Tick(delta);
        double now = AnimClock.Now;
        foreach (var b in bodies) if (b != null) Take(b);
        int baked = 0, swaps = 0;
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        for (int i = slots.Count - 1; i >= 0; i--)
        {
            var s = slots[i];
            if (!GodotObject.IsInstanceValid(s.Visual) || !GodotObject.IsInstanceValid(s.Pc.Anim)) { Remove(s); continue; }
            if (s.Player != null)
            {
                Follow(s, now);
                if (s.Player != null) baked++;
                continue;
            }
            if (s.Pc.StunPausedNow) { s.BegunAt += delta; continue; }   // its blend waits too (Quiet)
            if (swaps >= SwapsPerFrame || now < s.RetryAt) continue;
            // one swap a frame at least; a further one only while the frame's swaps so far took under SwapBudgetMs, so a
            // swap over the budget is the frame's last (the census's swap_steps and swap_worst show a swap's cost)
            if (swaps > 0 && System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds > SwapBudgetMs) continue;
            if (!BodyOf(s.Gender, out var body) || !body.Ready) continue;
            if (!Quiet(s, now)) continue;
            swaps++;
            long a0 = GC.GetAllocatedBytesForCurrentThread();
            if (BakeIn(s, body, now)) baked++;
            else { Retries++; RetryBytes += GC.GetAllocatedBytesForCurrentThread() - a0; }
        }
        PosedNow = baked;
        PosedFrames += baked;
        SkeletonFrames += slots.Count - baked;
        // the route's own main-thread time a frame
        double ms = System.Diagnostics.Stopwatch.GetElapsedTime(tp).TotalMilliseconds;
        ProcessMs += ms; ProcessFrames++;
        QueueCheck();
        if (ms > MaxProcessMs) MaxProcessMs = ms;
    }

    bool Quiet(Slot s, double now)
    {
        float speed = Math.Max(Math.Abs((float)s.Pc.AnimState.Speed), 0.05f);
        return now - s.BegunAt >= Math.Max(0.15, s.BegunBlend / speed + 0.1);
    }

    /// <summary>A posed player's frame: the clip's clock state, its AnimationPlayer followed, the hung bones set.</summary>
    void Follow(Slot s, double now)
    {
        // a paused body stands, also in the middle of a blend; what it was given meanwhile starts with the resume
        bool paused = s.Pc.StunPausedNow;
        s.Player.Pause(paused, now);
        if (!paused && !Mirrored(s, now)) return;
        var at = s.Visual.GlobalTransform;
        s.Player.Place(at.Origin, at.Basis.Column0.Length());
        if (s.Skel.GetChildCount() != s.SkelChildren && !ScanAttachments(s)) { Unbake(s); return; }
        for (int k = 0; k < s.Atts.Count; k++)
        {
            var (att, bone) = s.Atts[k];
            if (!GodotObject.IsInstanceValid(att)) { s.SkelChildren = -1; continue; }
            att.Transform = s.Player.BoneGlobal(bone, now);
        }
    }

    /// <summary>The pose takes over what changed on the AnimationPlayer; false when it cannot (the body is on the skeleton again).</summary>
    bool Mirrored(Slot s, double now)
    {
        var at = s.Pc.AnimState;
        float speed = (float)at.Speed;
        if (s.MirrorDue || speed != s.SeenSpeed || (s.ResyncFrames > 0 && --s.ResyncFrames == 0) || now >= s.NextResync)
        {
            float fade = s.MirrorDue ? s.MirrorFade : 0f;
            s.MirrorDue = false;
            if (!MirrorNow(s, at, now, fade)) { Unbake(s); return false; }
        }
        return true;
    }

    /// <summary>The pose takes the AnimationPlayer's clip, position, speed and play state; a blend of
    /// <paramref name="blend"/> seconds of the player's (its SpeedScale's time) into a new clip. False when the player
    /// is on a clip the engine lacks or has none. During a BLEND's hold the source fading out plays on at its speed
    /// (<see cref="BakedPlayer.Mirror"/>'s held), as the skeleton route's blend list plays it.</summary>
    bool MirrorNow(Slot s, in PlayerState at, double now, float blend)
    {
        var p = s.Pc.Anim;
        string key = s.Key ??= p.AssignedAnimation;
        if (string.IsNullOrEmpty(key) || !HasClip(s.Body, key, out int seq)) return false;
        int loop = s.Body.LoopOf[seq];
        if (loop == -2)
        {
            var a = s.Body.Free.GetAnimation(key);
            s.Body.LoopOf[seq] = loop = a == null ? AnimBake.LoopHold : a.LoopMode switch
            {
                Godot.Animation.LoopModeEnum.Linear => AnimBake.LoopRepeat,
                Godot.Animation.LoopModeEnum.Pingpong => AnimBake.LoopPingPong,
                _ => AnimBake.LoopHold,
            };
        }
        if (!s.Player.Follow(p, at, seq, loop, ref s.SeenSpeed, now, blend)) return false;
        s.NextResync = now + ResyncEvery;
        return true;
    }

    // ---- the swaps ----

    // a swap's lists, reused (a refused swap retries every 0.1-5 s per player)
    readonly List<MeshInstance3D> meshes = new();
    readonly List<(MeshInstance3D Mi, Piece Piece, int Entry)> planScratch = new();
    NativePoses.EntryDesc[] entryScratch = new NativePoses.EntryDesc[512];

    bool BakeIn(Slot s, Body body, double now)
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp(), tl = t0;
        string why = Blocked(s, body, meshes);
        Lap(0, ref tl);
        if (why != null)
        {
            Refuse(why);
            s.RetryAt = now + 0.5;
            return false;
        }
        // the meshes the body draws (its own and its items', and their glow twins, as Blocked collected them), each in its posed
        // form, and the bones and binds of each one's skin
        var plan = planScratch;
        plan.Clear();
        bool pending = false;
        int entries = 0;
        foreach (var mi in meshes)
        {
            if (mi.Skin == null) continue;   // a rigid mesh (on a bone attachment, set from the pose each frame)
            // on the skeleton, or a mesh's shadow-caster twin (ModelBuilder.Attached: its child, the same mesh and skin)
            if (mi.GetParent() != s.Skel && !(mi.GetParent() is MeshInstance3D pm && pm.GetParent() == s.Skel && pm.Mesh == mi.Mesh && pm.Skin == mi.Skin))
            { Refuse("skinned mesh off the skeleton"); s.RetryAt = now + 5; return false; }
            var c = PieceOf(body, mi);
            if (c.Refused != null) { Refuse(c.Refused); ItemsRefused++; s.RetryAt = now + 5; return false; }
            if (c.Mesh == null) { pending = true; continue; }   // a worker makes it: the other meshes start theirs, then a retry
            // a mesh drawn twice (a glow or shadow twin) needs its table once
            int from = -1;
            for (int k = plan.Count - 1; k >= 0 && from < 0; k--) if (plan[k].Mi.Skin == mi.Skin && plan[k].Piece == c) from = plan[k].Entry;
            if (from < 0 && !Table(body, mi, c, from = entries, ref entries)) { Refuse(c.Refused); ItemsRefused++; s.RetryAt = now + 5; return false; }
            plan.Add((mi, c, from));
        }
        if (pending) { ItemsWaited++; s.RetryAt = now + 0.05; return false; }
        if (plan.Count == 0) { s.RetryAt = now + 5; return false; }
        Lap(1, ref tl);
        // every material each mesh draws has a posed form
        foreach (var (mi, _, _) in plan)
        {
            if (mi.MaterialOverride != null && !OwnFormOk(body, mi.MaterialOverride)) { Refuse("override material"); s.RetryAt = now + 5; return false; }
            for (int k = 0; k < mi.GetSurfaceOverrideMaterialCount(); k++)
                if (mi.GetSurfaceOverrideMaterial(k) is { } so && !OwnFormOk(body, so)) { Refuse("surface override material"); s.RetryAt = now + 5; return false; }
        }
        if (!ScanAttachments(s)) { Refuse("skinned mesh on a bone"); s.RetryAt = now + 5; return false; }
        if (NativePoses.Slot.Of(body.Bake.Live, entryScratch.AsSpan(0, entries)) is not { } place) { Refuse("no place in the pose texture"); s.RetryAt = now + 5; return false; }
        Lap(2, ref tl);

        s.Face?.Release();
        Lap(3, ref tl);
        var rids = new Rid[plan.Count];
        var parts = new BakedPlayer.Part[plan.Count];
        s.Saved.Clear();
        if (s.SkelPaths.Count > 4 * plan.Count) s.SkelPaths.Clear();   // the meshes of looks the player no longer wears
        for (int j = 0; j < plan.Count; j++)
        {
            var (mi, c, from) = plan[j];
            if (!s.SkelPaths.TryGetValue(mi, out var skelPath)) s.SkelPaths[mi] = skelPath = mi.Skeleton;
            var sv = new Saved
            {
                Mi = mi, Piece = c, Mesh = mi.Mesh, Skin = mi.Skin, Skeleton = skelPath, Aabb = mi.CustomAabb, Override = mi.MaterialOverride,
                Surfaces = new Material[mi.GetSurfaceOverrideMaterialCount()], HadFade = mi.HasMeta(NodeFade.Meta),
            };
            for (int k = 0; k < sv.Surfaces.Length; k++) sv.Surfaces[k] = mi.GetSurfaceOverrideMaterial(k);
            if (sv.HadFade) sv.Fade = mi.GetMeta(NodeFade.Meta);
            s.Saved.Add(sv);
            mi.Mesh = c.Mesh;
            ActorPick.MeshesSet++;
            mi.Skin = null;
            mi.Skeleton = NoSkeleton;
            c.Users++;
            if (sv.Override != null) mi.MaterialOverride = OwnRef(body, sv, sv.Override);
            for (int k = 0; k < sv.Surfaces.Length; k++)
                if (sv.Surfaces[k] is { } so) mi.SetSurfaceOverrideMaterial(k, OwnRef(body, sv, so));
            if (sv.HadFade && ModelBuilder.BakedForm(sv.Fade.As<Shader>()) is { } fade) mi.SetMeta(NodeFade.Meta, fade);
            rids[j] = mi.GetInstance();
            parts[j] = new BakedPlayer.Part(mi, place.CodeAt(from), c.Box);
        }
        BoostMaterials.Swapped(s.Visual);   // a colour boost writes the posed copies now
        Lap(4, ref tl);
        var p = s.Pc.Anim;
        p.RemoveAnimationLibrary(DefaultLib);
        p.AddAnimationLibrary(DefaultLib, body.Free);
        Lap(5, ref tl);
        s.Player = new BakedPlayer(body.Bake, rids, place, parts);
        foreach (var sv in s.Saved)
        {
            BakedPlayer.Owners.AddOrUpdate(sv.Mi, s.Player);
            CharacterAlphaSort.Rebox(sv.Mi);
        }
        s.Player.Bind(s.Skel);
        s.Body = body;
        Lap(6, ref tl);
        if (s.Left.Of == body.Bake) s.Player.Stand(s.Left.Poses);
        var clock = s.Pc.AnimState;
        s.SeenSpeed = (float)clock.Speed;
        if (!MirrorNow(s, clock, AnimClock.Now, 0f)) { Unbake(s); return false; }
        Lap(7, ref tl);
        s.Face?.Restore();
        Lap(8, ref tl);
        s.SkelChildren = -1;
        ScanAttachments(s);
        for (int k = 0; k < s.Atts.Count; k++) s.Atts[k].Att.Transform = s.Player.BoneGlobal(s.Atts[k].Bone, now);
        Lap(9, ref tl);
        SwapsIn++;
        double ms = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        SwapMs += ms;
        if (ms > MaxSwapMs) MaxSwapMs = ms;
        return true;
    }

    static bool OwnFormOk(Body body, Material m)
    {
        if (body.Own.ContainsKey(m)) return true;
        if (m is not ShaderMaterial sm) return false;
        return ModelBuilder.IsBakedForm(sm.Shader) || ModelBuilder.BakedForm(sm.Shader) != null;
    }

    /// <summary>Why the player cannot go onto the poses now (null when it can); <paramref name="meshes"/> gets the meshes
    /// the body draws once the clip checks pass.</summary>
    string Blocked(Slot s, Body body, List<MeshInstance3D> meshes)
    {
        meshes.Clear();
        var pc = s.Pc;
        if (pc.HitFlashMaterials.Count > 0) return "hit flash";
        if (pc.DyeCycles is { Count: > 0 }) return "dye cycle";
        // the AnimationPlayer's clip, read once per swap: the pose follows the plays after it (Begun)
        string key = s.Key = pc.Anim.AssignedAnimation;
        if (string.IsNullOrEmpty(key)) return "no clip";
        if (!HasClip(body, key, out _)) return "clip not read";
        AnimBake.Collect(s.Skel, meshes);
        foreach (var mi in meshes)
        {
            if (NodeFade.Active(mi)) return "fading";
            if (ChaosLayers.Top(mi) != null) return "chaos light";
            if (TextureOverrideEffect.Touches(mi)) return "texture override";
        }
        return null;
    }

    /// <summary>The posed form's copy of an instance material (counted per source).</summary>
    static Material OwnRef(Body body, Saved sv, Material m)
    {
        if (!body.Own.TryGetValue(m, out var o))
        {
            var copy = body.Bake.BakedCopyOwn(m);
            if (copy == null) return m;
            body.Own[m] = o = new OwnCopy { Copy = copy };
        }
        o.Refs++;
        sv.OwnSources.Add(m);
        return o.Copy;
    }

    /// <summary>Back to the skeleton: the meshes, skins and materials as they were, the body's own library.</summary>
    void Unbake(Slot s)
    {
        if (s.Player == null) return;
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        BakedPlayer.Pose(s.Skel);   // the skeleton at the pose drawn, for what the skeleton route reads before its first process
        s.Face?.Release();
        // a fade running on the posed materials ends here and is made again on the restored ones
        // the factor from a mesh that holds it: a mesh the fade inherits on, or one hidden at its start (its cast only
        // taken), holds none, so when no posed mesh does it is read from the player's other meshes (a worn rigid item fading
        // with them), and the restore puts it back the same frame; a fade no mesh holds a factor of is put on again at 0
        // (an inherited one draws nothing below 1 alike)
        bool fading = false;
        float? alpha = null;
        foreach (var sv in s.Saved)
        {
            if (!GodotObject.IsInstanceValid(sv.Mi) || !NodeFade.Active(sv.Mi)) continue;
            fading = true;
            if ((alpha = NodeFade.AlphaOf(sv.Mi)) != null) break;
        }
        if (fading) { alpha ??= NodeFade.AlphaUnder(s.Visual) ?? 0f; NodeFade.Set(s.Visual, 1f, true); }
        foreach (var sv in s.Saved)
        {
            var mi = sv.Mi;
            if (!GodotObject.IsInstanceValid(mi)) continue;
            BakedPlayer.Owners.Remove(mi);
            mi.Mesh = sv.Mesh;
            ActorPick.MeshesSet++;
            mi.Skin = sv.Skin;
            mi.Skeleton = sv.Skeleton;
            mi.CustomAabb = sv.Aabb;
            CharacterAlphaSort.Rebox(mi);
            mi.MaterialOverride = sv.Override;
            for (int k = 0; k < sv.Surfaces.Length && k < mi.GetSurfaceOverrideMaterialCount(); k++) mi.SetSurfaceOverrideMaterial(k, sv.Surfaces[k]);
            if (sv.HadFade) mi.SetMeta(NodeFade.Meta, sv.Fade);
        }
        BakedPlayer.Unbind(s.Skel);
        var p = s.Pc.Anim;
        if (GodotObject.IsInstanceValid(p) && BodyOf(s.Gender, out var b))
        {
            p.RemoveAnimationLibrary(DefaultLib);
            p.AddAnimationLibrary(DefaultLib, b.Lib);
        }
        if (alpha is { } al && al < 1f) NodeFade.Set(s.Visual, al, false);
        s.Face?.Restore();
        ReleaseRefs(s);
        BoostMaterials.Swapped(s.Visual);   // the posed copies went (freed when no body uses them): a colour boost gathers again
        s.Left = (s.Player.Bake, s.Player.Left(AnimClock.Now));
        s.Player.Leave();
        s.Player = null;
        s.Atts.Clear();
        s.SkelChildren = -1;
        s.RetryAt = AnimClock.Now + 0.5;
        SwapsOut++;
        SwapMs += System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
    }

    void ReleaseRefs(Slot s)
    {
        var body = s.Body;
        if (body == null) return;
        foreach (var sv in s.Saved)
        {
            if (sv.Piece != null) sv.Piece.Users--;
            foreach (var m in sv.OwnSources)
                if (body.Own.TryGetValue(m, out var o) && --o.Refs <= 0)
                {
                    if (o.Copy != m) o.Copy.Dispose();
                    body.Own.Remove(m);
                }
        }
        s.Saved.Clear();
        s.Body = null;
        Prune(body);
    }

    /// <summary>The bones hung on the skeleton (a weapon's, an effect's attachment); false when one holds a skinned mesh.</summary>
    static bool ScanAttachments(Slot s)
    {
        s.Atts.Clear();
        int n = s.Skel.GetChildCount();
        s.SkelChildren = n;
        for (int i = 0; i < n; i++)
        {
            var c = s.Skel.GetChild(i);
            if (c is BoneAttachment3D att && !att.UseExternalSkeleton && !att.OverridePose)
            {
                int bone = att.BoneIdx >= 0 ? att.BoneIdx : s.Skel.FindBone(att.BoneName);
                if (bone < 0 || !s.Player?.CanPoseBone(bone) == true) continue;
                if (HasSkinned(att)) return false;
                s.Atts.Add((att, bone));
            }
            else if (c is MeshInstance3D mi && mi.Skin != null && s.Player != null && !BakedPlayer.Owners.TryGetValue(mi, out _))
                return false;   // a skinned mesh added while posed (a new item): the skeleton route draws it
        }
        return true;
    }

    static bool HasSkinned(Node n)
    {
        for (int i = 0; i < n.GetChildCount(); i++)
        {
            var c = n.GetChild(i);
            if (c is Skeleton3D) continue;
            if (c is MeshInstance3D mi && mi.Skin != null) return true;
            if (HasSkinned(c)) return true;
        }
        return false;
    }

    // ---- the worn meshes ----

    /// <summary>
    /// <paramref name="mi"/>'s mesh in the form the pose shader draws: the same vertices, whose joints are places in its own skin's list,
    /// with the material's posed form. One per mesh, for everyone who wears it; a worker makes it (its mesh null meanwhile).
    /// </summary>
    static Piece PieceOf(Body body, MeshInstance3D mi)
    {
        if (mi.Mesh is not ArrayMesh src) return new Piece { Refused = "not an array mesh" };
        if (!mi.Transform.IsEqualApprox(Transform3D.Identity)) return new Piece { Refused = "mesh offset" };
        if (!body.Pieces.TryGetValue(src, out var c)) body.Pieces[src] = c = Start(src);
        if (c.Work is not { IsCompleted: true }) return c;
        var made = c.Work.IsCompletedSuccessfully ? c.Work.Result : null;
        c.Work = null;
        if (made == null) { c.Refused = "mesh not made"; return c; }
        if (src.SurfaceGetMaterial(0) is { } mat)
        {
            if (body.Bake.BakedCopy(mat) is not { } posed) { c.Refused = "no posed material form"; made.Dispose(); return c; }
            made.SurfaceSetMaterial(0, posed);
        }
        c.Mesh = made;
        ActorPick.Register(made, c.Source);
        ItemsMade++;
        return c;
    }

    const long CustomMask = (long)(Mesh.ArrayFormat.FormatCustom0 | Mesh.ArrayFormat.FormatCustom1 | Mesh.ArrayFormat.FormatCustom2 | Mesh.ArrayFormat.FormatCustom3);

    static Piece Start(ArrayMesh src)
    {
        var c = new Piece();
        if (!ModelBuilder.SourceOf(src, out var m)) { c.Refused = "mesh with no model source"; return c; }
        if (!m.Skinned) { c.Refused = "unskinned model mesh"; return c; }
        c.Source = m;
        if (src.GetBlendShapeCount() > 0) { c.Refused = "blend shapes"; return c; }
        if (src.GetSurfaceCount() != 1) { c.Refused = "surface count"; return c; }
        long fmt = (long)src.SurfaceGetFormat(0);
        if ((fmt & CustomMask) != 0) { c.Refused = "custom vertex format"; return c; }
        if ((fmt & (long)Mesh.ArrayFormat.FlagUse8BoneWeights) != 0) { c.Refused = "8 bone weights"; return c; }
        c.Work = Task.Run(() => MakeMesh(m));
        return c;
    }

    /// <summary>The mesh of <paramref name="m"/> with its joints as the skin's list numbers them (worker thread).</summary>
    static ArrayMesh MakeMesh(ModelMesh m)
    {
        if (!EngineCalls.Enter()) return null;
        try
        {
            bool uv2 = ModelBuilder.DetailOnUv2(m);
            if (NativeMeshes.On && NativeMeshes.Make(m, NativeMeshes.JointMapOf(m, null), uv2, shared: true) is { } read) return read;
            var arrays = ModelBuilder.MeshArrays(m, out ulong format, uv2: uv2);
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, null, null, (Mesh.ArrayFormat)(format | DrawTables.MeshFlag));
            arrays.Dispose();
            return mesh;
        }
        finally { EngineCalls.Leave(); }
    }

    /// <summary>The bones and binds of <paramref name="mi"/>'s skin into the player's table from entry <paramref name="from"/> on, and
    /// where the next one may start. False with the piece's reason when a bind is not one the engine takes.</summary>
    bool Table(Body body, MeshInstance3D mi, Piece c, int from, ref int next)
    {
        var skin = mi.Skin;
        int n = skin.GetBindCount(), end = NativePoses.TableEnd(from + n), bones = body.Bake.Data.Bones.Count;
        while (entryScratch.Length < end) Array.Resize(ref entryScratch, entryScratch.Length * 2);
        bool boxed = c.Box.Size != default;
        var at = boxed ? default : mi.Mesh.GetAabb();
        for (int k = 0; k < n; k++)
        {
            int bone = skin.GetBindBone(k);
            if (bone < 0) bone = s_FindBone(mi, skin.GetBindName(k));
            if (bone < 0 || bone >= bones) { c.Refused = "bone not in the body"; return false; }
            var bind = skin.GetBindPose(k);
            if (!AnimBake.EntryOf(bone, bind, out entryScratch[from + k])) { c.Refused = "bind not a rotation and uniform scale"; return false; }
            if (boxed) continue;
            var box = body.Bake.RestOf(bone) * bind * at;
            if (box.IsFinite()) c.Box = c.Box.Size == default ? box : c.Box.Merge(box);
        }
        for (int k = from + n; k < end; k++) entryScratch[k] = new NativePoses.EntryDesc { Bone = -1 };
        next = end;
        return true;
    }

    static int s_FindBone(MeshInstance3D mi, StringName name) => mi.GetParent() is Skeleton3D sk ? sk.FindBone(name) : -1;

    /// <summary>Lets go of the meshes nobody wears any more once many are kept.</summary>
    static void Prune(Body body)
    {
        if (body.Pieces.Count <= PiecesKept) return;
        List<Mesh> gone = null;
        foreach (var (mesh, c) in body.Pieces) if (c.Users == 0 && c.Work == null) (gone ??= new()).Add(mesh);
        if (gone == null || gone.Count < PiecesKept / 4) return;
        foreach (var mesh in gone) { Drop(body.Pieces[mesh]); body.Pieces.Remove(mesh); }
    }

    static void Drop(Piece c)
    {
        c.Mesh?.Dispose();
        c.Work?.ContinueWith(static t => { if (t.IsCompletedSuccessfully && t.Result is { } m) lock (EngineCalls.Gate) if (!EngineCalls.Closed) m.Dispose(); }, TaskScheduler.Default);
        c.Mesh = null;
        c.Work = null;
    }

    public override void _ExitTree()
    {
        foreach (var s in slots.ToArray()) Remove(s);
        foreach (var b in bodies)
        {
            if (b == null) continue;
            if (GodotObject.IsInstanceValid(b.Lib)) b.Lib.AnimationAdded -= b.Added;
            foreach (var p in b.Pieces.Values) Drop(p);
            foreach (var o in b.Own.Values) o.Copy?.Dispose();
            // a body still being made: what its worker hands back is let go when it ends
            b.Work.ContinueWith(static t =>
            {
                if (t.IsCompletedSuccessfully && t.Result is { } r) lock (EngineCalls.Gate) if (!EngineCalls.Closed) r.Release();
            }, TaskScheduler.Default);
            b.Free.Dispose();
            foreach (var a in b.PoseFree) a.Dispose();
        }
        Array.Clear(bodies);
    }
}
