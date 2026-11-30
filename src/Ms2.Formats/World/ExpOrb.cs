using System.Numerics;

namespace Ms2.Formats.World;

/// <summary>
/// The exp orb's constants, read once the way CExpEffectInfo::InitConstants does (getexp.cpp:227-238): the speed floor, the speed per
/// unit of distance, the per-frame time factor, the arrival radius, the two bezier spread points and the player dummy the orb flies to,
/// plus the player's colour boost at the arrival (getexp.cpp:Finish AddColorBoost with DAT_1439f734c/7350/7354).
/// </summary>
public sealed class ExpOrbConstants
{
    public float MinVelocity = 250f;
    public float VelocityPer1Length = 2f;
    public float TimeAcceleration = 1.02f;
    public float CollisionRadius = 15f;
    /// <summary>GetExpControlValue0: the spread's low point; the table's "x,y,z", a Point3 without a row is zero.</summary>
    public Vector3 Control0;
    /// <summary>GetExpControlValue1: the spread's high point.</summary>
    public Vector3 Control1;
    /// <summary>GetExpTargetPCDummyName (Eff_Dummy when the table lacks it).</summary>
    public string TargetDummy = "Eff_Dummy";
    public float BoostScale = 0.5f, BoostDuration = 0.1f, BoostAccumRatio = 0.1f;

    public static ExpOrbConstants From(ClientConstants c) => new()
    {
        MinVelocity = c.Float("GetExpMinVelocity", 250f),
        VelocityPer1Length = c.Float("GetExpVelocityPer1Length", 2f),
        TimeAcceleration = c.Float("GetExpTimeAcceleration", 1.02f),
        CollisionRadius = c.Float("GetExpCollisionRadius", 15f),
        Control0 = Point3(c.String("GetExpControlValue0")),
        Control1 = Point3(c.String("GetExpControlValue1")),
        TargetDummy = c.String("GetExpTargetPCDummyName", "Eff_Dummy"),
    };

    /// <summary>A Value&lt;Point3&gt; row's "x,y,z"; zero without a row.</summary>
    internal static Vector3 Point3(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Vector3.Zero;
        var parts = text.Split(',');
        float At(int i) => i < parts.Length ? (float)Ms2.Formats.Text.ArgumentFormat.Atof(parts[i].Trim()) : 0f;
        return new Vector3(At(0), At(1), At(2));
    }
}

/// <summary>
/// CExpEffectInfo (getexp.cpp:227-470): one exp orb. It leaves the npc's position for the player's dummy along a bezier curve whose
/// control point is spread by <see cref="ExpOrbConstants.Control0"/>/<see cref="ExpOrbConstants.Control1"/> and a three-word random,
/// at max(MinVelocity, distance * VelocityPer1Length) units a second; the time factor multiplies every frame. All positions are
/// client space (z up). A class that holds its state in fields, so a pooled orb moves without allocating.
/// </summary>
public sealed class ExpOrb
{
    /// <summary>0 while it flies, 1 once it arrived (CExpEffectInfo::GetState).</summary>
    public int State;
    public int ObjectId;
    public Vector3 Source, Control, Target;
    /// <summary>Where the orb's node is: the source at the start, then the bezier point, at the end the arrival point.</summary>
    public Vector3 Position;
    /// <summary>The travel time in seconds (m_fProgress) and the speed-scaled length (m_fTotal).</summary>
    public float Progress, Total, Elapsed;
    /// <summary>The node's axes: the matrix columns (vUp, -direction, vSide) UpdateOrientation sets.</summary>
    public Vector3 Axis0, Axis1, Axis2;

    /// <summary>What the host hangs on the orb (its node and effect); cleared when the orb is started again.</summary>
    public object Tag;

    ExpOrbConstants k;

