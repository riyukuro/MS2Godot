using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Godot;
using Ms2.Formats.Model;

namespace Ms2Godot;

/// <summary>
/// Clips an AnimationPlayer plays from the keys of the client's file: the engine's ms2_pose module is the source of the clip's
/// bone tracks (class MS2PoseServer, get_clip_api), and the mixer has each bone evaluated from the file's own keys at the very time
/// it stands at. Nothing is sampled and no key is copied into the clip. Reading a file makes no engine object: a worker may do it.
/// </summary>
public static unsafe class NativeClips
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct Controller { public int Bone, Interpolator; public double Offset, Scale, Begin, End, Limit; public int Loop, Pad; }
    [StructLayout(LayoutKind.Sequential)]
    struct Api
    {
        public int Version, ControllerSize;
        public delegate* unmanaged<NativePoses.BoneDesc*, int, byte*, byte*, nint> TargetsCreate;
        public delegate* unmanaged<nint, void> TargetsFree;
        public delegate* unmanaged<nint, byte*, byte*, long, byte*, NativePoses.ClipInfo*, byte*, int, nint> Load;
        public delegate* unmanaged<nint, byte*, long, Controller*, int, NativePoses.ClipInfo*, byte*, int, nint> LoadControllers;
        public delegate* unmanaged<nint, ulong, int> Add;
        public delegate* unmanaged<nint, void> Free;
    }

    const int Version = 1;
    static readonly Lazy<(nint Api, string Fault)> look = new(Look);
    static nint Core => look.Value.Api;

    /// <summary>Why this engine cannot play the client's keyframe files, null when it can. The game's start reads it first, on the main
    /// thread (<see cref="EngineNeeds"/>).</summary>
    public static string Fault => look.Value.Fault;

    static readonly StringName Class = "MS2PoseServer", GetApi = "get_clip_api";

    static (nint, string) Look()
    {
        if (!ClassDB.ClassExists(Class) || !ClassDB.ClassHasMethod(Class, GetApi)) return (0, "this engine build cannot play the client's keyframe files");
        var a = (Api*)(nint)ClassDB.ClassCallStatic(Class, GetApi).AsInt64();
        if (a->Version == Version && a->ControllerSize == sizeof(Controller)) return ((nint)a, null);
        return (0, $"this engine build plays keyframe files by another interface (version {a->Version}, a controller of {a->ControllerSize} bytes; the game's {Version}, {sizeof(Controller)})");
    }

    /// <summary>A scene node a model's own controllers move: a rigid mesh, or a node such a mesh hangs from. <paramref name="Name"/>:
    /// the controllers' target; several nodes may follow one.</summary>
    public readonly record struct Node(string Name, string Path, Xform Rest);

    /// <summary>The engine's side of a <see cref="Targets"/>. An object of its own, as what a finalizable object refers to outlives
    /// it by a collection: the targets refer to the whole model.</summary>
    sealed class Handle(nint at)
    {
        public readonly nint At = at;
        ~Handle() => ((Api*)Core)->TargetsFree(At);
        /// <summary>No read of these targets runs or comes.</summary>
        public void Free() { GC.SuppressFinalize(this); ((Api*)Core)->TargetsFree(At); }
    }

    /// <summary>What the clips of one model can move, in the engine: its bones, then <see cref="Node"/>s.</summary>
    sealed class Targets
    {
        readonly Handle engine;
        readonly ModelData md;
        readonly Dictionary<string, List<int>> more;
        readonly int count;

        public Targets(ModelData md, IReadOnlyList<Node> nodes)
        {
            this.md = md;
            int nb = md?.Bones.Count ?? 0;
            count = nb + (nodes?.Count ?? 0);
            var bones = new NativePoses.BoneDesc[count];
            var names = new MemoryStream();
            var paths = new MemoryStream();
            void Put(int i, int parent, string name, string path, Xform rest)
            {
                ref var b = ref bones[i];
                b.Parent = parent;
                b.Driven = 1;
                var g = ModelBuilder.ToGodot(rest);
                var q = g.Basis.Orthonormalized().GetRotationQuaternion();
                for (int k = 0; k < 3; k++) b.P[k] = b.RestP[k] = g.Origin[k];
                for (int k = 0; k < 4; k++) b.Q[k] = b.RestQ[k] = q[k];
                b.S = (float)rest.S;
                names.Write(Encoding.Latin1.GetBytes(name ?? "")); names.WriteByte(0);
                paths.Write(Encoding.UTF8.GetBytes(path)); paths.WriteByte(0);
            }
            for (int i = 0; i < nb; i++)
                Put(i, md.Bones[i].Parent, md.Bones[i].Name, $"{ModelBuilder.SkeletonName}:{md.Bones[i].SkeletonName}", md.Bones[i].Rest);
            for (int i = nb; i < count; i++)
            {
                var n = nodes[i - nb];
                Put(i, -1, n.Name, n.Path, n.Rest);
                more ??= new(StringComparer.Ordinal);
                if (!more.TryGetValue(n.Name, out var l)) more[n.Name] = l = new();
                l.Add(i);
            }
            fixed (NativePoses.BoneDesc* b = bones) fixed (byte* n = names.ToArray()) fixed (byte* p = paths.ToArray())
                engine = new(((Api*)Core)->TargetsCreate(b, count, n, p));
        }

        /// <summary>For targets one read asked for (a clip keeps none of them).</summary>
        public void Free() => engine.Free();

        public Clip Read(KfAnimation kf, out string why)
        {
            var a = (Api*)Core;
            var src = kf.Source;
            NativePoses.ClipInfo info;
            var err = stackalloc byte[160];
            err[0] = 0;
            nint c;
            fixed (byte* p = src.File)
                if (src.Controllers == null)
                {
                    var wanted = new byte[count];
                    foreach (var node in kf.Channels.Keys) if (md?.BoneIndex(node) is >= 0 and var i) wanted[i] = 1;
                    fixed (byte* w = wanted) fixed (byte* n = Encoding.Latin1.GetBytes((src.Sequence ?? "") + "\0"))
                        c = a->Load(engine.At, w, p, src.File.Length, n, &info, err, 160);
                }
                else
                {
                    var list = Controllers(kf, md, more);
                    fixed (Controller* l = CollectionsMarshal.AsSpan(list)) c = a->LoadControllers(engine.At, p, src.File.Length, l, list.Count, &info, err, 160);
                }
            GC.KeepAlive(engine);   // collected during the call, the targets could be freed under it
            why = c == 0 ? Marshal.PtrToStringUTF8((nint)err) : null;
            return c == 0 ? null : new Clip(c, info.Bytes);
        }
    }

    /// <summary>The transform controllers of a nif <paramref name="kf"/> is made of, each at the bone it moves (or at the
    /// <paramref name="more"/> targets of its name).</summary>
    internal static List<Controller> Controllers(KfAnimation kf, ModelData md, Dictionary<string, List<int>> more = null)
    {
        var list = new List<Controller>(kf.Source.Controllers.Count);
        foreach (var (node, k) in kf.Source.Controllers)
        {
            if (!kf.Channels.ContainsKey(node)) continue;
            var c = new Controller
            {
                Interpolator = k.Interpolator, Offset = k.Offset, Scale = k.Scale, Begin = k.Begin, End = k.End, Limit = k.Limit,
                Loop = k.Cycle < 0 ? -1 : ClipCache.LoopMode(k.Cycle) switch { Animation.LoopModeEnum.Linear => 0, Animation.LoopModeEnum.Pingpong => 2, _ => 1 },
            };
            if (md?.BoneIndex(node) is >= 0 and var i) list.Add(c with { Bone = i });
            else if (more != null && more.TryGetValue(node, out var l)) foreach (int n in l) list.Add(c with { Bone = n });
        }
        return list;
    }

    /// <summary>A sequence's keys as the engine holds them, for the clip of one Animation or of several.</summary>
    public sealed class Clip : IDisposable
    {
        nint at;
        public readonly long Bytes;
        internal Clip(nint at, long bytes) { this.at = at; Bytes = bytes; }
        ~Clip() => Free();
        public void Dispose() { Free(); GC.SuppressFinalize(this); }
        /// <summary>Not disposed yet, for checks.</summary>
        internal bool Held => at != 0;
        void Free() { if (at != 0) ((Api*)Core)->Free(at); at = 0; }

        /// <summary>A track for every bone's part the file has keys for, on <paramref name="anim"/>, which keeps the keys (main thread).</summary>
        public void AddTo(Animation anim)
        {
            if (((Api*)Core)->Add(at, anim.GetInstanceId()) < 0) GD.PushError("native clips: the animation has keys of another file");
            GC.KeepAlive(this);
        }
    }

    static readonly ConditionalWeakTable<ModelData, Targets> targets = new();

    /// <summary>The bone tracks of <paramref name="kf"/> on <paramref name="md"/> from the file's keys; null, with a warning, when the
    /// engine cannot read them; null for a clip that is from no file, and in an engine that has no such player
    /// (<see cref="Fault"/>, said at the start). Any thread. <paramref name="nodes"/>: the scene nodes a nif's own
    /// controllers move beside the bones; <paramref name="md"/> null: they are all it moves.</summary>
    public static Clip Read(KfAnimation kf, ModelData md, IReadOnlyList<Node> nodes = null)
    {
        if (kf.Source == null || Core == 0) return null;
        bool own = nodes is { Count: > 0 };
        var t = own ? new Targets(md, nodes) : targets.GetValue(md, m => new Targets(m, null));
        var c = t.Read(kf, out string why);
        if (own) t.Free();
        if (c == null) EngineCalls.Warn($"native clips: {kf.Name}: {why}");
        return c;
    }
}
