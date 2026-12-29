using System.Diagnostics;
using System.Runtime.CompilerServices;
using Godot;
using Ms2.Formats.Model;
using Ms2Godot.Net;
using N = System.Numerics;

namespace Ms2Godot;

/// <summary>
/// GameObject::vfunc_38 @0x14123d250 (gameobject.cpp:800-836) on an actor's drawn model: the client picks the object's scene
/// root along the direction from the point less the direction times the range (PerformPick, front faces only, every record,
/// app-culled nodes left out) and keeps the record nearest the point among those within the range of that start, else the
/// first; with no record (or no direction) the point itself.
/// <para>
/// The pick reads what PickService's SimpleSkin policy reads (NiPick.cpp:97-118, NiCollisionTraversals.cpp:2248-2393) over
/// the meshes drawn now: a rigid mesh with a CPU-readable POSITION stream by its front triangles at its drawn transform
/// (<see cref="ModelPick.Triangles"/>), a skinned mesh (none has such a stream) by its skin's bone bounds at the bones' drawn
/// pose, one record per mesh at the nearest sphere. The bones of a body the engine poses come from it at the clock
/// (<see cref="BakedPlayer.BoneGlobal"/>), the pose its meshes are drawn at; a bone-hung rigid mesh is placed by its bone's
/// pose that way too, not through its attachment node (which follows the skeleton only when the skeleton is posed).
/// </para>
/// <para>
/// Left out, as the client draws or picks them: hidden nodes, glow and shadow-only twins (copies of a drawn mesh), effects
/// on the actor (their own scene roots in the client, not under the actor's). A mount is its own object: a rider's pick
/// reads the rider's nodes only (Ridee::AttachSeatNodes maps the seat nodes without moving them, ridee.cpp:640-665).
/// </para>
/// Each drawn mesh's pick data (its model mesh, the bone indices of its bone bounds on its skeleton) is made once per mesh
/// node and mesh, each skeleton's bone pose cache once per skeleton; a pick allocates nothing. The bones' world transforms
/// are made once a frame per skeleton (hits on one actor in a frame share them), a large mesh's triangles are read only in
/// the runs the ray meets (<see cref="ModelPick.ChunksOf"/>). The pick runs in Godot's frame (client (x, y, z) is (x, z, -y), the same
/// scale), so distances are the client's.
/// <para>
/// Cost (ours, not the client's): of a body the engine poses whose reach over its clips (<see cref="BakedPlayer.PickReach"/>) the
/// ray misses no bone is asked for (the same records: the reach holds every pose), and a rigid mesh's triangles are read only when the
/// ray meets its own box. Each actor root's drawn meshes and skeletons are kept from pick to pick (<see cref="Plans"/>; made
/// again after a node under it is added, removed, hidden or shown, or a mesh set). A frame's picks share a time
/// budget (<see cref="FrameBudgetMs"/>): a record past it waits for a later frame's budget (<see cref="PickCarry{T}"/>), and
/// only one that waited <see cref="PickCarry{T}.MaxFrames"/> frames takes where the ray enters the actor's box from its last
/// full pick (<see cref="BoxPoint"/>): a point on the box's front face, ahead of the body by at most the clip's swing. Picks
/// in one frame on the same actor from the same point (within <see cref="ShareUnits"/>) and range along the same direction
/// (within <see cref="ShareDegrees"/>) share the first one's result.
/// </para>
/// </summary>
public static class ActorPick
{
    /// <summary>The model mesh of each mesh made for the engine's poses (AnimBake, RemotePoses): the built mesh's own source registry
    /// (<see cref="ModelBuilder.SourceOf"/>) covers only the meshes it made itself.</summary>
    static readonly ConditionalWeakTable<Mesh, ModelMesh> poseSources = new();

    /// <summary>Notes the model mesh <paramref name="mesh"/>, one with palette joints, was made from.</summary>
    public static void Register(Mesh mesh, ModelMesh source)
    {
        if (mesh != null && source != null) poseSources.AddOrUpdate(mesh, source);
    }

    /// <summary>The model mesh <paramref name="mesh"/> came from, by either registry.</summary>
    public static bool SourceOf(Mesh mesh, out ModelMesh m)
    {
        if (mesh is ArrayMesh am && ModelBuilder.SourceOf(am, out m)) return true;
        return poseSources.TryGetValue(mesh, out m);
    }

