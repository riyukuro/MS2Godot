using System;
using Godot;
using V = Ms2Godot.Movement.CapsuleCast.V;

namespace Ms2Godot.Movement;

/// <summary>
/// The capsule sweep for an engine without MS2CapsuleSweep (stock Godot): the same answers, from shape queries for the solids
/// near the way and <see cref="CapsuleCast"/> against each, but for the border of an open one-sided mesh touched from behind
/// its face, which Godot's query leaves out. Slower than the engine's own. Collision exceptions between single
/// bodies are not read; no walking body has one. Main thread only.
/// </summary>
sealed class ManagedCapsuleSweep(Rid body, CollisionShape3D shapeNode, NxController.FaceGrids grids)
{
    /// <summary>Touches closer together than this along the sweep count as one: neighbour triangles that share the edge met.</summary>
    const double Same = 1e-3;
    /// <summary>Room round the sweep for the rounding of the world's floats.</summary>
    const float Room = 0.02f;

    readonly PhysicsShapeQueryParameters3D query = new();
    readonly BoxShape3D reachBox = new();
    readonly Godot.Collections.Array<Rid> exclude = new();
    Rid excluded;

    // the sweep under way
    CapsuleCast.Cast cast;
    CapsuleCast.Touch best;
    V face;
    double facing;
    ulong foundId;
    int foundShape, flags;

    static int room = 32;                       // solids per query, grown when a query fills it
    static Rid[] rids = new Rid[room];
    static int[] shapes = new int[room];
    static ulong[] ids = new ulong[room];

#if GODOT4_8_OR_GREATER
    static readonly PhysicsIntersectShapeResult3D result = new() { MaxIntersections = room };
#endif

    int Near()
    {
        var space = shapeNode.GetWorld3D().DirectSpaceState;
        while (true)
        {
#if GODOT4_8_OR_GREATER
            space.IntersectShapeInto(query, result);
            int n = result.GetIntersectionCount();
#else
            var found = space.IntersectShape(query, room);                      // perf-ok: Godot before 4.8 has no other form
            using var tracked = (Godot.Collections.Array)found;                 // the underlying Array is tracked
            int n = found.Count;
#endif
            if (n >= room)
            {
                room *= 2;
                rids = new Rid[room];
                shapes = new int[room];
                ids = new ulong[room];
#if GODOT4_8_OR_GREATER
                result.MaxIntersections = room;
#endif
                continue;
            }
            for (int i = 0; i < n; i++)
            {
#if GODOT4_8_OR_GREATER
                rids[i] = result.GetColliderRid(i);
                shapes[i] = result.GetColliderShape(i);
                ids[i] = result.GetColliderId(i);
#else
                using var d = found[i];
                rids[i] = (Rid)d[PhysicsKeys.Rid];
                shapes[i] = (int)d[PhysicsKeys.Shape];
                ids[i] = (ulong)d[PhysicsKeys.ColliderId];
#endif
            }
            return n;
        }
    }

    /// <summary>As <see cref="CapsuleSweep.Run"/>, against the groups in <paramref name="mask"/>.</summary>
    internal bool Run(uint mask, Rid ignore, V from, V dir, double length, out CapsuleSweep.Touch touch)
    {
        touch = default;
        var capsule = (CapsuleShape3D)shapeNode.Shape;
        var local = shapeNode.Transform;
        var half = local.Basis.Y * (capsule.Height * 0.5f - capsule.Radius);
        V start = from + local.Origin;
        cast = new() { Half = half, Radius = capsule.Radius, Dir = dir, Length = length };
        double l2 = cast.Dir.Len2;
        if (!(l2 > 0) || !(length >= 0) || !double.IsFinite(l2 + length + start.Len2)) return false;   // no way, or a place that is no number
        cast.Dir *= 1 / Math.Sqrt(l2);
        best = default;
        flags = 0;

        var way = (Vector3)(cast.Dir * cast.Length);
        var reach = half.Abs() + Vector3.One * (capsule.Radius + Room);
        var centre = (Vector3)start;
        query.CollisionMask = mask;
        if (exclude.Count == 0 || excluded != ignore)
        {
            exclude.Clear();
            exclude.Add(body);
            if (ignore.IsValid) exclude.Add(ignore);
            excluded = ignore;
            query.Exclude = exclude;
        }
        var box = new Aabb(centre - reach, reach * 2).Merge(new Aabb(centre + way - reach, reach * 2));

        // Godot leaves a one-sided mesh out of a query when the shortest way out of each of its triangles leads through the
        // back. So the box is centred on the start, which lies before the fronts, and reaches the end on both sides. It can
        // still miss a mesh whose border it juts over: the capsule itself asks again, every radius of the way up to where it would
        // stop. What stays unseen is the border of an open mesh touched from behind its face
        reachBox.Size = (reach + way.Abs()) * 2;
        // shapes enabled, moved or scaled since the last step wait for their place in the space, and a query does not ask for them. An
        // impulse does (GodotPhysicsServer3D::body_apply_central_impulse); one of nothing leaves the body as it is
        PhysicsServer3D.BodyApplyCentralImpulse(body, Vector3.Zero);
        query.Shape = reachBox;
        query.Margin = 0;
        query.Transform = new Transform3D(Basis.Identity, centre);
        Against(start, box);
        query.Shape = shapeNode.Shape;
        query.Margin = Room;
        for (double at = 0, end = best.Hit ? best.T : cast.Length; at < end && !(best.Hit && best.T <= at);)
        {
            at = Math.Min(at + capsule.Radius, best.Hit ? Math.Min(end, best.T) : end);
            query.Transform = new Transform3D(local.Basis, (Vector3)(start + cast.Dir * at));
            Against(start, box);
        }

        if (!best.Hit) return false;
        touch.Collider = foundId;
        touch.Distance = best.T;
        touch.Normal = (Vector3)best.Normal;
        touch.FaceNormal = (Vector3)face;
        touch.Shape = foundShape;
        touch.Flags = flags;
        if (touch.Mesh && FlatOn(face)) touch.Flags |= CapsuleSweep.TouchFlat;
        return true;
    }

