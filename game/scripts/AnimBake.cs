using System;
using System.Collections.Generic;
using Godot;
using Ms2.Formats.Model;

namespace Ms2Godot;

/// <summary>
/// A model's character meshes drawn with no Skeleton3D pose or skin update per frame: the engine evaluates the client's own keys
/// (<see cref="NativePoses"/>) into a row of a pose texture, one row per body, and the BAKED_SKIN shader form
/// (ms2_bake_skin.gdshaderinc) moves the vertices by it. It is there as soon as the model is read; a clip is added from its kf's
/// bytes when it is read (<see cref="AddClip"/>). Each body's clip state is a <see cref="BakedPlayer"/>.
///
/// The palette (<see cref="Entries"/>): per skinned mesh one entry per skin bind (<see cref="ModelBuilder.SkinBindBone"/>,
/// <see cref="ModelBuilder.BindOf"/>), the same bone and bind shared; a rigid mesh hung on a bone has one entry, that bone
/// with the mesh's local transform as its bind, every vertex on it. A mesh on no bone, a shimmer mesh or a billboard is left as it is.
/// A model whose binds are not a rotation and a uniform scale is refused (<see cref="Refused"/>) and keeps the skeleton route.
/// </summary>
public sealed partial class AnimBake
{
    /// <summary>A sequence's clip: its duration and loop mode.</summary>
    public sealed class Clip
    {
        public int SeqId, Loop;
        public float Duration;
        /// <summary>The clip in the engine.</summary>
        internal nint Native;
    }

    /// <summary>The loop modes (<see cref="LoopOf"/>), as the engine's.</summary>
    public const int LoopRepeat = 0, LoopHold = 1, LoopPingPong = 2;
    /// <summary>The largest relative error of a skinning transform taken as a rotation and a uniform scale.</summary>
    const float MaxSimilarityError = 0.01f;

    public readonly ModelData Data;
    public readonly Dictionary<int, Clip> Clips = new();
    public readonly List<(int Bone, Transform3D Bind)> Entries = new();
    /// <summary>Per model mesh: its skin binds' palette entries (a rigid mesh: one), null for a mesh left as it is.</summary>
    public int[][] MeshEntries;
    /// <summary>Per model mesh: the mesh with palette joints and the BAKED_SKIN material, null for a mesh left as it is.</summary>
    public ArrayMesh[] Meshes;
    /// <summary>The box the meshes stay in over the clips read so far (<see cref="LiveBounds"/>).</summary>
    public Aabb Bounds;
    public string Refused;
    public float MaxError;
    /// <summary>Per palette entry: the box of its vertices (bind space), and whether any vertex is on it.</summary>
    public Vector3[] EntryMin, EntryMax;
    public bool[] EntryUsed;

    // the shader's bake_width and bake_block_rows
    int width, rowsABlock = NativePoses.RowsABlock;
    // each entry's bind as a rotation, a uniform scale and a translation
    Quaternion[] bindQ; float[] bindS; Vector3[] bindT;
    readonly Dictionary<Material, ShaderMaterial> bakedCopies = new();

    AnimBake(ModelData md) { Data = md; }

    /// <summary>A sequence's loop mode: its kf's cycle type, as every clip runs (<see cref="ClipCache.LoopMode"/>):
    /// 0 a loop, 1 back and forth, any other held on its last frame.</summary>
    public static int LoopOf(int kfCycle) => KfCycle.Of(kfCycle) switch
    {
        KfCycle.Run.Loop => LoopRepeat,
        KfCycle.Run.BackAndForth => LoopPingPong,
        _ => LoopHold,
    };

    /// <summary>The arrays of the meshes the engine did not make (<see cref="MeshesOff"/>): the model's with palette joints.</summary>
    void PrepareMeshes()
    {
        var arrays = new Godot.Collections.Array[Data.Meshes.Count];
        for (int i = 0; i < Data.Meshes.Count; i++)
        {
            var map = MeshEntries[i];
            if (map == null || Meshes[i] != null) continue;
            var m = Data.Meshes[i];
            var a = ModelBuilder.MeshArrays(m, out _, uv2: ModelBuilder.DetailOnUv2(m));
            int nv = m.Positions.Length / 3;
            var bones = new int[nv * 4];
            var weights = new float[nv * 4];
            if (m.Skinned)
            {
                var compact = ModelBuilder.JointMap(m)?.Compact ?? m.Joints;
                for (int k = 0; k < bones.Length; k++) { bones[k] = map[compact[k]]; weights[k] = m.Weights[k]; }
            }
            else
                for (int v = 0; v < nv; v++) { bones[v * 4] = map[0]; weights[v * 4] = 1f; }
            a[(int)Mesh.ArrayType.Bones] = bones;
            a[(int)Mesh.ArrayType.Weights] = weights;
            arrays[i] = a;
        }
        meshArrays = arrays;
    }

    Godot.Collections.Array[] meshArrays;

