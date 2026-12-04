using System.Numerics;

namespace Ms2.Ui.Skills;

/// <summary>
/// StateGlide's move (stateglide.cpp:303-392): the glide clock, the height checks and each frame's move of a glide row. All
/// positions are field units (z up); the velocities are m/s, as the row gives them, and <see cref="Step"/> returns the
/// frame's move in field units (vfunc_68's pMove is in metres, pcbase.cpp:1761).
/// </summary>
public sealed class GlideMotion
{
    /// <summary>StateGlide::m_spRow.</summary>
    public GlideData Row;
    /// <summary>m_fTime: seconds since the enter.</summary>
    public float Time;
    /// <summary>m_fStartZ: the z of the cell of the entity the pc stood on last (FUN_1408a15b0(FUN_1408a0400(PCBase
    /// m_unk_af4)), stateglide.cpp:118-120). NaN while that cell is not known, which leaves the height limit untested.</summary>
    public float StartZ = float.NaN;
    /// <summary>m_bTooHigh: set at the enter when the glide was entered again from a glide over the limit; no vertical move.</summary>
    public bool TooHigh;
    /// <summary>m_bHeightErr: the limit was reached once; the climb and gravity end, the sway stays.</summary>
    public bool HeightErr;
    /// <summary>The owner's FUN_141662930(0x73) (PC only, stateglide.cpp:326-335): the rate the vertical velocity rises by.</summary>
    public float VerticalBonus;

    /// <summary>The enter's reset (stateglide.cpp:117-129): the clock, the flags and the start height; a glide entered from a
    /// glide tests the limit at once. True when the limit is hit there (the own pc shows s_err_skill_maximum_Height).</summary>
    public bool Start(GlideData row, float startZ, bool fromGlide, float z, float boundsMaxZ)
    {
        Row = row;
        Time = 0;
        StartZ = startZ;
        HeightErr = false;
        TooHigh = fromGlide && !BelowLimit(z, boundsMaxZ);
        return TooHigh;
    }

    /// <summary>FUN_1417c99f0 (@0x1417c99f0): the sway, amplitude * cos(t 2 pi / frequency), 0 with either at 0.</summary>
    public float Sway()
    {
        if (NearlyZero(Row.VerticalVibrateAmplitude) || NearlyZero(Row.VerticalVibrateFrequency)) return 0f;
        return Row.VerticalVibrateAmplitude * MathF.Cos(Time * 3.1415927f * 2.0f / Row.VerticalVibrateFrequency);
    }

    /// <summary>GetVerticalVelocity (@0x1417c9ad0).</summary>
    public float VerticalVelocity => Row.VerticalVelocity + Row.VerticalVelocity * VerticalBonus;

    /// <summary>FUN_1417ca000 (@0x1417ca000): false above the field's bounds top less 300, or more than heightLimit over the
    /// start height.</summary>
    public bool BelowLimit(float z, float boundsMaxZ)
    {
        if (boundsMaxZ - 300.0f < z) return false;
        if (0.0f < Row.HeightLimit && !float.IsNaN(StartZ) && Row.HeightLimit < z - StartZ) return false;
        return true;
    }

    /// <summary>GetVerticalMove (@0x1417c9c00): the z velocity (m/s). <paramref name="notice"/> is set on the frame the limit is
    /// first hit.</summary>
    public float VerticalMove(float z, float boundsMaxZ, out bool notice)
    {
        notice = false;
        if (TooHigh) return 0f;
        float sway = Sway();
        float fall = Row.VerticalAccelerate * Time;
        if (!NearlyZero(Row.GlideVerticalAccelerateLimit) && fall > Row.GlideVerticalAccelerateLimit) fall = Row.GlideVerticalAccelerateLimit;
        float total = VerticalVelocity + fall;
        if (!HeightErr)
        {
            HeightErr = !BelowLimit(z, boundsMaxZ);
            notice = HeightErr;
        }
        float vz = HeightErr ? sway : total + sway;
        if (!HeightErr) vz -= Row.Gravity;
        return vz;
    }

    /// <summary>FUN_1417c9ee0's speed (@0x1417c9ee0): the horizontal velocity and its capped acceleration, at most 20 m/s.</summary>
    public float HorizontalSpeed()
    {
        float forward = Row.HorizontalAccelerate * Time;
        if (!NearlyZero(Row.GlideHorizontalAccelerateLimit) && forward > Row.GlideHorizontalAccelerateLimit) forward = Row.GlideHorizontalAccelerateLimit;
        float speed = Row.HorizontalVelocity + forward;
        return 20.0f < speed ? 20.0f : speed;
    }

    /// <summary>
    /// UpdateGlide (@0x1417c9880): the clock moves on, then the frame's move, (vertical + horizontal) * dt in metres, here
    /// times 100 in field units. <paramref name="dir"/> is the flat move direction (CalcMoveDirectionNoYaw of m_pos98, unit or
    /// zero); <paramref name="velocity"/> is the horizontal velocity SetKVelocity gets (m/s).
    /// </summary>
    public Vector3 Step(float dt, Vector3 dir, float z, float boundsMaxZ, out Vector3 velocity, out bool notice)
    {
        Time += dt;
        float vz = VerticalMove(z, boundsMaxZ, out notice);
        velocity = dir * HorizontalSpeed();
        return (new Vector3(0, 0, vz) + velocity) * dt * 100f;
    }

    /// <summary>IsNearlyEqual(x, 0) (@0x14028d470, commonutil.cpp:669-674): below 1e-6.</summary>
    static bool NearlyZero(float x) => MathF.Abs(x) < 1e-6f;
}