    sealed class Part
    {
        public Mesh Mesh;
        public Skeleton3D Skel;
        public ModelMesh Source;      // null: a mesh the pick never reads
        public int[] Bones;           // skinned: each bone bound's bone on Skel, -1 for none
        public N.Vector3[] Centres;
        public float[] Radii;
        // rigid: the mesh's own box (HasBox once made)
        public bool HasBox;
        public Vector3 BoxLo, BoxHi;
    }

    static readonly ConditionalWeakTable<MeshInstance3D, Part> parts = new();

    /// <summary>A skeleton's bone poses (skeleton space) drawn this frame, each made on its first read (hits on one actor in
    /// a frame share them).</summary>
    sealed class Poses
    {
        public double Now = double.NaN;
        public ulong Frame;
        public int Gen = 1;
        public int[] Stamp;
        public Transform3D[] Pose;
    }

    static readonly ConditionalWeakTable<Skeleton3D, Poses> poses = new();

    /// <summary>Pick data made (for the checks: it is made once per mesh node and mesh).</summary>
    public static long PartsMade;
    /// <summary>Meshes tested and records taken by the last <see cref="Trace"/> (for the checks).</summary>
    public static int LastMeshes, LastRecords;
    /// <summary>Bone poses made and bone bounds tested by the picks since the last <see cref="ResetCounts"/> (for the checks);
    /// RigidCulled counts
    /// rigid meshes whose own box the ray misses.</summary>
    public static long NodesVisited, Decodes, BoundsTested, BoundsCulled, RigidCulled, Boxed, Shared, Full;
    public static void ResetCounts() => NodesVisited = Decodes = BoundsTested = BoundsCulled = RigidCulled = Boxed = Shared = Full = 0;
    /// <summary>Off: every bound's bone is posed and tested (the checks compare the picks with the cull and without).</summary>
    public static bool Cull = true;

    /// <summary>
    /// vfunc_38 on <paramref name="root"/> in client space: the drawn model's pick record for <paramref name="pos"/> along
    /// <paramref name="dir"/> within <paramref name="range"/>, else <paramref name="pos"/> itself (no root, no direction, no
    /// record; a freed root or one not drawn: not inside the tree, or hidden there by itself or a parent; one without volume).
    /// </summary>
    public static N.Vector3 Trace(Node3D root, N.Vector3 dir, N.Vector3 pos, float range)
    {
        LastMeshes = LastRecords = 0;
        LastBoxed = LastShared = false;
        if (!GodotObject.IsInstanceValid(root) || dir == N.Vector3.Zero || !root.IsInsideTree() || !root.IsVisibleInTree()) return pos;
        var rootGlobal = root.GlobalTransform;
        if (!HasVolume(rootGlobal)) return pos;
        var p = ToGodot(pos);
        var d = ToGodot(dir);
        var ray = N.Vector3.Normalize(d);
        var start = p - d * range;
        ulong frame = Engine.GetProcessFrames();
        NewFrame(frame);
        if (Share && FindShared(root, p, range, ray, out var sharedHit)) return sharedHit;
        if (BoxOnly) return BoxPoint(root, rootGlobal, start, ray, pos);
        long q0 = Stopwatch.GetTimestamp();
        Full++;
        var choice = new PickChoice(start, p, range);
        var ctx = new Walk { Start = start, Dir = ray, Now = AnimClock.Now, Frame = frame };
        boxInv = rootGlobal.AffineInverse();
        boxLo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        boxHi = -boxLo;
        boxPart = false;
        if (Plans) RunPlan(PlanOf(root), ref ctx, ref choice);
        else Visit(root, ref ctx, ref choice);
        if (boxLo.X <= boxHi.X && !boxPart)
        {
            if (!boxes.TryGetValue(root, out var box)) { box = new RootBox(); boxes.AddOrUpdate(root, box); }
            box.Lo = boxLo; box.Hi = boxHi;
        }
        LastRecords = choice.Count;
        var result = choice.Result(out var hit) ? FromGodot(hit) : pos;
        if (Share && sharedCount < shared.Length)
            shared[sharedCount++] = new SharedEntry { Root = root, Point = p, Range = range, Ray = ray, Result = result, Records = LastRecords };
        spent += Stopwatch.GetTimestamp() - q0;
        return result;
    }

