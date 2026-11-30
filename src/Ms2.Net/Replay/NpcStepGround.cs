using System.Numerics;

namespace Ms2.Net.Replay;

/// <summary>The field's walkable ground as <see cref="NpcStepGround"/> reads it, client space (z up).</summary>
public interface INpcGroundProbe
{
    /// <summary>The first ground surface met going straight down from (x, y, <paramref name="top"/>) to
    /// (x, y, <paramref name="bottom"/>): its height in <paramref name="z"/>; false when there is none.</summary>
    bool Down(float x, float y, float top, float bottom, out float z);
}

/// <summary>
/// A moving npc's ground under the straight line it is drawn along between sync blocks, so the drawn npc does not cut under
/// stair edges. A deliberate departure from the client: CNpc::ApplySyncBlock (unit_14108e1e0_npcactorandvibrate.cpp:883)
/// places the block's point (z + 4) and CNpc::vfunc_53 (@0x1410952f0, :2350) adds the block's velocity every frame with no
/// ground resolve (PCBase::vfunc_19, pcbase.cpp:1344), so between two floor points ~0.3 s apart the client's chord dips under
/// each step edge it passes (about a quarter of stair frames more than 5 under the floor in the official recordings).
/// <para>
/// The x/y path and each block's point stay the server's. A block whose velocity climbs or falls starts a profile along its
/// line: the ground under the line is read near the line's own height (from <see cref="ReachUp"/> over it down to
/// <see cref="ReachDown"/> under it), never the top surface at that x/y, so a bridge or roof over the npc is not a floor.
/// The profile is read lazily as the npc goes, one sample every <see cref="Spacing"/> along the line, with the step edges
/// between two samples found by halving (to <see cref="Edge"/>) and a straight stretch (a slope) kept as a line. A frame
/// then costs an array lookup, and a later block on the same line (a server that sends one per tick) keeps the profile.
/// A level block (no z velocity) reads nothing: flat ground costs nothing and is drawn as before.
/// </para>
/// </summary>
public sealed class NpcStepGround
{
    /// <summary>How far over the line a floor is looked for: half a cube, the reach the server's own npc ground search
    /// uses over a path point. A surface higher than this over the line is one the npc walks under.</summary>
    public const float ReachUp = 75f;
    /// <summary>How far under the line the ground is read (it only shapes the profile: a floor under the line lifts nothing).</summary>
    public const float ReachDown = 75f;
    /// <summary>The distance along the line between two plain samples.</summary>
    public const float Spacing = 25f;
    /// <summary>The length under which a change between two samples is no longer halved: the stretch is a step edge, and
    /// the higher of its two ends is used over it, so the drawn npc is never under the step.</summary>
    public const float Edge = 2f;
    /// <summary>Heights closer than this count as the same (a level stretch, or a point on the line between two samples).</summary>
    public const float Flat = 0.5f;
    /// <summary>The drawn npc's height over the ground it stands on: the server's floor point is 1 under the ground and the
    /// client places it 4 up (World.FieldNpcs.GroundBelow, PacketLift).</summary>
    public const float Stand = 3f;
    /// <summary>How far ahead a climbing npc looks for the step it is about to stand on: about the reach of a foot in
    /// front of the npc's point, so the step is under the feet at its edge, not after the point has passed into the riser.</summary>
    public const float Lead = 15f;
    /// <summary>The highest rise the look-ahead takes as a step: the server's npc navmesh climb (agentMaxClimb 0.7, 70 units).
    /// A rise ahead higher than this over the floor under the npc is a wall or a ledge face (a leap's line runs at it), not a
    /// step to stand on before the npc is over it.</summary>
    public const float MaxStep = 70f;
    /// <summary>How far past the read stretch a frame's point may be before the profile restarts at the point (a long frame
    /// after a stall, a block far along the same line): the stretch jumped over is not read.</summary>
    public const float Skip = 4 * Spacing;
    /// <summary>The samples kept before the passed ones are dropped (a chord that runs on without blocks).</summary>
    public const int MaxPoints = 256;

