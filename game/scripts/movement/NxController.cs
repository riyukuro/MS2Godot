// The move (Move, MoveCharacter, DoSweepTest, CollisionResponse) is a changed C# port of the character controller of
// NVIDIA PhysX 4.1 (https://github.com/NVIDIAGameWorks/PhysX, commit a2c0428acab6,
// physx/source/physxcharacterkinematic/src/CctCharacterController.cpp), whose licence follows. The changes are named at
// their places below; the rest of the file is MS2Godot's own.
//
// Redistribution and use in source and binary forms, with or without
// modification, are permitted provided that the following conditions
// are met:
//  * Redistributions of source code must retain the above copyright
//    notice, this list of conditions and the following disclaimer.
//  * Redistributions in binary form must reproduce the above copyright
//    notice, this list of conditions and the following disclaimer in the
//    documentation and/or other materials provided with the distribution.
//  * Neither the name of NVIDIA CORPORATION nor the names of its
//    contributors may be used to endorse or promote products derived
//    from this software without specific prior written permission.
//
// THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS ''AS IS'' AND ANY
// EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
// IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR
// PURPOSE ARE DISCLAIMED.  IN NO EVENT SHALL THE COPYRIGHT OWNER OR
// CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL,
// EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO,
// PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR
// PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY
// OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
// (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
// OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
//
// Copyright (c) 2008-2021 NVIDIA Corporation. All rights reserved.
// Copyright (c) 2004-2008 AGEIA Technologies, Inc. All rights reserved.
// Copyright (c) 2001-2004 NovodeX AG. All rights reserved.

using Godot;
using V = Ms2Godot.Movement.CapsuleCast.V;

namespace Ms2Godot.Movement;

/// <summary>
/// The client's character controller move, as GameObjectController::CreateController sets it up (@0x14123f5b0: a capsule,
/// skin 0.01 m, slopeLimit cos 50 deg, stepOffset 0.3 m, the easy climbing mode) and GameObjectController::Move calls it
/// (@0x14123ff80: minDist 1e-6 m, sharpness 1). The client is linked with PhysX 2.8.4's controller library; the code here
/// follows the later form of that controller which NVIDIA published, PhysX 4.1's. A bare ":n" below is a line of its
/// CctCharacterController.cpp. Controller::move (:2218) runs SweepTest::moveCharacter (:1641), an up / side / down sweep of
/// the body's own shape, and when the down pass lands on a triangle steeper than the slope limit it runs the move again from
/// the start as the "walk experiment". The sweeps themselves are exact casts of the capsule (<see cref="CapsuleSweep"/>).
/// Where the client moves differently from the published code, the place says so and names the check that shows it: the
/// courses of res://tests/movement_reference.tscn, whose places were measured on the client's library, and the recorded
/// walks (docs/movement-check.md).
/// </summary>
public sealed class NxController
{
    /// <summary>The passes that touched something in the last move (PxControllerCollisionFlag, PxController.h:103-105).</summary>
    [System.Flags]
    public enum Hit { None = 0, Sides = 1, Up = 2, Down = 4 }

    const int MaxIter = 10;                     // MAX_ITER (:57, :1662)
    const float MinDist = 1e-6f * 100f;         // GameObjectController::Move passes 1e-6 m

    readonly CharacterBody3D body;
    readonly Rid bodyRid;                       // the body's for its whole life (CollisionObject3D)
    readonly CollisionShape3D shapeNode;
    readonly float skin = MoveConfig.SkinWidth;
    readonly float slopeLimit = Mathf.Cos(Mathf.DegToRad(MoveConfig.SlopeLimitDeg));

    /// <summary>
    /// Bodies this controller's sweeps pass through: the body's own kinematic box (a mount's), which starts inside its capsule.
    /// A shape a sweep starts in is no hit (:772, the initial overlap discarded).
    /// </summary>
    public Rid IgnoreBody;

    // One query and one exclude list for this controller's overlap tests, reused: a new RefCounted query and Array per test is
    // finalizable garbage on every physics tick.
    readonly PhysicsShapeQueryParameters3D shapeQuery = new();
    readonly Godot.Collections.Array<Rid> excludeList = new();