    /// <summary>The full picks' time a frame (ms): past it, <see cref="OverBudget"/> (the checks that compare picks set it
    /// to infinity).</summary>
    public static double FrameBudgetMs = DefaultBudgetMs;
    public const double DefaultBudgetMs = 0.16;
    /// <summary>This frame's full picks took the budget: a record's pick waits (<see cref="PickCarry{T}"/>).</summary>
    public static bool OverBudget
    {
        get
        {
            NewFrame(Engine.GetProcessFrames());
            return spent >= FrameBudgetMs * Stopwatch.Frequency / 1000.0;
        }
    }
    /// <summary>On: a pick no other pick this frame shares takes <see cref="BoxPoint"/> (a record that waited its last frame
    /// while the budget is spent).</summary>
    public static bool BoxOnly;
    /// <summary>The last <see cref="Trace"/> took the box point / another pick's result.</summary>
    public static bool LastBoxed, LastShared;
    static ulong spentFrame = ulong.MaxValue;
    static long spent;

    /// <summary>How near two picks' points (units) and directions (degrees) are to share one result (the same range).</summary>
    public const float ShareUnits = 1f, ShareDegrees = 1f;
    /// <summary>Off: every pick is made (the checks that compare picks).</summary>
    public static bool Share = true;
    static readonly float shareCos = MathF.Cos(ShareDegrees * MathF.PI / 180f);

    /// <summary>A full pick this frame (Godot space but the client-space result).</summary>
    struct SharedEntry
    {
        public Node3D Root;
        public N.Vector3 Point, Ray, Result;
        public float Range;
        public int Records;
    }

    static readonly SharedEntry[] shared = new SharedEntry[64];
    static int sharedCount;

    static void NewFrame(ulong frame)
    {
        if (frame == spentFrame) return;
        spentFrame = frame;
        spent = 0;
        Array.Clear(shared, 0, sharedCount);
        sharedCount = 0;
    }

    /// <summary>A full pick this frame on <paramref name="root"/> from the same point and range along the same direction.</summary>
    static bool FindShared(Node3D root, N.Vector3 p, float range, N.Vector3 ray, out N.Vector3 result)
    {
        for (int i = 0; i < sharedCount; i++)
        {
            ref var e = ref shared[i];
            if (e.Root != root || e.Range != range || N.Vector3.DistanceSquared(e.Point, p) > ShareUnits * ShareUnits
                || N.Vector3.Dot(e.Ray, ray) < shareCos) continue;
            Shared++;
            LastShared = true;
            LastRecords = e.Records;
            result = e.Result;
            return true;
        }
        result = default;
        return false;
    }

    /// <summary>An actor's box (root space) over what its last full pick read: the parts' boxes over their clips, the
    /// rigid meshes' boxes, the bone bounds tested.</summary>
    sealed class RootBox
    {
        public Vector3 Lo, Hi;
    }

    static readonly ConditionalWeakTable<Node3D, RootBox> boxes = new();
    // the box the walk grows (one pick at a time, on the main thread) and the root's inverse it is in
    static Transform3D boxInv;
    static Vector3 boxLo, boxHi;
    // the walk left a missed body's parts out: its box is not the actor's, the one of the last pick that read all stays
    static bool boxPart;

    /// <summary>Past the budget: where the ray enters the actor's box from its last full pick (a point in front of the body
    /// by at most the clip's swing, at the ray's height), else <paramref name="pos"/> (never fully picked, the ray starts
    /// inside the box or misses it).</summary>
    static N.Vector3 BoxPoint(Node3D root, in Transform3D rootGlobal, N.Vector3 start, N.Vector3 ray, N.Vector3 pos)
    {
        Boxed++;
        LastBoxed = true;
        if (!boxes.TryGetValue(root, out var box)) return pos;
        var inv = rootGlobal.AffineInverse();
        var o = inv * new Vector3(start.X, start.Y, start.Z);
        var dl = inv.Basis * new Vector3(ray.X, ray.Y, ray.Z);
        float t0 = 0f, t1 = float.MaxValue;
        for (int a = 0; a < 3; a++)
        {
            float oa = o[a], da = dl[a];
            if (MathF.Abs(da) < 1e-12f)
            {
                if (oa < box.Lo[a] || oa > box.Hi[a]) return pos;
                continue;
            }
            float ta = (box.Lo[a] - oa) / da, tb = (box.Hi[a] - oa) / da;
            if (ta > tb) (ta, tb) = (tb, ta);
            if (ta > t0) t0 = ta;
            if (tb < t1) t1 = tb;
            if (t0 > t1) return pos;
        }
        if (t0 <= 0f) return pos;
        LastRecords = 1;
        return FromGodot(start + ray * t0);
    }

