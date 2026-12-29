using System.Collections.Generic;
using Godot;
using Ms2.Formats.Model;

namespace Ms2Godot;

/// <summary>
/// Gives the field's blended draws the client's alpha key. The client sorts its alpha list with CompareAlpha
/// (MS2RenderListProcessor, GetAlpha() larger first) on one scalar per object:
/// <list type="bullet">
/// <item>a plain alpha object: ComputeDepth = WorldBound.Center . dir - WorldBound.Radius, because the processor's constructor
/// calls SetSortByClosestPoint(true);</item>
/// <item>a shell composite: AlphaShellComposite::Update = the mean of its shells' WorldBound.Center . dir, no radius.</item>
/// </list>
/// The renderer makes that key itself for every camera (<see cref="NativeSort"/>) from a sphere each draw is given once, in the
/// draw's own space: the bound, or for a composite its box centre with no radius. It goes with the draw from then on, so a cube
/// placed in a home or on a plot needs nothing when it turns. The constant camera . dir term of the client's dot product drops
/// out of every comparison.
/// </summary>
public static class AlphaSort
{
    public sealed class Entry
    {
        public GeometryInstance3D Node;
        /// <summary>The client's world bound in the field's local (Z-up) space; Radius 0 for a composite.</summary>
        public Vector3 Center;
        public float Radius;
        /// <summary>A composite's key point is its draw box centre, so Center is ignored.</summary>
        public bool Composite;
        /// <summary>A plain entry's model bound (shared with the mesh), so its world bound can be rebuilt in another member order.</summary>
        internal float[] Bound;
        /// <summary>The bound the engine has for the draw, in the draw's own space (<see cref="Give(Entry, Node3D)"/>).</summary>
        internal Vector3 GivenCenter;
        internal float GivenRadius;
        internal bool Given;
    }

    /// <summary>Gives the engine the bounds of a built field's draws, all somewhere under <paramref name="space"/>.</summary>
    public static void Give(List<Entry> entries, Node3D space)
    {
        if (!NativeSort.On) return;
        foreach (var e in entries) Give(e, space);
    }

    static void Give(Entry e, Node3D space)
    {
        if (e.Composite) (e.GivenCenter, e.GivenRadius) = (BoxCenter(e.Node), 0f);
        else
        {
            // the entry's bound is the field's: the draw's own place and scale are taken out of it
            var at = Under(e.Node, space);
            if (Volume.Has(at)) (e.GivenCenter, e.GivenRadius) = (at.AffineInverse() * e.Center, e.Radius / at.Basis.Scale.X);
            // scaled to nothing: the model's own bound, which is right again when it grows
            else (e.GivenCenter, e.GivenRadius) = e.Bound is { } b ? (new Vector3(b[0], b[1], b[2]), b[3]) : (Vector3.Zero, 0f);
        }
        e.Given = true;
        NativeSort.Sphere(e.Node.GetInstance(), e.GivenCenter, e.GivenRadius);
    }

    /// <summary>
    /// A draw that joins a running field, a placed cube's (CreateCube's entity is an alpha object as any other), with its bound in
    /// its own space (a shell composite, or a draw with no bound: its box centre and no radius).
    /// </summary>
    public static void Give(GeometryInstance3D node, Vector3 center, float radius)
    {
        if (NativeSort.On) NativeSort.Sphere(node.GetInstance(), center, radius);
    }

    // the custom box when one is set: an own composite's shared box
    internal static Vector3 BoxCenter(GeometryInstance3D node)
    {
        var custom = node.CustomAabb;
        if (custom.Size != Vector3.Zero) return custom.GetCenter();
        return (node is MultiMeshInstance3D { Multimesh: { } mm } ? InstanceRows.Box(mm) : node.GetAabb()).GetCenter();
    }

    /// <summary>The entry of a draw that stands for part of <paramref name="of"/>'s from now on, at the same place (the copies of a
    /// batch that stopped moving): the batch's bound, whichever of its copies are here.</summary>
    internal static Entry Twin(Entry of, GeometryInstance3D node)
    {
        if (of.Given) NativeSort.Sphere(node.GetInstance(), of.GivenCenter, of.GivenRadius);
        return new Entry
        {
            Node = node, Center = of.Center, Radius = of.Radius, Composite = of.Composite, Bound = of.Bound,
            GivenCenter = of.GivenCenter, GivenRadius = of.GivenRadius, Given = of.Given,
        };
    }