    PhysicsShapeQueryParameters3D Query(uint mask)
    {
        excludeList.Clear();
        excludeList.Add(bodyRid);
        var q = shapeQuery;
        q.Shape = shapeNode.Shape;
        q.CollisionMask = mask;
        q.Exclude = excludeList;
        q.Margin = 0;
        q.Motion = Vector3.Zero;
        return q;
    }

    /// <summary>ShapeHitCallback: a shape (not another controller) the side or down pass touched, in the order touched,
    /// as its body and the body's shape index.</summary>
    public System.Action<GodotObject, int> ShapeHit;

    /// <summary>Groups (collision layer bits) left out of the sweep: GameObjectController m_nIgnoreGroups, applied by the
    /// next <see cref="Move"/>.</summary>
    public uint IgnoreGroups { get; set; }

    /// <summary>The body mask writes so far. The sweep reads the body's own mask, so a move's groups go on it;
    /// setting a body's mask moves every shape in the broadphase and wakes the body (GodotCollisionObject3D::_shape_changed),
    /// too slow to do per sweep, so a move writes it only when its groups differ from the last move's.</summary>
    public int MaskWrites { get; private set; }
    uint applied, groups;

    /// <summary>move(disp, m_nGroups & ~nExclude & ~m_nIgnoreGroups) (GameObjectController::Move, physxhelpers.cpp:213-220):
    /// the groups left out of this move on the body's mask, written only when they changed.</summary>
    void ApplyGroups(uint off)
    {
        if (off == applied) return;
        if (applied == 0) groups = body.CollisionMask;
        applied = off;
        body.CollisionMask = groups & ~off;
        MaskWrites++;
    }

    /// <summary>onControllerHit (0x140cfaec0) in the last move: the side or down pass touched another controller (the up
    /// pass runs with the callbacks off, :1766-1769; the published code has since turned them on, :1770-1774).</summary>
    public bool HitController { get; private set; }

    /// <summary>Ours: the last move's up pass touched another controller (its callbacks are off, so
    /// <see cref="HitController"/> leaves it out). A jump's rise under another character is no ceiling.</summary>
    public bool UpHitController { get; private set; }

    // the body's position through a move: read once, written once at its end. The sweeps take their start from here,
    // not from the body, and no hit handler reads the body's position. In doubles, and kept from move to move while nobody else
    // moves the body, as the original's controller holds its own (PxExtendedVec3, PxExtended.h:52-56): a sum of floats runs
    // 0.02 units a second away far from the origin, enough to rest on an edge that the original just passes
    V position;
    Vector3 written;                            // the body's place after the last move, as the node has it

    // SweepTest state
    bool validateCallback, walkExperiment, normalizeResponse, hitNonWalkable, validTri;
    Vector3 touchedNormal;

    /// <param name="faces">the field's mesh face cache (<see cref="FaceGrids"/>), shared by every controller in the field;
    /// null gives this controller a cache of its own (a test's single body)</param>
    public NxController(CharacterBody3D body, CollisionShape3D shape, FaceGrids faces = null)
    {
        this.body = body;
        bodyRid = body.GetRid();
        shapeNode = shape;
        if (shape.Shape is not CapsuleShape3D) throw new ArgumentException("the controller moves a capsule", nameof(shape));
        faceGrids = faces ?? new FaceGrids();
    }

    /// <summary>Controller::move (:2218, the two runs :2474-2494): the body is moved by <paramref name="disp"/>, the
    /// groups in <see cref="IgnoreGroups"/> and <paramref name="exclude"/> (Move's nExcludeGroups, this move only) left out.</summary>
    public Hit Move(Vector3 disp, uint exclude = 0)
    {
        ApplyGroups(IgnoreGroups | exclude);
        var place = body.GlobalPosition;
        if (place != written) position = place;
        var backup = position;
        HitController = false;
        UpHitController = false;
        walkExperiment = false;
        var flags = MoveCharacter(disp);
        if (hitNonWalkable)
        {
            // :2477-2494: from the start again as the walk experiment, slower but the best its author found (:2479)
            walkExperiment = true;
            position = backup;
            flags = MoveCharacter(disp);
            walkExperiment = false;
        }
        if (disp != Vector3.Zero) body.GlobalPosition = (Vector3)position;      // no pass runs for a zero move
        written = body.GlobalPosition;
        return flags;
    }