    /// <summary>Grows the walk's box by the box <paramref name="lo"/>..<paramref name="hi"/> at <paramref name="t"/>.</summary>
    static void Grow(in Transform3D t, Vector3 lo, Vector3 hi)
    {
        var m = boxInv * t;
        for (int k = 0; k < 8; k++)
        {
            var c = m * new Vector3((k & 1) != 0 ? hi.X : lo.X, (k & 2) != 0 ? hi.Y : lo.Y, (k & 4) != 0 ? hi.Z : lo.Z);
            boxLo = boxLo.Min(c);
            boxHi = boxHi.Max(c);
        }
    }

    /// <summary>A rigid part's own box from its mesh's positions (made once per part).</summary>
    static void MeshBox(Part p, ModelMesh m)
    {
        var lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        var hi = -lo;
        var v = m.Positions;
        for (int i = 0; i + 2 < v.Length; i += 3)
        {
            var c = new Vector3(v[i], v[i + 1], v[i + 2]);
            lo = lo.Min(c);
            hi = hi.Max(c);
        }
        p.BoxLo = lo; p.BoxHi = hi; p.HasBox = true;
    }

    struct Walk
    {
        public N.Vector3 Start, Dir;
        public double Now;
        public ulong Frame;
        public Skeleton3D Skel;
        public Poses Poses;
        public BakedPlayer Baked;
        public Transform3D SkelGlobal;
        // a body posed in the engine whose reach the ray misses: none of its skinned parts is tested, no bone asked for
        public bool Missed;
        public bool InBone;           // under a bone attachment: Bone is its bone, Local the chain below it
        public int Bone;
        public Transform3D Local;
    }

    static void Visit(Node n, ref Walk w, ref PickChoice into)
    {
        int count = n.GetChildCount();
        for (int i = 0; i < count; i++)
        {
            NodesVisited++;
            if (n.GetChild(i) is not Node3D c || !c.Visible || IsEffect(c)) continue;
            var saved = w;
            if (c is Skeleton3D sk) Enter(ref w, sk, sk.GetBoneCount());
            else if (c is BoneAttachment3D att && w.Skel != null && ReferenceEquals(att.GetParent(), w.Skel))
            {
                int b = att.BoneIdx;
                if (b >= 0) { w.InBone = true; w.Bone = b; w.Local = Transform3D.Identity; }
            }
            else if (w.InBone) w.Local *= c.Transform;
            if (c is MeshInstance3D mi && Drawn(mi)) Test(mi, mi.Mesh, ref w, ref into);
            if (c.GetChildCount() > 0) Visit(c, ref w, ref into);
            w = saved;
        }
    }

    /// <summary>A mesh node the pick reads: not a shadow-only twin, nor a glow, outline or shimmer pass twin (the layers
    /// NpcLayer.CollectMeshes leaves out too).</summary>
    static bool Drawn(MeshInstance3D mi) =>
        mi.CastShadow != GeometryInstance3D.ShadowCastingSetting.ShadowsOnly
        && (mi.Layers & (GlowPass.Bit | OutlinePass.Bit | Field.ShimmerLayer)) == 0;

    /// <summary>Off: every pick walks the root's nodes (the checks compare the picks with the plan and without).</summary>
    public static bool Plans = true;
    /// <summary>Plans made (a root's first pick, and its first pick after a change under it).</summary>
    public static long PlansMade;
    /// <summary>Counts meshes set on existing nodes under actors (AnimBake.Apply swaps a node's mesh for the one with palette joints,
    /// RemotePoses swaps another player's meshes for those and back): a plan made before the last such set reads its
    /// nodes' meshes again.</summary>
    public static int MeshesSet;
    /// <summary>Counts bone attachments under actors pointed at another bone (EquipApplier.WeaponRig moves a drawn or
    /// sheathed weapon's attachment; no signal tells it): a plan made before the last such change is made again.</summary>
    public static int AttachmentsChanged;