    bool finished;
    int meshAt;

    /// <summary>The skeleton's reset pose of each bone (<see cref="ModelBuilder.SetRests"/> then ResetBonePoses).</summary>
    static void ResetPose(ModelData md, Vector3[] pos, Quaternion[] rot, float[] scale)
    {
        for (int i = 0; i < md.Bones.Count; i++)
        {
            var rest = md.Bones[i].Rest;
            var x = ModelBuilder.ToGodot(rest.S == 0 ? rest with { S = 1 } : rest);
            pos[i] = x.Origin;
            rot[i] = x.Basis.GetRotationQuaternion();
            scale[i] = rest.S == 0 ? 0f : x.Basis.Scale.X;
        }
    }

    /// <summary>Each entry's bind as a rotation, a uniform scale and a translation; false (refused) when one is not.</summary>
    bool BindForms()
    {
        int ne = Entries.Count;
        var bq = bindQ = new Quaternion[ne]; var bs = bindS = new float[ne]; var bt = bindT = new Vector3[ne];
        for (int e = 0; e < ne; e++)
        {
            var bind = Entries[e].Bind;
            float err = Similarity(bind, out bq[e], out bs[e]);
            if (err < 0) { Refused = $"entry {e} (bone {Data.Bones[Entries[e].Bone].Name}): bind not finite or zero"; return false; }
            MaxError = Math.Max(MaxError, err);
            bt[e] = bind.Origin;
        }
        if (MaxError > MaxSimilarityError) { Refused = $"bind not a rotation and uniform scale (error {MaxError:G3})"; return false; }
        return true;
    }

    /// <summary><paramref name="x"/>'s basis as a rotation and a uniform scale (negative when mirrored); returns the relative
    /// error of that form, or -1 when it is not finite or zero.</summary>
    static float Similarity(Transform3D x, out Quaternion q, out float s)
    {
        var bx = x.Basis;
        s = (bx.X.Length() + bx.Y.Length() + bx.Z.Length()) / 3f;
        q = Quaternion.Identity;
        if (!float.IsFinite(s) || s <= 1e-6f) return -1;
        if (bx.Determinant() < 0) s = -s;
        q = new Basis(bx.X / s, bx.Y / s, bx.Z / s).GetRotationQuaternion().Normalized();
        var back = new Basis(q);
        return Math.Max((back.X * s - bx.X).Length(), Math.Max((back.Y * s - bx.Y).Length(), (back.Z * s - bx.Z).Length())) / Math.Abs(s);
    }

    /// <summary>Each entry's box: the bind-space bound of the vertices it moves.</summary>
    void EntryBoxes()
    {
        int ne = Entries.Count;
        var bmin = EntryMin = new Vector3[ne]; var bmax = EntryMax = new Vector3[ne]; var any = EntryUsed = new bool[ne];
        var read = EngineBoxes(bmin, bmax, any);
        for (int i = 0; i < Data.Meshes.Count; i++)
        {
            var map = MeshEntries[i];
            if (map == null || read != null && read[i]) continue;
            var m = Data.Meshes[i];
            var compact = m.Skinned ? ModelBuilder.JointMap(m)?.Compact ?? m.Joints : null;
            int nv = m.Positions.Length / 3;
            for (int v = 0; v < nv; v++)
            {
                var p = new Vector3(m.Positions[v * 3], m.Positions[v * 3 + 1], m.Positions[v * 3 + 2]);
                for (int j = 0; j < (m.Skinned ? 4 : 1); j++)
                {
                    if (m.Skinned && m.Weights[v * 4 + j] <= 0) continue;
                    int e = map[m.Skinned ? compact[v * 4 + j] : 0];
                    if (!any[e]) { bmin[e] = bmax[e] = p; any[e] = true; }
                    else { bmin[e] = bmin[e].Min(p); bmax[e] = bmax[e].Max(p); }
                }
            }
        }
    }

    /// <summary>Drops the references to the meshes and materials (a node still using them keeps them); the engine's model stays
    /// for the bodies still posed from it. A <see cref="FinishLive"/> after it starts again.</summary>
    public void Release()
    {
        foreach (var c in bakedCopies.Values) c.Dispose();
        bakedCopies.Clear();
        if (Meshes != null) foreach (var m in Meshes) m?.Dispose();
        Meshes = null;
        if (StandIns != null) foreach (var m in StandIns.Values) m.Dispose();
        StandIns = null;
        if (meshArrays != null) foreach (var a in meshArrays) a?.Dispose();
        meshArrays = null;
        meshAt = 0;
        finished = false;
    }