    /// <summary>SweepTest::moveCharacter (:1641-1960); Y is the up direction.</summary>
    Hit MoveCharacter(Vector3 direction)
    {
        hitNonWalkable = false;
        var flags = Hit.None;
        float stepOffset = MoveConfig.StepOffset;
        double originalHeight = position.Y;
        if (direction.Y > 0) stepOffset = 0;                                    // :1675-1691, no auto-step when rising

        var up = Vector3.Zero;
        var down = Vector3.Zero;
        if (direction.Y < 0) down.Y = direction.Y; else up.Y = direction.Y;   // :1697-1720
        var side = new Vector3(direction.X, 0, direction.Z);
        if (side != Vector3.Zero) up.Y += stepOffset;                         // :1722-1734

        // UP PASS (:1750-1797): no callbacks; skipped by the walk experiment (:1776-1778). Always the full iterations: the
        // published code gives a move with a side part only one (:1756-1760), but the client's body slides on along what it
        // meets overhead then too (course ceiling_130_walk)
        validateCallback = false;
        int n;
        if (!walkExperiment && DoSweepTest(up, MaxIter, out n, false, MinDist, upPass: true) && n > 0)
        {
            flags |= Hit.Up;
            // clamp the step offset so the down pass doesn't undo more than was done (:1787-1793)
            float delta = (float)(position.Y - originalHeight);
            if (delta < stepOffset) stepOffset = delta;
        }

        // SIDE PASS (:1799-1815)
        validateCallback = true;
        if (DoSweepTest(side, MaxIter, out n, false, MinDist) && n > 0) flags |= Hit.Sides;

        // DOWN PASS (:1836-1887): one iteration, so no sliding (:1664-1665)
        if (side != Vector3.Zero) down.Y -= stepOffset;                       // :1845-1848, undo the artificial up motion
        if (DoSweepTest(down, 1, out n, true, MinDist) && n > 0)
            flags |= Hit.Down;                                                  // the easy climbing mode: no test of :1872-1884

        // the slope test (:1891-1924, testSlope CctUtils.h:40-44) on the touched triangle's own normal
        // (USE_CONTACT_NORMAL_FOR_SLOPE_TEST is off, CctCharacterController.h:33). The published code asks too that the
        // triangle reaches higher than the step offset over the body's foot (:1907, :1919); the client turns a body back on a
        // low steep triangle as well (courses leaning_*_jump and slope_mesh_*_jump, and the recorded walks), so there is no
        // such condition here. Only a falling move is tested, the older form it keeps as a comment (:1895); its live line
        // takes a level move too, and leaves out a triangle met after another controller (:1897). No check tells these apart
        if (validTri && direction.Y < 0 && touchedNormal.Y >= 0 && touchedNormal.Y < slopeLimit)
        {
            hitNonWalkable = true;
            if (!walkExperiment) return flags;                                  // :1923-1924, run again by Controller::move
            normalizeResponse = true;                                           // :1930-1954
            double pos = position.Y;
            float recover = (float)(pos > originalHeight ? pos - originalHeight : 0) + Mathf.Abs(direction.Y);
            float md = recover < MinDist ? recover / MaxIter : MinDist;
            DoSweepTest(new Vector3(0, -recover, 0), MaxIter, out _, false, md);
            normalizeResponse = false;
        }
        return flags;
    }