    /// <summary>
    /// What a pick on a root reads, kept from pick to pick (only the poses and transforms change): the mesh nodes
    /// <see cref="Visit"/> would test, in its order, each with its skeleton, its bone attachment's bone and the nodes below the
    /// attachment, and the skeletons. A node added under or removed from a node of the plan (effects aside, which the pick
    /// leaves out), a change of a node's visibility or of a skeleton's bones marks it stale, and the next pick makes it again;
    /// the nodes' meshes are kept too and read again after any mesh swap (<see cref="MeshesSet"/>), an attachment moved to
    /// another bone makes it again (<see cref="AttachmentsChanged"/>); the transforms are read at each pick.
    /// </summary>
    sealed class Plan
    {
        public bool Stale = true;
        public int MeshesAt;           // MeshesSet when the meshes were read
        public int AttachmentsAt;      // AttachmentsChanged when the plan was made
        public Item[] Items = new Item[8];
        public int Count;
        public Skel[] Skels = new Skel[2];
        public int SkelCount;
        public Node3D[] Chain = new Node3D[8];
        public int ChainCount;
        public readonly Callable OnChild, OnVisibility;

        public Plan()
        {
            OnChild = Callable.From<Node>(n => { if (n is Node3D c && !IsEffect(c)) Stale = true; });
            OnVisibility = Callable.From(() => Stale = true);
        }
    }

    struct Item
    {
        public MeshInstance3D Mesh;
        public Mesh Drawn;            // its mesh when the plan read it
        public Part Part;             // its part, read at its first pick
        public int Skel;              // index in the plan's skeletons, -1 for none
        public int Bone;              // under a bone attachment: its bone, else -1
        public int ChainStart, ChainLength;   // the nodes from below the attachment down to the mesh node
    }

    struct Skel
    {
        public Skeleton3D Node;
        public int Bones;
    }

    static readonly ConditionalWeakTable<Node3D, Plan> plans = new();
    static Walk[] skelWalks = new Walk[4];

    static Plan PlanOf(Node3D root)
    {
        if (!plans.TryGetValue(root, out var plan)) { plan = new Plan(); plans.AddOrUpdate(root, plan); }
        if (plan.AttachmentsAt != AttachmentsChanged) plan.Stale = true;
        if (!plan.Stale)
        {
            if (plan.MeshesAt != MeshesSet)
            {
                plan.MeshesAt = MeshesSet;
                for (int i = 0; i < plan.Count; i++)
                {
                    plan.Items[i].Drawn = plan.Items[i].Mesh.Mesh;
                    plan.Items[i].Part = null;
                }
            }
            return plan;
        }
        plan.Stale = false;
        PlansMade++;
        Array.Clear(plan.Items, 0, plan.Count);
        Array.Clear(plan.Skels, 0, plan.SkelCount);
        Array.Clear(plan.Chain, 0, plan.ChainCount);
        plan.Count = plan.SkelCount = plan.ChainCount = 0;
        Watch(plan, root);
        plan.MeshesAt = MeshesSet;
        plan.AttachmentsAt = AttachmentsChanged;
        Build(plan, root, -1, null, -1, 0);
        Array.Clear(path);
        return plan;
    }

    /// <summary>Marks the plan stale on a node added under or removed from <paramref name="n"/>, a change of its visibility,
    /// or (a skeleton) a change of its bones.</summary>
    static void Watch(Plan plan, Node3D n)
    {
        if (!n.IsConnected(Node.SignalName.ChildEnteredTree, plan.OnChild)) n.Connect(Node.SignalName.ChildEnteredTree, plan.OnChild);
        if (!n.IsConnected(Node.SignalName.ChildExitingTree, plan.OnChild)) n.Connect(Node.SignalName.ChildExitingTree, plan.OnChild);
        if (!n.IsConnected(Node3D.SignalName.VisibilityChanged, plan.OnVisibility)) n.Connect(Node3D.SignalName.VisibilityChanged, plan.OnVisibility);
        if (n is Skeleton3D && !n.IsConnected(Skeleton3D.SignalName.BoneListChanged, plan.OnVisibility))
            n.Connect(Skeleton3D.SignalName.BoneListChanged, plan.OnVisibility);
    }

    // the nodes below the bone attachment on the branch being built
    static Node3D[] path = new Node3D[8];