    /// <summary>The transform of <paramref name="node"/> under <paramref name="above"/>, a node over it; in the tree or not.</summary>
    internal static Transform3D Under(Node3D node, Node above)
    {
        var t = node.Transform;
        for (var p = node.GetParent(); p != null && p != above; p = p.GetParent())
            if (p is Node3D n) t = n.Transform * t;
        return t;
    }

    /// <summary>
    /// The client's world bound of one alpha object: the mesh's model bound (NiMesh "Bounding Sphere") moved by each member's
    /// world transform (NiBound::Update: c = s R c0 + T, r = s r0), then merged in member order with NiBound::Merge, skipping
    /// members of radius 0 after the first (NiInstancingMeshModifier::GatherInstanceNodeTransforms). One member is a plain
    /// entity's own NiMesh world bound.
    /// </summary>
    public static (Vector3 center, float radius) WorldBound(float[] bound, IEnumerable<Transform3D> members)
    {
        var c0 = new Vector3(bound[0], bound[1], bound[2]);
        bool first = true;
        Vector3 c = default; float r = 0;
        foreach (var w in members)
        {
            var bc = w * c0;
            float br = w.Basis.Scale.X * bound[3];
            if (first) { c = bc; r = br; first = false; continue; }
            if (br != 0) (c, r) = Merge(c, r, bc, br);
        }
        return (c, r);
    }

    /// <summary>NiBound::Merge (NiBound_Win32.cpp): this = (c, r), pBound = (bc, br).</summary>
    internal static (Vector3, float) Merge(Vector3 c, float r, Vector3 bc, float br)
    {
        var diff = c - bc;
        float lengthSqr = diff.Dot(diff);
        float deltaRad = br - r;
        float deltaRadSqr = deltaRad * deltaRad;
        if (deltaRad >= 0f)
        {
            if (deltaRadSqr >= lengthSqr) return (bc, br);
        }
        else if (deltaRadSqr >= lengthSqr) return (c, r);
        float length = Mathf.Sqrt(lengthSqr);
        if (length > 1e-6f) c = bc + (length - deltaRad) / (2f * length) * diff;
        return (c, 0.5f * (br + length + r));
    }
}

/// <summary>
/// The client's alpha key for blended character meshes (NPCs, the player, worn items), as <see cref="AlphaSort"/> gives the
/// field's: the render list processor sorts every alpha object on ComputeDepth = WorldBound.Center . dir - WorldBound.Radius
/// (MS2RenderListProcessor, SetSortByClosestPoint), characters and field alike. The engine makes the key of each mesh
/// (<see cref="NativeSort"/>) from what it is given here once, and from the transform and bone poses it draws the mesh with:
/// <list type="bullet">
/// <item>skinned with RECOMPUTE_BOUNDS (ModelMesh.BoneBounds): each skin bone's bound moved by the bone's pose and merged in
/// skin bone order (NiSkinningMeshModifier::UpdateModelBounds, NiSkinningMeshModifier.cpp:1036-1056; NiBound::Merge),
/// then placed by the mesh's transform (ModelMesh.BoneBoundsToRoot);</item>
/// <item>skinned without it: the mesh's model bound at the mesh node (ModelMesh.BoundToRoot) under the skeleton;</item>
/// <item>rigid: the model bound at the mesh's own world transform (NiBound::Update); on the posed route, where AnimBake.Apply
/// takes a rigid mesh off its bone attachment and the engine moves its vertices, at the bone's pose times the mesh's transform
/// under the attachment (<see cref="Rebox(MeshInstance3D, Skeleton3D, int, Transform3D)"/>), as the attachment put it.</item>
/// </list>
/// An opaque mesh is an alpha object only while SetNodeAlpha (alphaanimation.cpp:478-545) has turned its blending on: one
/// NodeFade swaps into the blended form (ModelBuilder.Attached marks it) is kept aside at <see cref="Register"/> and sorted
/// from the fade's start to its restore (<see cref="Join"/>, <see cref="Leave"/>), so the faded parts of a model get their
/// own keys rather than Godot's tie (a posed model's parts share one box: drawn in any order, with depth written, they hid
/// one another by turns).
/// A worn item's mesh node transform is its own file's, under the body's skeleton.
/// </summary>
public static class CharacterAlphaSort
{
    internal sealed class Item
    {
        public Skeleton3D Skel;           // skinned, or moved by one of its bones
        public Transform3D ToSkel;        // skinned: the bound's frame relative to the skeleton
        public Vector3 Center;            // the model bound
        public float Radius;
        public int[] Bones;               // RECOMPUTE_BOUNDS: the skeleton bone of each of Model.BoneBounds
        public int Bone = -1;             // a posed rigid mesh taken off its bone attachment: the bone the engine moves it with
        public Transform3D Local;         // and its transform under that attachment
        public ModelMesh Model;           // skinned
        public bool Swapped;              // an opaque mesh NodeFade swaps: listed only while its fade is on
        public bool Listed;               // sorted by its bound now
        public NativePoses.Slot Row;      // the place in the engine's poses its bound was given to (Give)
        public bool Given;                // the engine has its bound
    }