    /// <summary>Mesh <paramref name="i"/> with its material (none when it is left as it is). False when it refuses the model.</summary>
    bool BuildMesh(ModelBuilder mb, int i)
    {
        if (i >= Meshes.Length || Meshes[i] == null && meshArrays[i] == null) return true;
        var m = Data.Meshes[i];
        var mesh = Meshes[i];   // a worker made it already (MeshesOff)
        if (mesh == null)
        {
            // the custom formats BuildMesh gives a character mesh: none
            mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, meshArrays[i], null, null, (Mesh.ArrayFormat)DrawTables.MeshFlag);
            meshArrays[i].Dispose();   // the mesh holds its own copy of the arrays
            meshArrays[i] = null;
        }
        var baked = BakedCopy(StandIn(mb, m));
        if (baked == null)
        {
            // refused part-way: the meshes already made and the arrays not yet used are let go now (they
            // were dropped unreleased, kept by their wrappers until the collector ran)
            Refused = $"mesh {m.Name}: no character material";
            mesh.Dispose();
            Release();
            return false;
        }
        mesh.SurfaceSetMaterial(0, baked);
        mesh.CustomAabb = Bounds;
        Meshes[i] = mesh;
        ActorPick.Register(mesh, m);   // the hit pick reads the model mesh a posed mesh draws
        return true;
    }

    /// <summary>A copy of <paramref name="m"/> in the BAKED_SKIN form with the pose texture (one per source material);
    /// null when it is not a character or glow material.</summary>
    public ShaderMaterial BakedCopy(Material m)
    {
        if (m is not ShaderMaterial sm) return null;
        if (bakedCopies.TryGetValue(sm, out var c)) return c;
        if (ModelBuilder.IsBakedForm(sm.Shader)) return sm;
        c = NewBakedCopy(sm);
        return c == null ? null : bakedCopies[sm] = c;
    }

    /// <summary><see cref="BakedCopy"/> not kept here: a copy of one instance's own material (a dyed or tinted one),
    /// which the caller disposes when the instance goes back to its skeleton; <paramref name="m"/> itself when it is in a posed form
    /// already, null when it is not a character or glow material.</summary>
    public ShaderMaterial BakedCopyOwn(Material m)
    {
        if (m is not ShaderMaterial sm) return null;
        return ModelBuilder.IsBakedForm(sm.Shader) ? sm : NewBakedCopy(sm);
    }

    ShaderMaterial NewBakedCopy(ShaderMaterial sm)
    {
        var form = ModelBuilder.BakedForm(sm.Shader);
        if (form == null) return null;
        var c = MaterialCopy.Of(sm);
        c.Shader = form;
        ModelBuilder.InstanceMaterialMade(form, true);
        c.SetShaderParameter(ShaderParam.BakeTex, NativePoses.Texture);   // one Variant for every copy
        c.SetShaderParameter(ShaderParam.BakeWidth, width);
        c.SetShaderParameter(ShaderParam.BakeBlockRows, rowsABlock);
        return c;
    }

    static readonly NodePath NoSkeleton = new("");

    /// <summary>
    /// Puts a visual <see cref="ModelBuilder.Build"/> made of this model at its place <paramref name="place"/> in the engine's
    /// poses: each mesh covered and its glow and shadow twins draw the mesh of <see cref="Meshes"/> with the BAKED_SKIN materials,
    /// with no skin, under the skeleton node with no offset. A rigid mesh's bone attachment becomes a plain node of the same name
    /// (a sequence's alpha track keeps its path), so it no longer follows the skeleton; the shader moves its vertices by its bone,
    /// and its alpha sort bound follows that bone (<see cref="CharacterAlphaSort.Rebox(MeshInstance3D, Skeleton3D, int, Transform3D)"/>).
    /// The AnimationPlayer stays the clock of the instance (<see cref="BakedPlayer.Mirror"/>). Returns the instance's clip state.
    /// </summary>
    internal BakedPlayer Apply(Node3D root, NativePoses.Slot place)
    {
        var skel = root.GetNode<Skeleton3D>($"Model/{ModelBuilder.SkeletonName}");
        var all = new List<MeshInstance3D>();
        Collect(skel, all);
        var index = new Dictionary<Mesh, int>();
        foreach (var mi in all)
            if (mi.HasMeta(ModelBuilder.MeshIndexMeta) && mi.Mesh != null) index[mi.Mesh] = mi.GetMeta(ModelBuilder.MeshIndexMeta).AsInt32();
        var rids = new List<Rid>();
        var drawn = new List<MeshInstance3D>();
        var of = new List<ModelMesh>();
        foreach (var g in all)
        {
            if (g.Mesh == null || !index.TryGetValue(g.Mesh, out int i) || (uint)i >= (uint)Meshes.Length || Meshes[i] == null) continue;
            g.Mesh = Meshes[i];
            ActorPick.MeshesSet++;
            g.Skin = null;
            g.Skeleton = NoSkeleton;
            if (g.MaterialOverride != null) g.MaterialOverride = BakedCopy(g.MaterialOverride) ?? g.MaterialOverride;
            for (int s = 0; s < g.GetSurfaceOverrideMaterialCount(); s++)
                if (g.GetSurfaceOverrideMaterial(s) is { } o) g.SetSurfaceOverrideMaterial(s, BakedCopy(o) ?? o);
            if (g.HasMeta(NodeFade.Meta) && ModelBuilder.BakedForm(g.GetMeta(NodeFade.Meta).As<Shader>()) is { } fade) g.SetMeta(NodeFade.Meta, fade);
            if (g.GetParent() is BoneAttachment3D att && att.GetParent() == skel) Unhook(skel, att);
            g.Transform = Transform3D.Identity;
            g.CustomAabb = Bounds;
            rids.Add(g.GetInstance());
            drawn.Add(g);
            of.Add(Data.Meshes[i]);
        }
        var made = new BakedPlayer(this, rids.ToArray(), place, drawn);
        for (int k = 0; k < drawn.Count; k++)
        {
            var (g, m) = (drawn[k], of[k]);
            BakedPlayer.Owners.AddOrUpdate(g, made);
            // a rigid mesh is drawn at its bone times its transform under the bone (its entry, LivePalette); the skeleton's
            // bones are the model's in order (ModelBuilder.AddBones)
            if (!m.Skinned && m.ParentBone >= 0) CharacterAlphaSort.Rebox(g, skel, m.ParentBone, ModelBuilder.ToGodot(m.Local));
            else CharacterAlphaSort.Rebox(g);
        }
        return made;
    }

    /// <summary>Marks the BAKED_SKIN forms <see cref="Apply"/> would give <paramref name="root"/>'s meshes (their materials,
    /// overrides and fade forms) to be warmed with the load (<see cref="ModelBuilder.WantBakedForm"/>).</summary>
    public static void WantForms(Node3D root)
    {
        if (root.GetNodeOrNull<Skeleton3D>($"Model/{ModelBuilder.SkeletonName}") is not { } skel) return;
        var all = new List<MeshInstance3D>();
        Collect(skel, all);
        foreach (var g in all)
        {
            if (g.Mesh is { } mesh && mesh.GetSurfaceCount() > 0 && mesh.SurfaceGetMaterial(0) is ShaderMaterial own) ModelBuilder.WantBakedForm(own.Shader);
            if (g.MaterialOverride is ShaderMaterial o) ModelBuilder.WantBakedForm(o.Shader);
            for (int s = 0; s < g.GetSurfaceOverrideMaterialCount(); s++)
                if (g.GetSurfaceOverrideMaterial(s) is ShaderMaterial so) ModelBuilder.WantBakedForm(so.Shader);
            if (g.HasMeta(NodeFade.Meta)) ModelBuilder.WantBakedForm(g.GetMeta(NodeFade.Meta).As<Shader>());
            // a glow twin's fade draws the fade form of its posed copy (NodeFade.LinkGlow)
            if (g.HasMeta(NodeFade.Glow) && g.MaterialOverride is ShaderMaterial go)
                ModelBuilder.WantGlowFadeForm(ModelBuilder.GlowFadeForm(ModelBuilder.BakedForm(go.Shader), g.GetMeta(NodeFade.Glow).AsBool()));
        }
    }

    /// <summary>Puts a plain node of <paramref name="att"/>'s name, at the skeleton's origin, in its place with its children.</summary>
    static void Unhook(Skeleton3D skel, BoneAttachment3D att)
    {
        var plain = new Node3D { Name = att.Name };
        int at = att.GetIndex();
        skel.RemoveChild(att);
        while (att.GetChildCount() > 0)
        {
            var c = att.GetChild(0);
            att.RemoveChild(c);
            plain.AddChild(c);
        }
        skel.AddChild(plain);
        skel.MoveChild(plain, at);
        att.Free();
    }

    /// <summary>The model's own meshes under its skeleton. A node with a skeleton of its own hung there (a model-built effect
    /// on a bone or a dummy, there when a body takes this form after its build) is not the model's: its meshes carry their
    /// own model's mesh indices and stay as they are.</summary>
    internal static void Collect(Node n, List<MeshInstance3D> to)
    {
        for (int i = 0; i < n.GetChildCount(); i++)
        {
            var c = n.GetChild(i);
            if (c is Skeleton3D) continue;
            if (c is MeshInstance3D mi) to.Add(mi);
            Collect(c, to);
        }
    }

}