    /// <summary>SweepTest::doSweepTest (:1348-1635): true when the body moved at least once.</summary>
    bool DoSweepTest(Vector3 direction, int maxIter, out int nbCollisions, bool downPass, float minDist, bool upPass = false)
    {
        nbCollisions = 0;
        if (direction == Vector3.Zero) return false;
        bool hasMoved = false;
        validTri = false;
        var current = position;
        var target = current + direction;
        while (maxIter-- > 0)
        {
            var dir = target - current;
            double length = Math.Sqrt(dir.Len2);
            if (length <= minDist) break;                                       // :1396
            dir *= 1 / length;
            // Quake 2's rule (:1401-1403): a move turned against its first direction ends, or it would shake in sloping corners
            if (dir.Dot(direction) <= 0) break;
            hasMoved = true;

            // the closest contact within the move plus one skin (:1408-1417)
            var cc = Sweep(current, dir, length + skin);
            if (cc is not { } c)
            {
                current = target;
                break;
            }
            bool controller = IsController(c.Collider);
            if (controller)
            {
                // another character controller: UserHitCallback, which leaves the shape hit report alone; a first down hit
                // on one gets more iterations so the body slides off it (:1580-1591)
                if (validateCallback) HitController = true;
                else if (upPass) UpHitController = true;
                if (downPass && nbCollisions == 0) maxIter += 9;
            }
            else
            {
                // the triangle the slope test takes (:1518-1548). The published code takes one of a static body only
                // (:1526), here one of any mesh counts: the field's bodies are static ones, so no check tells the two apart
                if (c.Mesh) { validTri = true; touchedNormal = c.FaceNormal; }
                if (validateCallback && c.Collider != null) ShapeHit?.Invoke(c.Collider, c.Shape);
            }
            nbCollisions++;
            if (c.Distance > skin) current += dir * (c.Distance - skin);        // :1597-1600, stop one skin short along the move

            var normal = c.Normal;
            if (walkExperiment)
            {
                // no upward part, so the auto-step can't lift the body over it (:1609-1620)
                normal = new V(normal.X, 0, normal.Z).Normalized();
            }
            CollisionResponse(ref target, current, dir, normal);
        }
        position = current;
        return hasMoved;
    }

    /// <summary>
    /// Ours, not the controller's (the "stick to stairs and slopes" option): after a move whose down pass found nothing, one
    /// sweep straight down by up to <paramref name="maxDrop"/>. The down pass only takes back the step offset's lift and the
    /// frame's gravity, so a body walking down stairs or a slope leaves the ground on most frames. A floor within reach
    /// that the down pass itself would stand on takes the body down to it, one skin short, and is reported to
    /// <see cref="ShapeHit"/> as the down pass reports its hit: not another controller, not the face of a mesh triangle
    /// steeper than the slope limit (the triangle test of <see cref="MoveCharacter"/>), and only while the floor under the
    /// body's centre (<paramref name="floorY"/>, the caller's ray; NaN for none) lies no more than <paramref name="maxDrop"/>
    /// and <see cref="LedgeSlack"/> under the point the sweep touched. So a step's nose (the round bottom past it, the next
    /// tread one step below) holds the body, while a ledge's edge whose floor lies deeper does not: that walk falls as before.
    /// A graze on the side of the step just left goes on from there (<see cref="SideContact"/>).
    /// </summary>
    /// <returns>true when the body now stands on a floor</returns>
    public bool SnapDown(float maxDrop, float floorY, uint exclude = 0)
    {
        // standing on or under another character the moves pass through characters (IgnoreGroups, Move's :231/:233): the
        // snap never takes the body off one (a sweep through it would drop the body as deep as the floor under it)
        if (!(maxDrop > 0) || float.IsNaN(floorY) || IgnoreGroups != 0) return false;
        ApplyGroups(IgnoreGroups | exclude);
        var from = body.GlobalPosition;
        float reach = maxDrop + skin;
        if (Sweep(from, Vector3.Down, reach) is not { } c || IsController(c.Collider)) return false;
        float dist = (float)c.Distance;
        bool side = false;
        var away = Vector3.Zero;
        if (c.Normal.Y <= SideContact)
        {
            // the round bottom grazing the riser of the step just left, a skin off its side: the floor is under that edge,
            // so the sweep goes on from the graze one skin off the riser
            away = new Vector3((float)c.Normal.X, 0, (float)c.Normal.Z);
            if (away.LengthSquared() < 1e-6f) return false;
            away = away.Normalized() * skin;
            float d0 = Mathf.Max(dist - skin, 0);
            if (Sweep(from + Vector3.Down * d0 + away, Vector3.Down, reach - d0) is not { } next
                || IsController(next.Collider) || next.Normal.Y <= SideContact) return false;
            c = next;
            dist = d0 + (float)next.Distance;
            side = true;
        }
        // a face contact on a triangle steeper than the slope limit is no floor; an edge contact (the round bottom on a step's
        // nose, whose triangle may be the riser) is, as the down pass stands on it
        if (c.Mesh && c.FaceNormal.Y < slopeLimit && c.Normal.Dot(c.FaceNormal) > FaceContact) return false;
        float drop = Mathf.Max(dist - skin, 0);
        float touchY = from.Y - drop + MoveConfig.Radius * (1 - (float)c.Normal.Y);   // the round bottom's touched point
        if (floorY < touchY - maxDrop - LedgeSlack) return false;
        if (drop > 0) body.GlobalPosition = from + Vector3.Down * drop;
        // the body stays where the graze was, touching the riser it left; one skin off it must be clear (a real wall stays),
        // and so must the body itself where it now stands, but for the touch: a tenth of a skin off the riser (a riser
        // leaning out at its foot reaches under the graze and into the body)
        if (side && (OverlapsAt(new Transform3D(Basis.Identity, body.GlobalPosition + away), uint.MaxValue)
                     || OverlapsAt(new Transform3D(Basis.Identity, body.GlobalPosition + away * TouchSlack), body.CollisionMask)))
        {
            body.GlobalPosition = from;
            return false;
        }
        if (c.Collider != null) ShapeHit?.Invoke(c.Collider, c.Shape);
        return true;
    }