    Vector3 origin; float dx, dy, slope;
    float[] s = new float[32], h = new float[32];
    int n, cursor;

    /// <summary>Whether the current block's line climbs or falls, so its frames are lifted where they are under the ground.</summary>
    public bool Active { get; private set; }
    /// <summary>The ground reads made since the npc was made (a cost count for tests and measurements).</summary>
    public int Probes { get; private set; }

    /// <summary>
    /// A block placed the drawn point <paramref name="at"/> (client space, the block's z + 4) moving at <paramref name="velocity"/>
    /// per second. A level or standing block ends the profile; a block on the line the profile already follows (same direction,
    /// the point on that line) keeps it.
    /// </summary>
    public void Begin(Vector3 at, Vector3 velocity)
    {
        float hv = MathF.Sqrt(velocity.X * velocity.X + velocity.Y * velocity.Y);
        if (hv < 1e-3f || velocity.Z == 0f || !float.IsFinite(hv) || !float.IsFinite(velocity.Z)) { Active = false; return; }
        float ndx = velocity.X / hv, ndy = velocity.Y / hv, nslope = velocity.Z / hv;
        if (Active && n > 0 && OnLine(at, ndx, ndy, nslope)) return;
        origin = at; dx = ndx; dy = ndy; slope = nslope;
        n = 0; cursor = 0; Active = true;
    }

    /// <summary>No profile: a jump arc, a dead body or a removed npc.</summary>
    public void End() => Active = false;

    /// <summary>Whether a block at <paramref name="at"/> moving the same way lies on the current line. A block's point comes in
    /// whole units, so its x and y alone are off the line by up to 0.7 along it, which moves the line's height under it by
    /// up to 0.7 times the slope: the height may be off by 1 plus the slope.</summary>
    bool OnLine(Vector3 at, float ndx, float ndy, float nslope)
    {
        if (MathF.Abs(ndx - dx) > 1e-3f || MathF.Abs(ndy - dy) > 1e-3f || MathF.Abs(nslope - slope) > 1e-3f) return false;
        float ox = at.X - origin.X, oy = at.Y - origin.Y;
        float along = ox * dx + oy * dy;
        if (along < s[0] - Edge) return false;
        return MathF.Abs(ox * dy - oy * dx) <= 1f && MathF.Abs(at.Z - (origin.Z + slope * along)) <= 1f + MathF.Abs(slope);
    }

    /// <summary>
    /// How far the drawn point <paramref name="p"/> on the current line (client space) goes up so it is not under the ground
    /// (the ground + <see cref="Stand"/>); 0 when it is not under it, with no profile, or with no ground near the line.
    /// Climbing, a step edge within <see cref="Lead"/> ahead counts as under the npc already, so it is on the step's top as
    /// its front reaches the riser instead of walking into it (a ramp ahead does not: the npc stays on the ramp at its point).
    /// </summary>
    public float Lift(Vector3 p, INpcGroundProbe ground)
    {
        if (!Active) return 0f;
        float along = (p.X - origin.X) * dx + (p.Y - origin.Y) * dy;
        if (!float.IsFinite(along)) return 0f;
        if (along < 0f) along = 0f;
        if (n > 0 && along - s[n - 1] > Skip)
        {
            origin += new Vector3(dx, dy, slope) * along;
            n = 0; cursor = 0; along = 0f;
        }
        float ahead = slope > 0f ? Lead : 0f;
        Cover(along + ahead, ground);
        if (along < s[0]) along = s[0];
        float floor = At(along, ref cursor);
        if (float.IsNaN(floor)) return 0f;
        // a step edge ahead (a halved stretch that rises, at most a step over the floor here): the top past it; a ramp
        // ahead is not looked at
        float here = floor;
        for (int j = cursor + 1; ahead > 0f && j < n && s[j - 1] <= along + ahead; j++)
            if (s[j] - s[j - 1] <= Edge && (float.IsNaN(h[j - 1]) || h[j] > h[j - 1] + Flat) && h[j] - here <= MaxStep)
                floor = MathF.Max(floor, h[j]);
        float lift = floor + Stand - p.Z;
        return lift > 0f ? lift : 0f;
    }