/// <summary>The clock the bodies the engine poses play on, set once per frame.</summary>
public static class AnimClock
{
    /// <summary>Seconds since the start.</summary>
    public static double Now { get; private set; }

    public static void Advance(double dt) => Set(Now + dt);

    static ulong ticked = ulong.MaxValue;
    /// <summary>The frame's step, once per process frame however many layers call it (the players' delta).</summary>
    public static void Tick(double dt)
    {
        ulong f = Engine.GetProcessFrames();
        if (f == ticked) return;
        ticked = f;
        Advance(dt);
    }

    public static void Set(double now)
    {
        Now = now;
        NativePoses.Clock(now);
    }
}

/// <summary>
/// One instance's clip state, handed to the engine with each change (<see cref="NativePoses.State"/>): what AnimationPlayer.Play (with
/// a cross-fade), SpeedScale and Seek do on the skeleton route. The fading-out clip goes on playing at the same speed through the
/// fade, as the player's does; a speed change scales the fade's length as the player's does.
/// </summary>
public sealed unsafe class BakedPlayer
{
    /// <summary>A mesh of a body with tables of its own: the clip value its table starts at and its box at rest.</summary>
    internal readonly record struct Part(MeshInstance3D Mesh, float Code, Aabb Box);

    static readonly StringName A = "bake_a";