    /// <summary>CExpEffectInfo::Create (@0x141272f20), after the player and the npc object were found. The seeds are
    /// GenerateUniqueId() + objectId and the player's GenerateSerialId() + objectId.</summary>
    public void Start(ExpOrbConstants constants, int objectId, Vector3 source, Vector3 target, int uniqueId, int serialId)
    {
        k = constants;
        State = 0;
        Tag = null;
        ObjectId = objectId;
        Elapsed = 0f;
        Source = source;
        Target = target;
        Position = source;
        var dir = target - source;
        float len = Unitize(ref dir);
        Total = MathF.Max(k.MinVelocity, len * k.VelocityPer1Length);
        Progress = len / Total;
        UpdateOrientation();
        int seedA = unchecked(uniqueId + objectId), seedB = unchecked(serialId + objectId), seedC = unchecked(seedA * seedB * objectId);
        var rand = new DropRandom(unchecked((uint)seedA), unchecked((uint)seedB), unchecked((uint)seedC));
        float rx = RandomFloat(ref rand), ry = RandomFloat(ref rand), rz = RandomFloat(ref rand);
        var lo = k.Control0 * len;
        var hi = k.Control1 * len;
        lo.Y /= Total;
        hi.Y /= Total;
        var range = hi - lo;
        var offset = new Vector3(lo.X + range.X * rx, lo.Y + range.Y * ry, lo.Z + range.Z * rz);
        Control = source + dir * offset.Y * len + Axis2 * offset.Z + Axis0 * offset.X;
    }

    /// <summary>FUN_1407680d0: the generator's next value as a float in [0, 1).</summary>
    static float RandomFloat(ref DropRandom rand) =>
        BitConverter.Int32BitsToSingle((int)((rand.Next() & 0x7fffff) | 0x3f800000)) - 1f;

    /// <summary>NiPoint3::Unitize: the length; a vector without length stays zero.</summary>
    static float Unitize(ref Vector3 v)
    {
        float len = v.Length();
        if (len > 1e-6f) v /= len; else { v = Vector3.Zero; len = 0f; }
        return len;
    }

    static Vector3 UnitCross(Vector3 a, Vector3 b)
    {
        var c = Vector3.Cross(a, b);
        Unitize(ref c);
        return c;
    }

    /// <summary>CExpEffectInfo::UpdateOrientation (@0x1412728f0).</summary>
    void UpdateOrientation()
    {
        var dir = Target - Source;
        Unitize(ref dir);
        var neg = -dir;
        Vector3 up;
        if (neg == Vector3.UnitZ) up = Vector3.UnitX;
        else if (neg == -Vector3.UnitZ) up = -Vector3.UnitX;
        else up = UnitCross(neg, Vector3.UnitZ);
        Axis0 = up;
        Axis1 = neg;
        Axis2 = UnitCross(up, neg);
    }

    /// <summary>
    /// CExpEffectInfo::Update/UpdateMove (@0x141272c60, @0x141272cb0): the target is read again each frame (the player moves). When the
    /// time reaches the travel time the orb finishes; else the time advances by <paramref name="dt"/>, times the time factor, and the orb
    /// takes the bezier point. Returns true on the call that finished the orb (state 1 from then on).
    /// </summary>
    public bool Update(float dt, Vector3 target, float playerScale)
    {
        if (State != 0) return false;
        Target = target;
        float dist = (Source - Target).Length();
        Progress = dist / Total;
        UpdateOrientation();
        if (Elapsed >= Progress) { Finish(playerScale); return true; }
        Elapsed = (Elapsed + dt) * k.TimeAcceleration;
        if (Elapsed >= Progress) { Finish(playerScale); return true; }
        Position = Bezier(Source, Control, Target, Elapsed / Progress);
        return false;
    }

    /// <summary>CExpEffectInfo::Finish (@0x141273680): the orb stops where the ray from it away from the target meets the arrival sphere
    /// (the radius times the player's scale), or where it is when it misses; state 1.</summary>
    void Finish(float playerScale)
    {
        float radius = k.CollisionRadius * playerScale;
        var cur = Position;
        Position = RaySphere(cur, cur - Target, Target, radius, out var hit) ? hit : cur;
        State = 1;
    }