    /// <summary>A snap contact whose normal rises no more than this is a side graze, not a floor.</summary>
    const float SideContact = 0.05f;

    /// <summary>The share of a skin off a grazed riser at which the landed body must be clear: the graze leaves it touching
    /// the riser, which an overlap test counts; a riser that reaches into the body does not clear there.</summary>
    const float TouchSlack = 0.1f;

    /// <summary>The floor under the body may lie this much deeper than the step offset under the touched nose and still be a
    /// step: a step exactly the offset high (Tria's 30) with the skins and rounding. A ledge deeper than that falls.</summary>
    const float LedgeSlack = 2f;

    const float FaceContact = 0.999f;

    /// <summary>collisionResponse (:132-164, called at :1622-1624) with bump 0 and friction 1: what is left of the move,
    /// along the hit plane.</summary>
    void CollisionResponse(ref V target, in V current, in V dir, in V normal)
    {
        var reflect = (dir - normal * (2 * dir.Dot(normal))).Normalized();
        var tangent = reflect - normal * reflect.Dot(normal);
        double amplitude = Math.Sqrt((target - current).Len2);
        if (normalizeResponse) tangent = tangent.Normalized();
        target = current + tangent * amplitude;
    }

    /// <summary>
    /// GameObjectController::Move's checkOverlapCapsule(capsule, NX_ALL_SHAPES, 0xffffffff): the body's own shape where it
    /// stands, against every shape but its own (setCollision(false) around the test), with no skin. The test has no sides,
    /// so the field's one-sided mesh triangles count from behind too (<see cref="TwoSidedSpace"/>).
    /// </summary>
    public bool Overlaps()
    {
        var q = Query(uint.MaxValue);
        q.Transform = new Transform3D(Basis.Identity, body.GlobalPosition) * shapeNode.Transform;
        var world = body.GetWorld3D();
        return AnyShape(world, q) || TwoSidedSpace.Overlaps(world, shapeNode.Shape, q.Transform, uint.MaxValue);
    }

    /// <summary>The body's shape with the body at <paramref name="at"/> against every shape of a group in
    /// <paramref name="groups"/>, the field's mesh triangles from either side; the body's own shape is left out.</summary>
    public bool OverlapsAt(Transform3D at, uint groups)
    {
        var q = Query(groups);
        q.Transform = at * shapeNode.Transform;
        var world = body.GetWorld3D();
        return AnyShape(world, q) || TwoSidedSpace.Overlaps(world, shapeNode.Shape, q.Transform, groups);
    }

#if GODOT4_8_OR_GREATER
    // the non-allocating query (Godot 4.8): one result object shared by every controller; main thread only
    static readonly PhysicsIntersectShapeResult3D anyResult = new() { MaxIntersections = 1 };