    // every registered mesh, listed or kept aside (a swapped opaque mesh with no fade on); an entry goes with its mesh
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<MeshInstance3D, Item> byNode = new();

#if MS2_TESTHOOKS
    /// <summary>The meshes sorted by their bounds now (checks).</summary>
    internal static IEnumerable<KeyValuePair<MeshInstance3D, Item>> Listed()
    {
        foreach (var kv in byNode)
            if (kv.Value.Listed && GodotObject.IsInstanceValid(kv.Key)) yield return kv;
    }
#endif

    /// <summary>Registers a character mesh that has a model bound: a blended one (ModelMesh.Blend not Opaque) is sorted from
    /// now on; an opaque one NodeFade swaps (<see cref="NodeFade.Swap"/>, set before this) is kept aside until its fade starts
    /// (<see cref="Join"/>).</summary>
    public static void Register(MeshInstance3D mi, ModelMesh m, Skeleton3D skel, System.Func<int, int> skelBone)
    {
        if (m.Bound == null || !NativeSort.On) return;
        bool swapped = m.Blend == BlendForm.Opaque;
        if (swapped && !mi.HasMeta(NodeFade.Swap)) return;
        var it = new Item { Center = new Vector3(m.Bound[0], m.Bound[1], m.Bound[2]), Radius = m.Bound[3], Swapped = swapped };
        if (m.Skinned && skel != null)
        {
            it.Skel = skel;
            it.Model = m;
            it.ToSkel = ModelBuilder.ToGodot(m.BoundToRoot);
            if (m.BoneBounds is { Count: > 0 } bb)
            {
                var bones = new int[bb.Count];
                int boneCount = skel.GetBoneCount();
                bool all = true;
                for (int i = 0; i < bb.Count && all; i++) all = (uint)(bones[i] = skelBone(bb[i].Bone)) < (uint)boneCount;
                if (all)
                {
                    it.Bones = bones;
                    it.ToSkel = ModelBuilder.ToGodot(m.BoneBoundsToRoot);
                }
            }
        }
        byNode.AddOrUpdate(mi, it);
        if (swapped) return;
        it.Listed = true;
        Give(mi, it);
    }

    /// <summary>A model mesh's bone spheres (ModelMesh.BoneBounds, in skin bone order) as the engine takes them: under the skin's
    /// binds, and under the bones.</summary>
    internal sealed class Spheres { public int[] Binds; public float[] OnBinds, OnBones; }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ModelMesh, Spheres> spheresOf = new();

    /// <summary>The spheres on the binds of <paramref name="skin"/> (null: only those on the bones); every skin of a model mesh has
    /// the same bind poses (ModelBuilder.BindOf).</summary>
    internal static Spheres SpheresOf(ModelMesh m, Skin skin)
    {
        var bb = m.BoneBounds;
        var s = spheresOf.GetValue(m, static m =>
        {
            var at = new float[m.BoneBounds.Count * 4];
            for (int i = 0; i < m.BoneBounds.Count; i++) System.Array.Copy(m.BoneBounds[i].Bound, 0, at, i * 4, 4);
            return new Spheres { OnBones = at };
        });
        if (skin != null) lock (s) OnBinds(s, m, skin);   // two models of one mesh can be built at once
        return s;
    }

    static void OnBinds(Spheres s, ModelMesh m, Skin skin)
    {
        if (s.Binds != null) return;
        var bb = m.BoneBounds;
        var used = ModelBuilder.JointMap(m)?.Used;
        var binds = new int[bb.Count];
        s.OnBinds = new float[bb.Count * NativeSort.BindFloats];
        for (int i = 0; i < bb.Count; i++)
        {
            binds[i] = used == null ? bb[i].Bone : System.Array.IndexOf(used, bb[i].Bone);
            var b = bb[i].Bound;
            NativeSort.BindSphere(skin.GetBindPose(binds[i]), new Vector3(b[0], b[1], b[2]), b[3], System.MemoryExtensions.AsSpan(s.OnBinds, i * NativeSort.BindFloats));
        }
        s.Binds = binds;
    }