    readonly AnimBake bake;
    readonly Rid[] rids;
    readonly Part[] parts;               // of a body with tables of its own, else null
    readonly List<MeshInstance3D> meshes;   // of one that draws its model's own
    // null once the body is gone (Leave)
    NativePoses.Slot slot;
    AnimBake.Clip cur, prev;
    // a clip's position: phase + rate * (now - t0), in seconds
    double phaseA, t0A, phaseB, t0B, fadeStart, fadeLen;
    // the fading-out clip's own speed: the shown clip's, except after a held destination's Mirror, where it plays on at the
    // speed it had (prevPlaysOn)
    float speed = 1f, prevSpeed = 1f;
    bool prevPlaysOn;
    // the loop each clip plays with (the player's loop mode, which may differ from the clip's own)
    int curLoop, prevLoop;
    // the copies drawn over these meshes (the interact outline, FieldInteractDraws), allocated by the first one
    List<MeshInstance3D> twins;
    int boundsStamp = -1;   // the meshes take the bound with the first clip
    NativePoses.Pose[] bonesNow;
    double readAt = double.NaN, bonesAt = double.NaN;
    // the bones read one by one at readAt; AloneReads of them cost less than posing the whole body does
    int reads;
    const int AloneReads = 3;
    // how far from its origin the body's clips read so far put it, unscaled
    float reach;

    /// <summary>A body of the model <paramref name="bake"/> at its place <paramref name="slot"/> in the engine's poses, drawn by <paramref name="meshes"/>
    /// (their instances <paramref name="rids"/>).</summary>
    internal BakedPlayer(AnimBake bake, Rid[] rids, NativePoses.Slot slot, List<MeshInstance3D> meshes)
    {
        this.bake = bake; this.rids = rids; this.slot = slot; this.meshes = meshes;
        Start();
    }

    /// <summary>A body that wears <paramref name="parts"/> (their instances <paramref name="rids"/>), posed at <paramref name="slot"/>.</summary>
    internal BakedPlayer(AnimBake bake, Rid[] rids, NativePoses.Slot slot, Part[] parts)
    {
        this.bake = bake; this.rids = rids; this.slot = slot; this.parts = parts;
        Start();
    }

    /// <summary>The meshes <paramref name="rids"/> of a body nothing poses (for the checks).</summary>
    internal BakedPlayer(Rid[] rids) => this.rids = rids;

    void Start()
    {
        // the engine writes the body's pose of the frame into its row: which row is all its meshes are told, once
        for (int i = 0; i < rids.Length; i++) Write(rids[i], CodeOf(i));
        slot.At->Active = 1;   // at rest until its first clip, and for good when the engine reads none of its clips
    }

    public AnimBake Bake => bake;
    public AnimBake.Clip Current => cur;
    public float Speed => speed;
    /// <summary>The engine poses the body; false once it is gone.</summary>
    public bool Live => slot != null;
    /// <summary>The body's row in the pose texture (for the checks).</summary>
    internal NativePoses.Slot Row => slot;

    /// <summary>
    /// The body is gone from the field, or back on its skeleton: it is posed no more and its place in the engine goes back at
    /// the next frame's clock, for another body to take. What still holds this player reads no bone and changes nothing.
    /// </summary>
    public void Leave()
    {
        if (slot == null) return;
        slot.Return();
        slot = null;
        cur = prev = null;
        fadeLen = 0;
        // a copy would draw the pose of whoever takes the place next
        if (twins != null) foreach (var t in twins) if (GodotObject.IsInstanceValid(t)) t.Visible = false;
    }

    /// <summary>Every bone in its parent as the clips leave it at <paramref name="now"/>, for the body's next player (<see cref="Stand"/>).</summary>
    internal NativePoses.Pose[] Left(double now) { NativePoses.Pose[] into = null; return slot?.Left(now, 0, ref into); }

    /// <summary>What the body's clips will not key stands as in <paramref name="poses"/> (<see cref="Left"/> of a player of the same model).</summary>
    internal void Stand(NativePoses.Pose[] poses) => slot?.Hold(poses);

    /// <summary>The clip value of the body's mesh <paramref name="i"/>.</summary>
    float CodeOf(int i) => parts == null ? slot.Code : parts[i].Code;

    static void Write(Rid r, float code) => RenderingServer.InstanceGeometrySetShaderParameter(r, A, code);