    static bool AnyShape(World3D world, PhysicsShapeQueryParameters3D q) => world.DirectSpaceState.IntersectShapeInto(q, anyResult);
#else
    static bool AnyShape(World3D world, PhysicsShapeQueryParameters3D q)
    {
        using var found = (Godot.Collections.Array)world.DirectSpaceState.IntersectShape(q, 1);   // the underlying Array is tracked
        return found.Count > 0;
    }
#endif

    internal static bool IsController(GodotObject o) =>
        o is CharacterBody3D || o is Node n && n.HasMeta(MoveConfig.ControllerMeta);

    readonly struct Contact
    {
        public readonly double Distance;
        public readonly V Normal;
        public readonly Vector3 FaceNormal;
        public readonly GodotObject Collider;
        public readonly bool Mesh;
        public readonly int Shape;
        public Contact(double d, V n, GodotObject c, bool mesh, Vector3 face, int shape) { Distance = d; Normal = n; Collider = c; Mesh = mesh; FaceNormal = face; Shape = shape; }
    }

    /// <summary>The closest contact of the body's capsule along <paramref name="dir"/>, within <paramref name="length"/>: the
    /// exact sweep of <see cref="CapsuleSweep"/>, or <see cref="ManagedCapsuleSweep"/> on an engine without it. A shape the sweep
    /// starts in is passed.</summary>
    Contact? Sweep(V from, V dir, double length)
    {
        CapsuleSweep.Touch t;
        if (CapsuleSweep.There) { if (!CapsuleSweep.Run(bodyRid, IgnoreBody, from, dir, length, out t)) return null; }
        else if (!(managed ??= new(bodyRid, shapeNode, faceGrids)).Run(body.CollisionMask, IgnoreBody, from, dir, length, out t)) return null;
        var other = GodotObject.InstanceFromId(t.Collider);
        return new Contact(t.Distance, IsController(other) ? t.Normal : TouchedNormal(t, dir), other, t.Mesh, t.FaceNormal, t.Shape);
    }

    ManagedCapsuleSweep managed;

    /// <summary>The normal the client's sweep reports for a touch with the world. Not the surface's own: the line from the touched
    /// point to the centre of the round moved back along the move, by the skin's gap off a flat side, by the whole skin off an
    /// edge or a corner. So a slide along a wall loses up to 4 % of its way and an edge turns the body a little less. Measured
    /// from the original at seventeen angles each for a box's side, a triangle and an edge (exact to 0.001 of the skin); another
    /// controller's touch has the plain normal there.</summary>
    V TouchedNormal(in CapsuleSweep.Touch t, in V dir)
    {
        V n = t.Normal;
        return (n * MoveConfig.Radius - dir * (t.Flat ? skin * -dir.Dot(n) : skin)).Normalized();
    }

    /// <summary>
    /// A mesh shape's triangles in the shape's own space with a uniform grid over them: each cell lists, in the shape's order, the
    /// triangles whose box grown by <see cref="FaceEps"/> meets it, so a sweep reads the cells it meets instead of every face.
    /// Only <see cref="ManagedCapsuleSweep"/> uses it; our engine sweeps its own mesh tree.
    /// </summary>
    internal sealed class FaceGrid
    {
        const float FaceEps = 0.01f;            // room for the rounding of the sweep's box
        public readonly Vector3[] Faces;        // three corners per triangle as the shape holds them (v0, v2, v1)
        public readonly bool TwoSided;
        public readonly int[] CellStart, Tris;
        public readonly int[] Looked;           // per triangle, the last look that met it (one lies in several cells)
        public int Look;
        Vector3 min;
        float inv;
        int nx, ny, nz;