    /// <summary>
    /// Gives the engine a listed mesh's bound (<see cref="NativeSort"/>), in the mesh's own space: once when it is listed, and
    /// again only when it changes between a skeleton and the engine's poses (<see cref="Rebox(MeshInstance3D)"/>). The renderer
    /// moves it with the mesh and its bones.
    /// </summary>
    static void Give(MeshInstance3D mi, Item it, bool again = true)
    {
        var id = mi.GetInstance();
        NativePoses.Slot row = null;
        // a body that has given its place back is not drawn from it: what its meshes were given stays
        if (BakedPlayer.Owners.TryGetValue(mi, out var player) && (row = player.Row) == null) return;
        if (it.Given && !again && it.Row == row) return;
        if (it.Row != null && it.Row != row) { it.Row.Unsort(id); it.Row = null; }
        // a rigid mesh the engine does not move by a bone is drawn at its own node
        bool onBone = row != null && it.Bone >= 0;
        var frame = Transform3D.Identity;
        if (it.Model != null || onBone)
        {
            var at = AlphaSort.Under(mi, it.Skel);
            // scaled to nothing: not seen, and given its bound at the next change
            if (!Volume.Has(at)) { it.Given = false; return; }
            frame = at.AffineInverse() * (onBone ? Transform3D.Identity : it.ToSkel);
        }
        it.Given = true;
        it.Row = row;
        if (row != null && it.Bones != null) row.Sort(id, it.Bones, SpheresOf(it.Model, null).OnBones, frame);
        else if (onBone)
        {
            var c = it.Local * it.Center;
            row.Sort(id, [it.Bone], [c.X, c.Y, c.Z, ScaleX(it.Local.Basis) * it.Radius], frame);
        }
        else if (it.Bones != null && mi.Skin is { } skin)
        {
            var s = SpheresOf(it.Model, skin);
            NativeSort.Bones(id, s.Binds, s.OnBinds, frame);
        }
        else NativeSort.Sphere(id, frame * it.Center, ScaleX(frame.Basis) * it.Radius);
    }

    /// <summary>A swapped opaque mesh's fade has started (NodeFade.Apply put its blended override on): it is sorted until
    /// <see cref="Leave"/>.</summary>
    public static void Join(MeshInstance3D mi)
    {
        if (!byNode.TryGetValue(mi, out var it) || !it.Swapped || it.Listed) return;
        it.Listed = true;
        Give(mi, it);
    }

    /// <summary>A swapped opaque mesh's fade has been restored (its own opaque material again): out of the list, with
    /// Godot's own depth back.</summary>
    public static void Leave(MeshInstance3D mi)
    {
        if (!byNode.TryGetValue(mi, out var it) || !it.Swapped || !it.Listed) return;
        it.Listed = false;
        if (it.Row != null) it.Row.Unsort(mi.GetInstance());
        else NativeSort.Clear(mi.GetInstance());
        it.Row = null;
        it.Given = false;
    }

    /// <summary>A posed body has taken or given back <paramref name="mi"/>'s place in the engine's poses (AnimBake.Apply, RemotePoses):
    /// its bound goes with the bones it is drawn on now.</summary>
    public static void Rebox(MeshInstance3D mi)
    {
        if (byNode.TryGetValue(mi, out var it) && it.Listed) Give(mi, it, again: false);
    }

    /// <summary>
    /// <see cref="Rebox(MeshInstance3D)"/> for a rigid mesh AnimBake.Apply has taken off its bone attachment: the engine now moves
    /// its vertices by <paramref name="bone"/> of <paramref name="skel"/> times <paramref name="local"/> (its transform under
    /// the attachment, the engine's entry for it), so its bound follows that bone rather than the plain node left in place.
    /// </summary>
    public static void Rebox(MeshInstance3D mi, Skeleton3D skel, int bone, Transform3D local)
    {
        if (!byNode.TryGetValue(mi, out var it) || it.Bones != null || it.Model != null || skel == null || bone < 0) return;
        it.Skel = skel;
        it.Bone = bone;
        it.Local = local;
        if (it.Listed) Give(mi, it);
    }

    /// <summary><c>Basis.Scale.X</c>, the same sums without the indexers.</summary>
    internal static float ScaleX(in Basis b)
    {
        Vector3 a = b.Row0, m = b.Row1, z = b.Row2;
        float det = a.X * (m.Y * z.Z - m.Z * z.Y) + a.Y * (m.Z * z.X - m.X * z.Z) + a.Z * (m.X * z.Y - m.Y * z.X);
        return Mathf.Sign(det) * new Vector3(a.X, m.X, z.X).Length();
    }
}