    /// <summary><see cref="Visit"/>'s walk, noting the meshes instead of testing them.</summary>
    static void Build(Plan plan, Node n, int skel, Skeleton3D skelNode, int bone, int pathLength)
    {
        int count = n.GetChildCount();
        for (int i = 0; i < count; i++)
        {
            NodesVisited++;
            if (n.GetChild(i) is not Node3D c || IsEffect(c)) continue;
            Watch(plan, c);
            if (!c.Visible) continue;
            int s = skel, b = bone, pl = pathLength;
            var sn = skelNode;
            if (c is Skeleton3D sk)
            {
                if (plan.SkelCount == plan.Skels.Length) Array.Resize(ref plan.Skels, plan.SkelCount * 2);
                plan.Skels[plan.SkelCount] = new Skel { Node = sk, Bones = sk.GetBoneCount() };
                s = plan.SkelCount++;
                sn = sk;
                b = -1;
                pl = 0;
            }
            else if (c is BoneAttachment3D att && sn != null && ReferenceEquals(att.GetParent(), sn))
            {
                int ab = att.BoneIdx;
                if (ab >= 0) { b = ab; pl = 0; }
            }
            else if (b >= 0)
            {
                if (pl == path.Length) Array.Resize(ref path, pl * 2);
                path[pl++] = c;
            }
            if (c is MeshInstance3D mi && Drawn(mi))
            {
                if (plan.Count == plan.Items.Length) Array.Resize(ref plan.Items, plan.Count * 2);
                int len = b >= 0 ? pl : 0;
                while (plan.ChainCount + len > plan.Chain.Length) Array.Resize(ref plan.Chain, plan.Chain.Length * 2);
                Array.Copy(path, 0, plan.Chain, plan.ChainCount, len);
                plan.Items[plan.Count++] = new Item { Mesh = mi, Drawn = mi.Mesh, Skel = s, Bone = b, ChainStart = plan.ChainCount, ChainLength = len };
                plan.ChainCount += len;
            }
            if (c.GetChildCount() > 0) Build(plan, c, s, sn, b, pl);
        }
    }

    /// <summary>The plan's picks: each skeleton's pose and ray once, then each mesh as <see cref="Visit"/> tests it.</summary>
    static void RunPlan(Plan plan, ref Walk w, ref PickChoice into)
    {
        if (skelWalks.Length < plan.SkelCount) skelWalks = new Walk[Math.Max(plan.SkelCount, skelWalks.Length * 2)];
        for (int k = 0; k < plan.SkelCount; k++)
        {
            ref var sw = ref skelWalks[k];
            sw = w;
            Enter(ref sw, plan.Skels[k].Node, plan.Skels[k].Bones);
        }
        for (int i = 0; i < plan.Count; i++)
        {
            ref var it = ref plan.Items[i];
            if (it.Skel < 0)
            {
                if (it.Drawn != null) Test(it.Mesh, it.Part ??= PartOf(it.Mesh, it.Drawn, w.Skel), ref w, ref into);
                continue;
            }
            ref var sw = ref skelWalks[it.Skel];
            sw.InBone = it.Bone >= 0;
            sw.Bone = it.Bone;
            sw.Local = Transform3D.Identity;
            if (sw.InBone)
                for (int k = 0; k < it.ChainLength; k++) sw.Local *= plan.Chain[it.ChainStart + k].Transform;
            if (it.Drawn != null) Test(it.Mesh, it.Part ??= PartOf(it.Mesh, it.Drawn, sw.Skel), ref sw, ref into);
        }
        for (int k = 0; k < plan.SkelCount; k++) skelWalks[k] = default;
    }

    /// <summary>The walk enters skeleton <paramref name="sk"/> (<paramref name="bones"/> bones): its transform, the player
    /// of its body and the ray in its space.</summary>
    static void Enter(ref Walk w, Skeleton3D sk, int bones)
    {
        w.Skel = sk;
        w.Baked = BakedPlayer.Of(sk);
        w.SkelGlobal = sk.GlobalTransform;
        w.Poses = PosesOf(sk, bones, w.Now, w.Frame);
        w.InBone = false;
        // a body scaled to nothing has no surface to meet
        w.Missed = !HasVolume(w.SkelGlobal);
        if (!w.Missed && Cull && w.Baked is { PickReach: var body } && body.Size != Vector3.Zero)
        {
            var inv = w.SkelGlobal.AffineInverse();
            var d = inv.Basis * new Vector3(w.Dir.X, w.Dir.Y, w.Dir.Z);
            w.Missed = !RayBox(inv * new Vector3(w.Start.X, w.Start.Y, w.Start.Z), new Vector3(1f / d.X, 1f / d.Y, 1f / d.Z), body.Position, body.End);
        }
    }

    /// <summary>Whether <paramref name="t"/> can be inverted: a scale of 0 on an axis (a model that is not shown yet, a part a
    /// clip hides by its bone's scale) leaves no volume a ray could meet, and Basis.Inverse throws on it.</summary>
    static bool HasVolume(in Transform3D t)
    {
        float det = t.Basis.Determinant();
        return det != 0f && float.IsFinite(det) && float.IsFinite(1f / det);
    }