    /// <summary>Reads the profile on to <paramref name="along"/>.</summary>
    void Cover(float along, INpcGroundProbe ground)
    {
        if (n == 0) Add(0f, Probe(0f, ground));
        while (s[n - 1] < along)
        {
            if (n >= MaxPoints - 16) Compact();
            float a = s[n - 1], ha = h[n - 1], b = a + Spacing, hb = Probe(b, ground);
            Refine(a, ha, b, hb, ground);
            Add(b, hb);
        }
    }

    /// <summary>The samples between a and b (both read), in order; b itself is added by the caller.</summary>
    void Refine(float a, float ha, float b, float hb, INpcGroundProbe ground)
    {
        if (b - a <= Edge) return;
        bool na = float.IsNaN(ha), nb = float.IsNaN(hb);
        if (na && nb) return;
        if (!na && !nb && MathF.Abs(ha - hb) <= Flat) return;
        float m = (a + b) * 0.5f, hm = Probe(m, ground);
        if (!na && !nb && !float.IsNaN(hm) && MathF.Abs(hm - (ha + hb) * 0.5f) <= Flat)
        {
            // on the line between the ends: a slope, unless a quarter point is off it (two steps between the samples)
            float q1 = (a + m) * 0.5f, h1 = Probe(q1, ground), q3 = (m + b) * 0.5f, h3 = Probe(q3, ground);
            if (!float.IsNaN(h1) && !float.IsNaN(h3) && MathF.Abs(h1 - (ha + hm) * 0.5f) <= Flat && MathF.Abs(h3 - (hm + hb) * 0.5f) <= Flat)
            {
                Add(q1, h1); Add(m, hm); Add(q3, h3);
                return;
            }
            Refine(a, ha, q1, h1, ground); Add(q1, h1);
            Refine(q1, h1, m, hm, ground); Add(m, hm);
            Refine(m, hm, q3, h3, ground); Add(q3, h3);
            Refine(q3, h3, b, hb, ground);
            return;
        }
        Refine(a, ha, m, hm, ground);
        Add(m, hm);
        Refine(m, hm, b, hb, ground);
    }

    /// <summary>The ground height at <paramref name="along"/> (read on to it), NaN where there is none near the line;
    /// <paramref name="k"/> is the stretch to start the search from and comes back as the one holding it.</summary>
    float At(float along, ref int k)
    {
        if (k >= n || s[k] > along) k = 0;
        while (k + 1 < n && s[k + 1] <= along) k++;
        if (k + 1 >= n) return h[k];
        float h0 = h[k], h1 = h[k + 1];
        bool n0 = float.IsNaN(h0), n1 = float.IsNaN(h1);
        if (n0 && n1) return float.NaN;
        // a halved stretch (a step edge or the end of a floor): the higher end over it
        if (n0 || n1 || s[k + 1] - s[k] <= Edge) return n0 ? h1 : n1 ? h0 : MathF.Max(h0, h1);
        return h0 + (h1 - h0) * ((along - s[k]) / (s[k + 1] - s[k]));
    }

    float Probe(float along, INpcGroundProbe ground)
    {
        Probes++;
        float x = origin.X + dx * along, y = origin.Y + dy * along, z = origin.Z + slope * along;
        return ground.Down(x, y, z + ReachUp, z - ReachDown, out float f) ? f : float.NaN;
    }

    void Add(float at, float height)
    {
        if (n == s.Length)
        {
            Array.Resize(ref s, n * 2);
            Array.Resize(ref h, n * 2);
        }
        s[n] = at; h[n] = height; n++;
    }

    /// <summary>Drops the samples before the cursor's stretch.</summary>
    void Compact()
    {
        int from = Math.Max(0, Math.Min(cursor, n - 1));
        if (from == 0) from = n - 1;
        Array.Copy(s, from, s, 0, n - from);
        Array.Copy(h, from, h, 0, n - from);
        n -= from; cursor = 0;
    }
}
