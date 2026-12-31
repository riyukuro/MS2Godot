using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;

namespace Ms2Godot;

public sealed partial class AnimBake
{
    /// <summary>The model in the engine; null for a refused one.</summary>
    internal NativePoses.Model Live;
    /// <summary>A part stays on the skeleton (a billboard or shimmer mesh on a bone): its bones are posed each frame.</summary>
    public bool PosesSkeleton;
    /// <summary>Counts the changes of <see cref="Bounds"/>: a clip read later can reach further.</summary>
    internal int BoundsStamp;
    float[] entryBoxes;
    readonly object liveGate = new();

    /// <summary>How many even times of a clip its bound is taken at (at most; one a frame of a short clip).</summary>
    const int BoundSamples = 24;

    /// <summary>The form of <paramref name="md"/>, whose sequences move what lies under <paramref name="root"/> (the kfm's model
    /// root); <see cref="Refused"/> when the model has no such form. No engine object is made: a worker may run it.</summary>
    /// <param name="meshes">off: the bodies of the model bring the tables and meshes of what they wear (<see cref="Net.RemotePoses"/>)</param>
    public static AnimBake MakeLive(ModelData md, string root, bool meshes = true)
    {
        var b = new AnimBake(md);
        try
        {
            b.LivePalette();
            if (b.Entries.Count == 0) { b.Refused = "no skinned or bone-hung mesh"; return b; }
            b.EntryBoxes();
            if (!b.BindForms()) return b;
        }
        catch (ArithmeticException e) { b.Refused = "a value that is not a number: " + e.Message; return b; }
        b.width = meshes ? NativePoses.RowWidth(b.Entries.Count) : NativePoses.BodyBlock;
        if (!meshes) b.rowsABlock = NativePoses.BodyRows;
        b.entryBoxes = new float[b.Entries.Count * 6];
        for (int e = 0; e < b.Entries.Count; e++)
        {
            Vector3 lo = b.EntryUsed[e] ? b.EntryMin[e] : Vector3.One, hi = b.EntryUsed[e] ? b.EntryMax[e] : -Vector3.One;
            for (int k = 0; k < 3; k++) { b.entryBoxes[e * 6 + k] = lo[k]; b.entryBoxes[e * 6 + 3 + k] = hi[k]; }
        }
        b.Live = b.EngineModel(root);
        if (meshes) b.MeshesOff();
        return b;
    }

    /// <summary>A palette entry of <paramref name="bone"/> with a skin's bind; false when the bind is not a rotation and uniform scale.</summary>
    internal static unsafe bool EntryOf(int bone, Transform3D bind, out NativePoses.EntryDesc e)
    {
        e = new NativePoses.EntryDesc { Bone = bone };
        float err = Similarity(bind, out var q, out float s);
        if (err < 0 || err > MaxSimilarityError) return false;
        for (int k = 0; k < 4; k++) e.Q[k] = q[k];
        for (int k = 0; k < 3; k++) e.P[k] = bind.Origin[k];
        e.S = s;
        return true;
    }

    Transform3D[] rests;

    /// <summary>Bone <paramref name="bone"/> in the model's space without a clip (main thread).</summary>
    internal Transform3D RestOf(int bone)
    {
        if (rests != null) return rests[bone];
        int nb = Data.Bones.Count;
        var pos = new Vector3[nb]; var rot = new Quaternion[nb]; var scale = new float[nb];
        ResetPose(Data, pos, rot, scale);
        var g = new Transform3D[nb];
        for (int b = 0; b < nb; b++)
        {
            var own = new NativePoses.Pose { Q = rot[b], T = pos[b], S = scale[b] }.Transform;
            g[b] = Data.Bones[b].Parent is >= 0 and var up && up < b ? g[up] * own : own;
        }
        rests = g;
        return g[bone];
    }

    /// <summary>The model's meshes for <see cref="ModelBuilder.Build(ModelData, string, Dictionary{ModelMesh, ArrayMesh})"/> to hang up before
    /// <see cref="Apply"/> gives each its own of <see cref="Meshes"/>: one face of no size with the mesh's material and the
    /// surface's kinds of arrays, so nothing of the skeleton's form is made; a mesh that stays on the skeleton joins with its own. Set by <see cref="FinishLive"/>.</summary>
    internal Dictionary<ModelMesh, ArrayMesh> StandIns;