    /// <summary>Casts the capsule against every solid the query meets; <paramref name="box"/> bounds the whole sweep.</summary>
    void Against(in V start, Aabb box)
    {
        int n = Near();
        for (int i = 0; i < n; i++)
        {
            var shape = PhysicsServer3D.BodyGetShape(rids[i], shapes[i]);
            using var state = PhysicsServer3D.BodyGetState(rids[i], PhysicsServer3D.BodyState.Transform);   // a tracked Variant
            var at = (Transform3D)state * PhysicsServer3D.BodyGetShapeTransform(rids[i], shapes[i]);
            V x = at.Basis.X, y = at.Basis.Y, z = at.Basis.Z, o = (V)at.Origin - start;
            switch (PhysicsServer3D.ShapeGetType(shape))
            {
                case PhysicsServer3D.ShapeType.Box:
                    using (var data = PhysicsServer3D.ShapeGetData(shape))
                    {
                        var e = (Vector3)data;                                  // half extents
                        ReadOnlySpan<V> axes = [x * e.X, y * e.Y, z * e.Z];
                        if (CapsuleCast.Box(cast, o, axes, ref best)) Solid(i, FlatOn(x) || FlatOn(y) || FlatOn(z));
                    }
                    break;
                case PhysicsServer3D.ShapeType.Capsule:
                    var (radius, height) = Size(shape);
                    if (CapsuleCast.Capsule(cast, o, y * (height * 0.5 - radius), radius, ref best)) Solid(i, false);
                    break;
                case PhysicsServer3D.ShapeType.ConcavePolygon:
                    Mesh(i, grids.Get(shape), at.AffineInverse() * box, x, y, z, o);
                    break;
            }
        }
    }

    static readonly System.Collections.Generic.Dictionary<Rid, (double Radius, double Height)> sizes = new();
    static ulong sizesFrame;

    /// <summary>Another character's capsule, read once a frame: a read makes a Dictionary.</summary>
    static (double Radius, double Height) Size(Rid shape)
    {
        ulong frame = Engine.GetProcessFrames() + Engine.GetPhysicsFrames();    // neither goes back, so a new frame is a new sum
        if (frame != sizesFrame) sizes.Clear();
        sizesFrame = frame;
        if (sizes.TryGetValue(shape, out var size)) return size;
        using var data = (Godot.Collections.Dictionary)PhysicsServer3D.ShapeGetData(shape);   // perf-ok: once a frame and capsule, stock engine only
        return sizes[shape] = ((float)data["radius"], (float)data["height"]);
    }

    void Solid(int at, bool flat)
    {
        face = best.Normal;
        (foundId, foundShape) = (ids[at], shapes[at]);
        flags = flat ? CapsuleSweep.TouchFlat : 0;
    }

    /// <summary>The touch lies flat on the face of that normal: not on an edge or corner that sticks out of its neighbours.</summary>
    bool FlatOn(in V normal) => best.Normal.Cross(normal).Len2 < 2e-8 * normal.Len2;

    void Mesh(int at, NxController.FaceGrid g, Aabb box, in V x, in V y, in V z, in V o)
    {
        g.Range(box.Position, box.End, out int x0, out int y0, out int z0, out int x1, out int y1, out int z1);
        int look = ++g.Look;
        for (int k = z0; k <= z1; k++)
            for (int j = y0; j <= y1; j++)
                for (int i = x0; i <= x1; i++)
                {
                    int cell = g.CellIndex(i, j, k);
                    for (int c = g.CellStart[cell], end = g.CellStart[cell + 1]; c < end; c++)
                    {
                        int t = g.Tris[c];
                        if (g.Looked[t] == look) continue;                      // met in another cell
                        g.Looked[t] = look;
                        Vector3 p = g.Faces[t * 3], q = g.Faces[t * 3 + 1], r = g.Faces[t * 3 + 2];
                        Triangle(at, g.TwoSided, o + x * p.X + y * p.Y + z * p.Z, o + x * q.X + y * q.Y + z * q.Z, o + x * r.X + y * r.Y + z * r.Z);
                    }
                }
    }

    void Triangle(int at, bool twoSided, in V a, in V b, in V c)
    {
        V n = (c - a).Cross(b - a);                                             // the front of Godot's winding
        double l2 = n.Len2;
        if (!(l2 > 0)) return;
        n *= 1 / Math.Sqrt(l2);
        double rate = n.Dot(cast.Dir);
        if (rate > 0)
        {
            if (!twoSided) return;
            n = -n;
            rate = -rate;
        }
        // a neighbour met at the same place still counts for the face normal, so the search goes a little past the best
        var t = best;
        t.T += Same;
        if (!CapsuleCast.Triangle(cast, a, b, c, n, twoSided, ref t)) return;
        bool same = best.Hit && Math.Abs(t.T - best.T) <= Same, wasMesh = (flags & CapsuleSweep.TouchMesh) != 0;
        if (!best.Hit || t.T < best.T)
        {
            best = t;
            if (same && facing < rate && wasMesh) return;                       // nearer by a hair, but the face met before faces the sweep more
        }
        else if (!same || rate >= facing || !wasMesh) return;
        face = n;
        facing = rate;
        (foundId, foundShape) = (ids[at], shapes[at]);
        flags = CapsuleSweep.TouchMesh | (twoSided ? CapsuleSweep.TouchTwoSided : 0);
    }
}