    static bool IsEffect(Node3D c) =>
        c is EffectInstance or EffectObjectNode or EffectDummyNode3D or ChaosLightEffect or TextureOverrideEffect;

    static void Test(MeshInstance3D mi, Mesh mesh, ref Walk w, ref PickChoice into)
    {
        if (mesh == null) return;
        Test(mi, PartOf(mi, mesh, w.Skel), ref w, ref into);
    }

    static void Test(MeshInstance3D mi, Part part, ref Walk w, ref PickChoice into)
    {
        var m = part.Source;
        if (m == null) return;
        LastMeshes++;
        if (part.Bones != null)
        {
            if (w.Skel == null) return;
            if (w.Missed) { BoundsCulled += part.Bones.Length; boxPart = true; return; }
            // FindIntersectionsSkinnedMeshBounds: each bone bound at its bone's world transform; one record, the nearest.
            float best = float.MaxValue;
            var bones = part.Bones;
            for (int k = 0; k < bones.Length; k++)
                if (bones[k] >= 0) TestBound(part, k, bones[k], ref w, ref best);
            if (best < float.MaxValue) into.Add(w.Start + w.Dir * best, best);
            return;
        }
        if (!m.PositionReadable) return;
        Transform3D world;
        if (BakedPlayer.Owners.TryGetValue(mi, out _))
            // a rigid mesh of a body the engine poses is drawn at its bone times its local (AnimBake.LivePalette's entry), its node at identity
            world = (m.ParentBone >= 0 ? BoneWorld(ref w, m.ParentBone) : w.SkelGlobal) * ModelBuilder.ToGodot(m.Local);
        else if (w.InBone) world = BoneWorld(ref w, w.Bone) * w.Local;
        else world = mi.GlobalTransform;
        if (!part.HasBox) MeshBox(part, m);
        if (part.BoxLo.X > part.BoxHi.X || !HasVolume(world)) return;   // e.g. a prop on a bone the clip scales to 0
        Grow(world, part.BoxLo, part.BoxHi);
        // the ray in the mesh's space must meet the mesh's own box (grown by a hair) before its triangles are read
        var inv = world.AffineInverse();
        var ld = inv.Basis * new Vector3(w.Dir.X, w.Dir.Y, w.Dir.Z);
        var pad = (part.BoxHi - part.BoxLo) * 1e-3f + new Vector3(1e-3f, 1e-3f, 1e-3f);
        if (!RayBox(inv * new Vector3(w.Start.X, w.Start.Y, w.Start.Z), new Vector3(1f / ld.X, 1f / ld.Y, 1f / ld.Z),
                part.BoxLo - pad, part.BoxHi + pad))
        {
            RigidCulled++;
            return;
        }
        ModelPick.Triangles(m, ToMatrix(world), world.Basis.Scale.X, w.Start, w.Dir, ref into);
    }

    /// <summary>Bound <paramref name="k"/> of a skinned part at its bone's pose drawn now: the nearest hit so far in
    /// <paramref name="best"/>; the walk's box grows by the sphere.</summary>
    static void TestBound(Part part, int k, int b, ref Walk w, ref float best)
    {
        BoundsTested++;
        var bone = BoneWorld(ref w, b);
        var c = bone * new Vector3(part.Centres[k].X, part.Centres[k].Y, part.Centres[k].Z);
        float rad = bone.Basis.Scale.X * part.Radii[k];
        var cr = boxInv * c;
        boxLo = boxLo.Min(cr - new Vector3(rad, rad, rad));
        boxHi = boxHi.Max(cr + new Vector3(rad, rad, rad));
        if (ModelPick.Sphere(w.Start, w.Dir, new N.Vector3(c.X, c.Y, c.Z), rad, out float t) && t < best) best = t;
    }

    /// <summary>The bone's world transform drawn now: the skeleton's times the bone's pose, the engine's at the clock for a
    /// body it poses, else the skeleton's. The pose is made once a frame (the
    /// skeleton's transform is read per pick, so an actor moved within the frame is picked where it stands).</summary>
    static Transform3D BoneWorld(ref Walk w, int bone)
    {
        var p = w.Poses;
        if ((uint)bone >= (uint)p.Stamp.Length) return w.SkelGlobal;
        if (p.Stamp[bone] != p.Gen)
        {
            Decodes++;
            p.Pose[bone] = w.Baked != null && w.Baked.CanPoseBone(bone) ? w.Baked.BoneGlobal(bone, w.Now) : w.Skel.GetBoneGlobalPose(bone);
            p.Stamp[bone] = p.Gen;
        }
        return w.SkelGlobal * p.Pose[bone];
    }