    double PhaseA(double now) => phaseA + speed * (now - t0A);
    double PhaseB(double now) => phaseB + prevSpeed * (now - t0B);

    static NativePoses.Playing At(AnimBake.Clip c, double phase, double start, double rate, int loop) =>
        c == null ? default : new() { Clip = c.Native, Phase = phase, Start = start, Rate = rate, Loop = loop };

    void Push()
    {
        posedAt = readAt = bonesAt = double.NaN;
        var s = slot.At;
        s->Cur = At(cur, phaseA, t0A, speed, curLoop);
        s->Prev = At(prev, phaseB, t0B, prevSpeed, prevLoop);
        s->FadeStart = fadeStart;
        s->FadeLength = prev == null ? 0 : fadeLen;
        s->Active = 1;
        if (boundsStamp == bake.BoundsStamp) return;
        var box = bake.LiveBounds(out boundsStamp);
        reach = box.Position.Abs().Max(box.End.Abs()).Length();
        PickReach = box.Grow(box.GetLongestAxisSize() * 0.25f);
        if (parts != null)
        {
            // the body over every clip read so far, grown by the part's own reach past it at rest
            foreach (var p in parts)
            {
                if (!GodotObject.IsInstanceValid(p.Mesh)) continue;
                p.Mesh.CustomAabb = box.Merge(p.Box).Grow(p.Box.GetLongestAxisSize() * 0.5f);
                PickReach = PickReach.Merge(p.Mesh.CustomAabb);
                CharacterAlphaSort.Rebox(p.Mesh);
            }
        }
        else foreach (var m in meshes) if (GodotObject.IsInstanceValid(m)) { m.CustomAabb = box; CharacterAlphaSort.Rebox(m); }
        if (twins != null) foreach (var m in twins) if (GodotObject.IsInstanceValid(m)) m.CustomAabb = box;
    }

    /// <summary>
    /// The pose takes the clip, position, speed and play state <paramref name="at"/> of <paramref name="p"/>, whose assigned animation is the clip
    /// <paramref name="seq"/>; a blend of <paramref name="blend"/> seconds of the player's (its SpeedScale's time) into a new clip. While a
    /// BLEND holds its destination (speed 0) the source fading out plays on at its speed (<see cref="Mirror"/>'s held), as the
    /// skeleton route's blend list plays it. <paramref name="seen"/>: the player's speed at the last call. False when it plays nothing.
    /// </summary>
    internal bool Follow(AnimationPlayer p, in PlayerState at, int seq, int loop, ref float seen, double now, float blend)
    {
        bool playing = at.Playing;
        if (!playing && at.Length <= 0) return false;
        float speed = (float)at.Speed;
        float scale = blend > 0 || playing && speed == 0 ? p.SpeedScale : 1f;   // only a blend and a hold need it
        bool held = playing && speed == 0 && scale != 0;
        float rate = held ? scale : playing ? speed : (seen != 0 ? seen : 1f);
        // the player's blend runs on its SpeedScale's time; Mirror's fade on the clip's (it divides by the rate)
        float fade = blend <= 0 ? 0 : blend * Math.Abs(rate) / Math.Max(Math.Abs(scale), 1e-3f);
        if (!Mirror(seq, at.Position, rate, playing && !held, now, fade, loop, held)) return false;
        seen = speed;
        return true;
    }

    /// <summary>
    /// Mirrors an AnimationPlayer that stays the clock of the instance (its clips with no bone track): clip
    /// <paramref name="seqId"/> at <paramref name="posSec"/> seconds now, playing at <paramref name="speedScale"/> (or held
    /// when <paramref name="playing"/> is off). A clip other than the one shown fades in over <paramref name="fade"/> seconds
    /// of clip time; so does the same clip played from another place than it stood at (a sequence begun again), else it only
    /// takes the position and speed. <paramref name="held"/>: the clip is held at its position
    /// while the player's clock runs at <paramref name="speedScale"/> (a BLEND's TRANSDEST destination, RemotePc.PlayBlended):
    /// the clip fading out plays on at the speed it had, as the source eases out while playing at its own sequence frequency
    /// (m_fFrequency is per sequence, NiControllerSequence.cpp:738-745; the ease-out at :339-406), until the fade ends, a
    /// pause or another clip.
    /// False without that clip.
    /// </summary>
    public bool Mirror(int seqId, double posSec, float speedScale, bool playing, double now, float fade, int loop = -1, bool held = false)
    {
        if (slot == null || !bake.TryClip(seqId, out var clip)) return false;
        if (loop < 0) loop = clip.Loop;
        float s = playing ? speedScale : 0f;
        if (clip != cur || fade > 0 && Math.Abs(PhaseA(now) - posSec) > 1 / 30.0)
        {
            float leaves = held ? speed : s;   // the clip fading out goes on at this speed
            double lasts = cur != null && fade > 0 ? fade / Math.Max(Math.Abs(speedScale), 1e-3f) : 0;
            if (cur != null) slot.Hold(now, lasts * leaves);
            if (lasts > 0)
            {
                prev = cur; prevLoop = curLoop; phaseB = PhaseA(now); t0B = now;
                fadeStart = now; fadeLen = lasts;
                prevSpeed = leaves; prevPlaysOn = held;
            }
            else { prev = null; fadeLen = 0; }
            cur = clip;
        }
        else
        {
            if (prev != null)
            {
                phaseB = PhaseB(now); t0B = now;
                if (!prevPlaysOn) prevSpeed = s;
                else if (!held && !playing) { prevSpeed = 0; prevPlaysOn = false; }   // a pause stops both
                else if (speed != 0 && s != 0) prevSpeed *= s / speed;                // a clock change scales both
            }
            if (fadeLen > 0 && speed != s && s != 0 && speed != 0)
            {
                double w = Math.Clamp((now - fadeStart) / fadeLen, 0, 1);
                double len = fadeLen * speed / s;
                fadeStart = now - w * len; fadeLen = len;
            }
            if (fadeLen > 0 && now - fadeStart >= fadeLen) { prev = null; fadeLen = 0; }
        }
        speed = s;
        curLoop = loop;
        phaseA = posSec; t0A = now;
        Push();
        return true;
    }