    Material StandIn(ModelBuilder mb, ModelMesh m)
    {
        var made = mb.StandInMesh(m);
        (StandIns ??= new())[m] = made;
        return made.SurfaceGetMaterial(0);
    }

    /// <summary>The meshes whose arrays the engine holds (<see cref="NativeMeshes"/>), made here on the thread that read the model.</summary>
    void MeshesOff()
    {
        Meshes = new ArrayMesh[Data.Meshes.Count];
        if (!NativeMeshes.On) return;
        for (int i = 0; i < Meshes.Length; i++)
        {
            if (JointEntries(i) is not { } map || Data.Meshes[i].Geometry == null) continue;
            if (!EngineCalls.Enter()) return;
            try { Meshes[i] = ModelBuilder.InTurn((Mesh: Data.Meshes[i], Map: map), static of => NativeMeshes.Make(of.Mesh, of.Map, ModelBuilder.DetailOnUv2(of.Mesh), shared: true)); }
            finally { EngineCalls.Leave(); }
        }
    }

    /// <summary>Mesh <paramref name="i"/>'s palette entry by bone of the model (a rigid mesh: its one entry), null for one not covered.</summary>
    int[] JointEntries(int i) => MeshEntries[i] is not { } map ? null : Data.Meshes[i].Skinned ? NativeMeshes.JointMapOf(Data.Meshes[i], map) : map;

    /// <summary>The entries' boxes over the meshes whose arrays the engine holds; which those are, null for none.</summary>
    bool[] EngineBoxes(Vector3[] lo, Vector3[] hi, bool[] any)
    {
        if (!NativeMeshes.On) return null;
        var boxes = new float[lo.Length * 6];
        var some = new byte[lo.Length];
        var read = new bool[Data.Meshes.Count];
        for (int i = 0; i < read.Length; i++) read[i] = JointEntries(i) is { } map && NativeMeshes.Boxes(Data.Meshes[i], map, boxes, some);
        for (int e = 0; e < lo.Length; e++)
        {
            if (!(any[e] = some[e] != 0)) continue;
            lo[e] = new Vector3(boxes[e * 6], boxes[e * 6 + 1], boxes[e * 6 + 2]);
            hi[e] = new Vector3(boxes[e * 6 + 3], boxes[e * 6 + 4], boxes[e * 6 + 5]);
        }
        return read;
    }

    /// <summary>The palette of the model's meshes; one with no BAKED_SKIN form stays on the skeleton (<see cref="PosesSkeleton"/>).</summary>
    void LivePalette()
    {
        MeshEntries = new int[Data.Meshes.Count][];
        var index = new Dictionary<(int, Transform3D), int>();
        int EntryOf(int bone, Transform3D bind)
        {
            if (index.TryGetValue((bone, bind), out int e)) return e;
            Entries.Add((bone, bind));
            return index[(bone, bind)] = Entries.Count - 1;
        }
        for (int i = 0; i < Data.Meshes.Count; i++)
        {
            var m = Data.Meshes[i];
            if (!m.Skinned && m.ParentBone < 0) continue;
            if (m.Shimmer || m.Billboard >= 0) { PosesSkeleton = true; continue; }
            if (!m.Skinned) { MeshEntries[i] = new[] { EntryOf(m.ParentBone, ModelBuilder.ToGodot(m.Local)) }; continue; }
            var map = MeshEntries[i] = new int[ModelBuilder.SkinBindCount(Data, m)];
            for (int k = 0; k < map.Length; k++)
            {
                int bone = ModelBuilder.SkinBindBone(Data, m, k);
                map[k] = EntryOf(bone, ModelBuilder.BindOf(Data, m, bone));
            }
        }
    }

    unsafe NativePoses.Model EngineModel(string root)
    {
        int nb = Data.Bones.Count, ne = Entries.Count;
        var pos = new Vector3[nb]; var rot = new Quaternion[nb]; var scale = new float[nb];
        ResetPose(Data, pos, rot, scale);
        var bones = new NativePoses.BoneDesc[nb];
        var names = new MemoryStream();
        bool limits = Data.SequenceRootLimits(root);
        int top = limits ? Data.SequenceRootBone(root) : -1;
        for (int i = 0; i < nb; i++)
        {
            ref var b = ref bones[i];
            string name = Data.Bones[i].Name;
            b.Parent = Data.Bones[i].Parent;
            b.Driven = limits && Data.OutsideSequenceRoot(name, top) ? 0 : 1;
            for (int k = 0; k < 3; k++) b.P[k] = b.RestP[k] = pos[i][k];
            for (int k = 0; k < 4; k++) b.Q[k] = b.RestQ[k] = rot[i][k];
            b.S = scale[i];
            names.Write(Encoding.Latin1.GetBytes(name ?? ""));
            names.WriteByte(0);
        }
        var entries = new NativePoses.EntryDesc[ne];
        for (int e = 0; e < ne; e++)
        {
            ref var d = ref entries[e];
            d.Bone = Entries[e].Bone;
            for (int k = 0; k < 4; k++) d.Q[k] = bindQ[e][k];
            for (int k = 0; k < 3; k++) d.P[k] = bindT[e][k];
            d.S = bindS[e];
        }
        return new NativePoses.Model(bones, names.ToArray(), entries);
    }

