using Godot;

namespace Ms2Godot.Movement;

/// <summary>
/// A skill magic guide's own body (<see cref="Ms2.Ui.Skills.IGuideMover"/>): CSkillMagicControlGuide has no vfunc_10 of its
/// own, so PCBase::vfunc_10 (@0x14166b550, pcbase.cpp:905-925) makes its controller: GameObjectController::CreateController
/// at the create point with m_unk_620's height 105 and radius 25 (pcbase.cpp:785), then SetGroups(0x389), the groups its
/// moves meet (0, 3, 7, 8, 9: the field, not the pcs' group 2 or the npcs' 4). Its steps are PCBase::vfunc_68 with
/// bNoVelocity (StateSkillMagicControl::vfunc_3, stateskillmagiccontrol.cpp:94): no gravity or fall step, the controller's
/// up / side / down move (<see cref="NxController.Move"/>), back to the old feet when the result is not finite, then the
/// world box's slide. Game axes in and out (x, y ground, z up); no allocation per move.
/// STILL-OPEN: the client's controller actor keeps the default collision group 0 (no SetCollisionGroup), which the pcs'
/// 0x399 sweeps meet; this body is on no layer, so nothing else bumps into it.
/// STILL-OPEN: vfunc_68's nFlags also take the owner's buff ignore groups (GetIgnoreCollisionGroups, pcbase.cpp:1771) and
/// the force zones' push (FUN_141bc8420); neither is applied to the guide here.
/// </summary>
public sealed class GuideBody : Ms2.Ui.Skills.IGuideMover
{
    /// <summary>PCBase::vfunc_10's SetGroups(0x389): the groups the guide's moves meet.</summary>
    public const uint Groups = 0x389;

    readonly CharacterBody3D body;
    readonly NxController nx;
    readonly Vector3 boundsMin, boundsMax;   // WorldService m_boundsMin / m_boundsMax, field axes
    System.Numerics.Vector3 last;            // the feet at the last move or place, kept once the body is freed

    GuideBody(CharacterBody3D body, NxController nx, Vector3 boundsMin, Vector3 boundsMax)
    {
        this.body = body;
        this.nx = nx;
        this.boundsMin = boundsMin;
        this.boundsMax = boundsMax;
    }

    /// <summary>The body under <paramref name="parent"/> (the field) with its feet at <paramref name="feet"/> (game axes):
    /// CreateController puts the capsule there with no sweep. <paramref name="faces"/> is the field's mesh face cache,
    /// <paramref name="boundsMin"/> / <paramref name="boundsMax"/> the field's box (<see cref="Player.BoundsMin"/>).</summary>
    public static GuideBody Create(Node parent, NxController.FaceGrids faces, Vector3 boundsMin, Vector3 boundsMax, System.Numerics.Vector3 feet)
    {
        var body = new CharacterBody3D { Name = "MagicGuideBody", CollisionLayer = 0, CollisionMask = Groups };
        var collision = new CollisionShape3D
        {
            Name = "Collision",
            Shape = new CapsuleShape3D { Radius = MoveConfig.Radius, Height = MoveConfig.Height },
            Position = new Vector3(0, MoveConfig.Height / 2, 0),
        };
        body.AddChild(collision);
        parent.AddChild(body);
        body.GlobalPosition = ToGodot(feet);
        return new GuideBody(body, new NxController(body, collision, faces), boundsMin, boundsMax) { last = feet };
    }

    static Vector3 ToGodot(System.Numerics.Vector3 v) => new(v.X, v.Z, -v.Y);
    static System.Numerics.Vector3 ToGame(Vector3 v) => new(v.X, -v.Z, v.Y);

    /// <summary>Whether the body is still in the scene (the field's end frees it with the field).</summary>
    public bool Alive => GodotObject.IsInstanceValid(body);

    /// <summary>The feet point now, game axes; the last one once the body is freed.</summary>
    public System.Numerics.Vector3 Feet => Alive ? ToGame(body.GlobalPosition) : last;

    /// <summary>
    /// PCBase::vfunc_68 (pcbase.cpp:1820-1866) for the guide's step: the controller's move by <paramref name="step"/> when it
    /// is not ZERO (:1822), back to the old feet when the result is not finite (:1825-1828), then the world box: feet outside
    /// its x or y sides, or above its top, take the move back on those axes with one more controller move (FUN_141bd36f0,
    /// :1842-1862; the up / down part dropped while the move goes down). Returns the feet point; a freed body (the field
    /// already gone) does not move and returns its last feet.
    /// </summary>
    public System.Numerics.Vector3 Move(System.Numerics.Vector3 step)
    {
        if (!Alive) return last;
        var old = body.GlobalPosition;
        var delta = ToGodot(step);
        if (delta != Vector3.Zero) nx.Move(delta);
        var p = body.GlobalPosition;
        if (!p.IsFinite()) { body.GlobalPosition = old; return last = ToGame(old); }
        float fx = p.X, fy = -p.Z, fz = p.Y;
        var mask = Vector3.Zero;
        if (fx < boundsMin.X || !(fx <= boundsMax.X)) mask.X = 1;
        if (fy < boundsMin.Y || !(fy <= boundsMax.Y)) mask.Z = 1;
        if (!(fz <= boundsMax.Z)) mask.Y = 1;
        if (mask.Y != 0 && delta.Y < 0) mask.Y = 0;
        var slide = -delta * mask;
        if (slide != Vector3.Zero && slide.IsFinite())
        {
            var prev = body.GlobalPosition;
            nx.Move(slide);
            if (!body.GlobalPosition.IsFinite()) body.GlobalPosition = prev;
        }
        return last = ToGame(body.GlobalPosition);
    }

    /// <summary>PCBase::vfunc_19: the body at <paramref name="feet"/> (game axes), no sweep.</summary>
    public void Place(System.Numerics.Vector3 feet)
    {
        last = feet;
        if (Alive) body.GlobalPosition = ToGodot(feet);
    }

    /// <summary>The guide's remove or the field's end: the controller is released with the object.</summary>
    public void Dispose()
    {
        if (Alive) body.QueueFree();
    }
}