    /// <summary>The skeleton's pose cache for this frame and clock (a new frame or clock empties it).</summary>
    static Poses PosesOf(Skeleton3D sk, int n, double now, ulong frame)
    {
        if (!poses.TryGetValue(sk, out var p) || p.Stamp.Length != n)
        {
            p = new Poses { Stamp = new int[n], Pose = new Transform3D[n] };
            PartsMade++;
            poses.AddOrUpdate(sk, p);
        }
        if (p.Now != now || p.Frame != frame) { p.Now = now; p.Frame = frame; p.Gen++; }
        return p;
    }

    static Part PartOf(MeshInstance3D mi, Mesh mesh, Skeleton3D skel)
    {
        if (parts.TryGetValue(mi, out var p) && ReferenceEquals(p.Mesh, mesh) && ReferenceEquals(p.Skel, skel)) return p;
        p = new Part { Mesh = mesh, Skel = skel };
        PartsMade++;
        if (SourceOf(mesh, out var m) && (m.Skinned ? m.BoneBounds is { Count: > 0 } : m.PositionReadable))
        {
            p.Source = m;
            if (m.Skinned)
            {
                if (skel == null) p.Source = null;
                else
                {
                    var bb = m.BoneBounds;
                    p.Bones = new int[bb.Count];
                    p.Centres = new N.Vector3[bb.Count];
                    p.Radii = new float[bb.Count];
                    // a model's own mesh is on its own skeleton (the model's bones, in order); a worn item's skin binds the
                    // wearer's bones of the same names (FUN_141421f30, itemugcmesh.cpp:271-290)
                    bool own = mi.HasMeta(ModelBuilder.MeshIndexMeta);
                    int nb = skel.GetBoneCount();
                    for (int k = 0; k < bb.Count; k++)
                    {
                        int b = own ? bb[k].Bone : ModelBuilder.FindBone(skel, m.BoneBoundNames[k]);
                        // a zero radius bound is met only by a ray through its very centre: never read its bone's pose
                        p.Bones[k] = b >= 0 && b < nb && bb[k].Bound[3] > 0f ? b : -1;
                        p.Centres[k] = new N.Vector3(bb[k].Bound[0], bb[k].Bound[1], bb[k].Bound[2]);
                        p.Radii[k] = bb[k].Bound[3];
                    }
                }
            }
        }
        parts.AddOrUpdate(mi, p);
        return p;
    }

    /// <summary>The ray from <paramref name="o"/> (direction given by its reciprocal) meets the box at a parameter &gt;= 0
    /// (its origin inside counts).</summary>
    static bool RayBox(Vector3 o, Vector3 inv, Vector3 lo, Vector3 hi)
    {
        float t0 = 0f, t1 = float.MaxValue;
        for (int a = 0; a < 3; a++)
        {
            float oa = o[a], ia = inv[a];
            if (float.IsInfinity(ia) || float.IsNaN(ia))
            {
                if (oa < lo[a] || oa > hi[a]) return false;
                continue;
            }
            float ta = (lo[a] - oa) * ia, tb = (hi[a] - oa) * ia;
            if (ta > tb) (ta, tb) = (tb, ta);
            if (ta > t0) t0 = ta;
            if (tb < t1) t1 = tb;
            if (t0 > t1) return false;
        }
        return true;
    }

    static N.Matrix4x4 ToMatrix(in Transform3D t) => new(
        t.Basis.X.X, t.Basis.X.Y, t.Basis.X.Z, 0,
        t.Basis.Y.X, t.Basis.Y.Y, t.Basis.Y.Z, 0,
        t.Basis.Z.X, t.Basis.Z.Y, t.Basis.Z.Z, 0,
        t.Origin.X, t.Origin.Y, t.Origin.Z, 1);

    /// <summary>Client (x, y, z), z up, to Godot's (x, z, -y).</summary>
    public static N.Vector3 ToGodot(N.Vector3 v) => new(v.X, v.Z, -v.Y);
    /// <summary>Godot's (x, y, z) to the client's (x, -z, y).</summary>
    public static N.Vector3 FromGodot(N.Vector3 v) => new(v.X, -v.Z, v.Y);
}