    /// <summary>Adds the clip of sequence <paramref name="seqId"/> from its kf file (any thread; once per sequence). A body
    /// stands idle first: a part none of its clips has moved so far is where the first frame of Idle_A has it, or where the model does
    /// (what a clip leaves out later stays as the one before left it, <see cref="NativePoses.Slot.Hold(double, double)"/>).</summary>
    public void AddClip(int seqId, byte[] kf, string name)
    {
        if (Live == null) return;
        lock (liveGate)
        {
            if (Clips.ContainsKey(seqId)) return;
            nint at = Live.Read(kf, name, out var info, out string why);
            if (at == 0) { EngineCalls.Warn($"native poses: sequence {name}: {why}"); return; }
            var c = new Clip
            {
                SeqId = seqId, Native = at, Duration = (float)info.Duration, Loop = info.Loop,
            };
            Clips[seqId] = c;
            LiveBytes += info.Bytes;
            if (string.Equals(name, "Idle_A", StringComparison.OrdinalIgnoreCase)) Live.Fill(at);
            var box = Live.Bounds(at, entryBoxes, Math.Clamp((int)Math.Round(info.Duration * 30.0) + 1, 2, BoundSamples));
            // what a pose between two of those times can add, and never flat
            box = box.Grow(box.Size.Length() * 0.05f + 1f);
            Bounds = BoundsStamp == 0 ? box : Bounds.Merge(box);
            BoundsStamp++;
        }
    }

    /// <summary><see cref="Bounds"/> and their stamp together: a worker may be adding a clip.</summary>
    internal Aabb LiveBounds(out int stamp) { lock (liveGate) { stamp = BoundsStamp; return Bounds; } }

    /// <summary>The clips' bytes in the engine.</summary>
    public long LiveBytes { get; private set; }

    /// <summary>The nif's own controllers (<see cref="KfAnimation.FreeControllers"/>), which play beside every sequence.</summary>
    public void SetFree(KfAnimation kf)
    {
        if (Live == null || kf == null) return;
        if (kf.Source?.Controllers == null) { EngineCalls.Warn($"{kf.Name}: its controllers are of no file"); return; }
        var list = NativeClips.Controllers(kf, Data);
        if (list.Count > 0 && !Live.Free(kf.Source.File, CollectionsMarshal.AsSpan(list), kf.Duration, LoopOf(kf.Cycle), out string why))
            EngineCalls.Warn($"{kf.Name} controllers: {why}");
    }

    /// <summary>The clip of a sequence; a live model's clips may be added by a worker meanwhile.</summary>
    internal bool TryClip(int seqId, out Clip c)
    {
        if (Live == null) return Clips.TryGetValue(seqId, out c);
        lock (liveGate) return Clips.TryGetValue(seqId, out c);
    }

    /// <summary>The live model's meshes and materials (main thread, once).</summary>
    public bool FinishLive(ModelBuilder mb)
    {
        while (StepLive(mb)) { }
        return finished;
    }

    /// <summary>The live model's meshes and materials are there (<see cref="FinishLive"/>).</summary>
    internal bool LiveMade => finished;

    /// <summary>One mesh of <see cref="FinishLive"/>; false when none is left, or the model is refused.</summary>
    internal bool StepLive(ModelBuilder mb)
    {
        if (Live == null || Refused != null || finished) return false;
        if (Meshes == null) MeshesOff();
        if (meshArrays == null) PrepareMeshes();
        if (meshAt < Meshes.Length && !BuildMesh(mb, meshAt++)) return false;
        if (meshAt < Meshes.Length) return true;
        meshArrays = null;
        finished = true;
        return false;
    }
}