        public FaceGrid(Vector3[] faces, bool twoSided)
        {
            Faces = faces;
            TwoSided = twoSided;
            int tris = faces.Length / 3;
            Looked = new int[tris];
            var lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var hi = -lo;
            float size = 0;
            for (int t = 0; t < tris; t++)
            {
                Vector3 a = faces[t * 3], b = faces[t * 3 + 1], c = faces[t * 3 + 2];
                var tl = a.Min(b).Min(c); var th = a.Max(b).Max(c);
                lo = lo.Min(tl); hi = hi.Max(th);
                var e = th - tl;
                size += Mathf.Max(e.X, Mathf.Max(e.Y, e.Z));
            }
            if (tris == 0) { lo = hi = Vector3.Zero; }
            min = lo - Vector3.One * FaceEps;
            var ext = hi + Vector3.One * FaceEps - min;
            // cells about twice a mean triangle's size, at most 4 cells per triangle
            float cell = Mathf.Max(2f * size / Mathf.Max(tris, 1), 1f);
            while (true)
            {
                nx = Math.Max(1, (int)Mathf.Ceil(ext.X / cell)); ny = Math.Max(1, (int)Mathf.Ceil(ext.Y / cell)); nz = Math.Max(1, (int)Mathf.Ceil(ext.Z / cell));
                if ((long)nx * ny * nz <= 4L * tris + 64) break;
                cell *= 1.25f;
            }
            inv = 1f / cell;
            CellStart = new int[nx * ny * nz + 1];
            for (int pass = 0; pass < 2; pass++)
            {
                if (pass == 1)
                {
                    for (int i = 1; i < CellStart.Length; i++) CellStart[i] += CellStart[i - 1];
                    Tris = new int[CellStart[^1]];
                    for (int i = CellStart.Length - 1; i > 0; i--) CellStart[i] = CellStart[i - 1];
                    CellStart[0] = 0;
                }
                for (int t = 0; t < tris; t++)
                {
                    Vector3 a = faces[t * 3], b = faces[t * 3 + 1], c = faces[t * 3 + 2];
                    Index(a.Min(b).Min(c) - Vector3.One * FaceEps, out int x0, out int y0, out int z0);
                    Index(a.Max(b).Max(c) + Vector3.One * FaceEps, out int x1, out int y1, out int z1);
                    for (int z = z0; z <= z1; z++)
                        for (int y = y0; y <= y1; y++)
                            for (int x = x0; x <= x1; x++)
                            {
                                int i = (z * ny + y) * nx + x;
                                if (pass == 0) CellStart[i + 1]++;
                                else Tris[CellStart[i + 1]++] = t;
                            }
                }
            }
        }

        /// <summary>The cells a box meets, clamped to the grid (a triangle box meeting it is listed in one of them).</summary>
        public void Range(Vector3 lo, Vector3 hi, out int x0, out int y0, out int z0, out int x1, out int y1, out int z1)
        {
            Index(lo, out x0, out y0, out z0);
            Index(hi, out x1, out y1, out z1);
        }

        public int CellIndex(int x, int y, int z) => (z * ny + y) * nx + x;

        void Index(Vector3 p, out int x, out int y, out int z)
        {
            var q = (p - min) * inv;
            x = Math.Clamp((int)q.X, 0, nx - 1); y = Math.Clamp((int)q.Y, 0, ny - 1); z = Math.Clamp((int)q.Z, 0, nz - 1);
        }
    }

    readonly FaceGrids faceGrids;

    /// <summary>
    /// The grids (<see cref="FaceGrid"/>) of the field's mesh shapes, built at a shape's first touch by any controller: one per
    /// field (Field.FaceGrids), passed to the player's and every remote PC's controller, so N bodies on one large mesh build its
    /// grid once. The field clears it when it leaves the tree (a freed shape's RID may be reused).
    /// </summary>
    public sealed class FaceGrids
    {
        readonly System.Collections.Generic.Dictionary<Rid, FaceGrid> grids = new();

        public void Clear() => grids.Clear();

        internal FaceGrid Get(Rid shape)
        {
            if (grids.TryGetValue(shape, out var g)) return g;
            // GodotConcavePolygonShape3D::get_data: { faces, backface_collision }
            using var data = (Godot.Collections.Dictionary)PhysicsServer3D.ShapeGetData(shape);   // perf-ok: once per shape, kept here
            return grids[shape] = new FaceGrid((Vector3[])data["faces"], (bool)data["backface_collision"]);
        }
    }
}