    // the speeds and the fade a pause holds; NaN outside one
    double pausedFade = double.NaN;
    float pausedSpeed, pausedPrev;
    const double Standing = 1e9;   // a fade this long does not move over a pause

    /// <summary>The body stands where it is from <paramref name="now"/> on, both clips of a fade and the fade itself, and goes
    /// on from there (NiActorManager::Update returns while it is paused and shifts its transition's times by the pause,
    /// NiActorManager.cpp:452-473). <see cref="Mirror"/> is not called in between.</summary>
    public void Pause(bool paused, double now)
    {
        if (paused != double.IsNaN(pausedFade) || slot == null || cur == null) return;
        double w = fadeLen > 0 ? Math.Clamp((now - fadeStart) / fadeLen, 0, 1) : 0;
        phaseA = PhaseA(now); phaseB = PhaseB(now); t0A = t0B = now;
        if (paused)
        {
            pausedFade = fadeLen; pausedSpeed = speed; pausedPrev = prevSpeed;
            speed = prevSpeed = 0;
            if (fadeLen > 0) fadeLen = Standing;
        }
        else
        {
            fadeLen = pausedFade; speed = pausedSpeed; prevSpeed = pausedPrev;
            pausedFade = double.NaN;
        }
        fadeStart = now - w * fadeLen;
        Push();
    }

    /// <summary>What the body's skinned meshes can reach in the clips read so far (the skeleton's space), with room for the
    /// bones' round bounds, which are larger than the meshes: a ray past it hits none (<see cref="ActorPick"/>).</summary>
    internal Aabb PickReach { get; private set; }

    /// <summary>Where the body stands, for the view test.</summary>
    public void Place(Vector3 at, float scale)
    {
        if (slot == null) return;
        var s = slot.At;
        s->Centre[0] = at.X; s->Centre[1] = at.Y; s->Centre[2] = at.Z;
        s->Radius = Mathf.Abs(scale) * reach;
    }

    /// <summary>The instance each mesh belongs to (weak: it goes with the mesh).</summary>
    public static readonly System.Runtime.CompilerServices.ConditionalWeakTable<MeshInstance3D, BakedPlayer> Owners = new();

    /// <summary>The copy <paramref name="twin"/> the interact outline (FieldInteractDraws) made for <paramref name="mesh"/>, one of this
    /// instance's meshes: it draws the same material at the same row. Nothing for a mesh of another instance.</summary>
    public void TwinAdded(Rid mesh, MeshInstance3D twin)
    {
        int of = System.Array.IndexOf(rids, mesh);
        if (of < 0) return;
        twins ??= new List<MeshInstance3D>(2);
        if (!twins.Contains(twin)) twins.Add(twin);
        if (slot != null) Write(twin.GetInstance(), CodeOf(of));
    }

    /// <summary>The outline's end drops <paramref name="twin"/> (FieldInteractDraws).</summary>
    public void TwinRemoved(MeshInstance3D twin) => twins?.Remove(twin);

    /// <summary>The copies held (for the checks).</summary>
    public int TwinCount => twins?.Count ?? 0;

    /// <summary>Where in clip <paramref name="c"/> the position <paramref name="p"/> is (seconds), wrapped, held or mirrored by <paramref name="loop"/> as the engine does.</summary>
    static double In(AnimBake.Clip c, int loop, double p)
    {
        double len = c.Duration;
        if (len <= 0) return 0;
        if (loop == AnimBake.LoopRepeat) return (p % len + len) % len;
        if (loop == AnimBake.LoopHold) return Math.Clamp(p, 0, len);
        double q = (p % (2 * len) + 2 * len) % (2 * len);
        return len - Math.Abs(q - len);
    }