    /// <summary>GetBezierPoint (util.cpp:1191): a line when the control point equals an end, else the quadratic curve.</summary>
    public static Vector3 Bezier(Vector3 start, Vector3 control, Vector3 end, float t)
    {
        if (start == control || end == control) return start + (end - start) * t;
        float u = 1f - t;
        return start * (u * u) + control * (2f * t * u) + end * (t * t);
    }

    /// <summary>IntersectRaySphere (@0x14147aa60): true with the first hit point when the ray meets the sphere; false when it misses.</summary>
    public static bool RaySphere(Vector3 origin, Vector3 direction, Vector3 center, float radius, out Vector3 hit)
    {
        hit = default;
        var unit = direction;
        Unitize(ref unit);
        var toCenter = center - origin;
        float proj = Vector3.Dot(toCenter, unit);
        float sqr = Vector3.Dot(toCenter, toCenter);
        float rr = radius * radius;
        if (proj < 0f && sqr > rr) return false;
        float perp = sqr - proj * proj;
        if (perp > rr)
        {
            var near = origin + unit * proj;
            var normal = center - near;
            Unitize(ref normal);
            hit = near + normal * (MathF.Sqrt(perp) - radius);
            return false;
        }
        float half = MathF.Sqrt(rr - perp);
        float t = sqr > rr ? proj - half : proj + half;
        hit = origin + unit * t;
        return true;
    }
}

/// <summary>
/// CGetExp (getexp.cpp:CGetExp::Update/AddEffect, @0x1412739d0, @0x141273b60): the live orbs. <see cref="AddEffect"/> starts one per
/// call (none for object id 0 or no exp); <see cref="Update"/> moves each, calls <see cref="Arrived"/> once when an orb finishes and
/// takes a finished orb off on the next update. Orbs come from a pool, so after warm-up an update allocates nothing.
/// </summary>
public sealed class ExpOrbs
{
    readonly ExpOrbConstants constants;
    readonly List<ExpOrb> live = new(10);
    readonly Stack<ExpOrb> pool = new();
    int unique, serial;

    public ExpOrbs(ExpOrbConstants constants) { this.constants = constants; }

    /// <summary>The orbs flying or finished and not yet collected.</summary>
    public IReadOnlyList<ExpOrb> Live => live;

    /// <summary>Called once for an orb on the update it arrives (the end effect and the player's colour boost start here).</summary>
    public Action<ExpOrb> Arrived;

    /// <summary>Called once when an orb is added (its effect starts here).</summary>
    public Action<ExpOrb> Started;

    /// <summary>CGetExp::AddEffect: the orb from the npc at <paramref name="source"/> to the player's <paramref name="target"/>; null for
    /// object id 0 or no exp (MyPC::FUN_1415294f0 returns before it for exp 0).</summary>
    public ExpOrb AddEffect(int objectId, long exp, Vector3 source, Vector3 target)
    {
        if (objectId == 0 || exp <= 0) return null;
        var orb = pool.Count > 0 ? pool.Pop() : new ExpOrb();
        orb.Start(constants, objectId, source, target, unchecked(++unique), unchecked(++serial));
        live.Add(orb);
        Started?.Invoke(orb);
        return orb;
    }

    /// <summary>CGetExp::Update: a finished orb is removed on the update after it finished; the others move toward the target.</summary>
    public void Update(float dt, Vector3 target, float playerScale)
    {
        for (int i = live.Count - 1; i >= 0; i--)
        {
            var orb = live[i];
            if (orb.State != 0)
            {
                live.RemoveAt(i);
                pool.Push(orb);
            }
        }
        for (int i = 0; i < live.Count; i++)
        {
            var orb = live[i];
            if (orb.Update(dt, target, playerScale)) Arrived?.Invoke(orb);
        }
    }
}