    /// <summary>The clip changed from is still fading out at <paramref name="now"/>.</summary>
    public bool Fading(double now) => prev != null && fadeLen > 0 && now - fadeStart < fadeLen;

    /// <summary>The fade at <paramref name="now"/> (for the checks): the clip fading out, its position in seconds and the
    /// playing clip's weight; no clip outside a fade.</summary>
    public (AnimBake.Clip Prev, double PrevSec, double W) FadeAt(double now) =>
        Fading(now) ? (prev, In(prev, prevLoop, PhaseB(now)), Math.Clamp((now - fadeStart) / fadeLen, 0, 1)) : (null, 0, 1);

    /// <summary>The playing clip's position at <paramref name="now"/>, in seconds (for the checks).</summary>
    public double SecondsAt(double now) => cur == null ? 0 : In(cur, curLoop, PhaseA(now));

    /// <summary>Whether <see cref="BoneGlobal"/> has bone <paramref name="bone"/> (its rest pose before the first clip): the engine poses the body.</summary>
    public bool CanPoseBone(int bone) => slot != null && (uint)bone < (uint)bake.Data.Bones.Count;

    /// <summary>Bone <paramref name="bone"/>'s skeleton-space transform at <paramref name="now"/>, the fade included. A read
    /// samples the bones above it only (a weapon in a hand: some ten of a hundred); from the fourth at one time on, all are posed once.</summary>
    public Transform3D BoneGlobal(int bone, double now)
    {
        if (!CanPoseBone(bone)) return Transform3D.Identity;
        if (bonesAt == now) return bonesNow[bone].Transform;
        if (readAt != now) { readAt = now; reads = 0; }
        if (++reads <= AloneReads) return NativePoses.Bone(slot.At, now, bone).Transform;
        return Bones(now)[bone].Transform;
    }

    NativePoses.Pose[] Bones(double now)
    {
        bonesNow ??= new NativePoses.Pose[bake.Data.Bones.Count];
        if (bonesAt == now) return bonesNow;
        NativePoses.Bones(slot.At, now, bonesNow);
        bonesAt = now;
        return bonesNow;
    }

    /// <summary>The skeleton <see cref="Pose"/> poses for this instance (the bones the CPU reads).</summary>
    public void Bind(Skeleton3D sk) => posed.AddOrUpdate(sk, this);

    /// <summary>The skeleton is no longer posed from here (its instance went back to the skeleton route).</summary>
    public static void Unbind(Skeleton3D sk) => posed.Remove(sk);

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Skeleton3D, BakedPlayer> posed = new();
    // the clock the skeleton was last posed at; NaN after a change of the clip state (Push)
    double posedAt = double.NaN;
    /// <summary>The skeleton poses made (for the checks).</summary>
    public static long Poses;

    /// <summary>The instance <paramref name="sk"/> is the skeleton of, else null.</summary>
    public static BakedPlayer Of(Skeleton3D sk) => sk != null && posed.TryGetValue(sk, out var p) ? p : null;

    /// <summary>
    /// Poses <paramref name="sk"/>'s bones as the engine does at the clock when it is the skeleton of a body it poses (once per
    /// clock value and clip state, so a read before the frame's tick and one after it both get the pose drawn then): what
    /// reads a bone (an attachment, an effect dummy, a hit point) gets the pose the mesh is drawn at.
    /// False when the skeleton is not such a body's.
    /// </summary>
    public static bool Pose(Skeleton3D sk)
    {
        if (sk == null || !posed.TryGetValue(sk, out var p)) return false;
        double now = AnimClock.Now;
        if (p.posedAt == now || p.cur == null) return true;
        p.posedAt = now;
        PoseBones(sk, Math.Min(sk.GetBoneCount(), p.bake.Data.Bones.Count), p.Bones(now));
        Poses++;
        return true;
    }

    /// <summary>
    /// The engine's bones into the skeleton, as turn, offset and scale of each bone below its parent. A clip can key a bone's
    /// scale to 0 (a hidden part): such a bone has no matrix to turn back into a rotation and none to invert for its children,
    /// so nothing here goes through a matrix; a child of one sits at the bone and has no size either way.
    /// </summary>
    static void PoseBones(Skeleton3D sk, int n, NativePoses.Pose[] g)
    {
        for (int b = 0; b < n; b++)
        {
            int parent = sk.GetBoneParent(b);
            var x = g[b];
            if (parent >= 0 && parent < n)
            {
                var p = g[parent];
                var back = p.Q.Inverse();
                float down = p.S == 0 ? 0 : 1 / p.S;
                x.T = back * (x.T - p.T) * down;
                x.Q = back * x.Q;
                x.S = p.S == 0 ? 1 : x.S * down;
            }
            sk.SetBonePosePosition(b, x.T);
            sk.SetBonePoseRotation(b, x.Q);
            sk.SetBonePoseScale(b, new Vector3(x.S, x.S, x.S));
        }
    }
}
