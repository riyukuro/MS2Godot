using System;
using System.Buffers.Binary;

namespace Ms2.Net.Replay;

/// <summary>
/// The fields a sync block of the hit state (0xd) carries after its serial (CNpc::ApplySyncBlock @0x1410918e0,
/// unit_14108e1e0_npcactorandvibrate.cpp:1014-1023, read into StateHitData only when the serial changed): f32 m_f1c (the stay
/// after the sequence), f32 m_f24 (the push time, which the lift arc takes), f32 m_f28 (the arc's height), u8 m_n2c (down: the
/// get-up sequence Damg_C at the end).
/// </summary>
public readonly record struct NpcHitData(float Delay, float PushTime, float Lift, bool Down)
{
    /// <summary>The tail's size: three floats and a byte.</summary>
    public const int Size = 13;

    /// <summary>The fields from the head of a block's tail; null when the tail is shorter than the client reads.</summary>
    public static NpcHitData? Read(ReadOnlySpan<byte> tail)
    {
        if (tail.Length < Size) return null;
        return new NpcHitData(BinaryPrimitives.ReadSingleLittleEndian(tail),
            BinaryPrimitives.ReadSingleLittleEndian(tail[4..]),
            BinaryPrimitives.ReadSingleLittleEndian(tail[8..]),
            tail[12] != 0);
    }
}

/// <summary>
/// An npc's StateHitNPC (0xd, statehit.cpp:251-345). The times are the game clock's (CMainSystem::GetGameTime) in seconds.
/// - vfunc_4 (@0x1417cb3a0, :262-278) keeps the block's fields and the npc's height at the entry, and the time the push ends
///   (m_f4c: the push time from now);
/// - every frame FUN_1417cb7b0 (@0x1417cb7b0, :330-343) sets the npc's height: until the push ends the arc
///   z0 - 4 Lift f (f - 1) over the push time (f from 0 to 1), then z0 (<see cref="Height"/>);
/// - EndOfSequence (@0x1417cb5d0, :300-312) of the sequence playing: with no push end and no stay, or for Damg_C, the npc goes to
///   the idle state; otherwise the end time is the push end plus the stay (<see cref="OnSequenceEnd"/>);
/// - vfunc_3 (@0x1417cb4c0, :281-298) at the end time: idle, or with down set Damg_C (a plain play, each frame, which goes on
///   when it already plays) until its own end (<see cref="Update"/>).
/// The state has no exit of its own: another state's entry leaves it, and the height is no longer held.
/// </summary>
public sealed class NpcHitState
{
    /// <summary>What a frame of the state asks of the npc.</summary>
    public enum Step
    {
        /// <summary>Nothing beyond the height.</summary>
        Hold,
        /// <summary>vfunc_59(1): the idle state.</summary>
        Idle,
        /// <summary>PlayAnimation("Damg_C", 1, false, false).</summary>
        GetUp,
    }

    /// <summary>The get-up sequence a down hit ends with.</summary>
    public const string GetUpSequence = "Damg_C";

    float stay;       // m_f44: the block's m_f1c
    float endTime;    // m_fEndTime: 0 until the sequence ended
    float pushEnd;    // m_f4c: the push time plus the entry time
    float push;       // m_f50: the push time
    float z0;         // m_f54: the npc's height at the entry
    float lift;       // m_f58: the arc's height
    bool down;        // m_n5c

    /// <summary>The block's fields as entered (StateHitData), for checks.</summary>
    public NpcHitData Data { get; private set; }

    /// <summary>vfunc_4: the block's fields at the game time <paramref name="now"/>, the npc at the height <paramref name="z"/>.
    /// A block whose tail is too short (null; the client always has its StateHitData) keeps the fields FUN_1417cb730 zeroes, but
    /// the entry height is still the npc's, so a malformed block does not drop the npc to height 0.</summary>
    public void Enter(NpcHitData? data, float now, float z)
    {
        stay = 0; endTime = 0; pushEnd = 0; push = 0; lift = 0; down = false;   // FUN_1417cb730
        z0 = z;
        Data = default;
        if (data is not { } d) return;
        Data = d;
        stay = d.Delay;
        lift = d.Lift;
        down = d.Down;
        push = d.PushTime;
        pushEnd = push + now;
    }

    /// <summary>FUN_1417cb7b0: the npc's height at <paramref name="now"/>. A push time of 0 never reaches the arc (now is not
    /// below the push end).</summary>
    public float Height(float now)
    {
        float z = z0;
        if (now < pushEnd)
        {
            float f = 1f - (pushEnd - now) / push;
            z = z - 4f * lift * f * (f - 1f);
        }
        return z;
    }

    /// <summary>vfunc_3 after the height: at or past the end time, idle, or the get-up sequence with down set.</summary>
    public Step Update(float now)
    {
        if (0f < endTime && now >= endTime) return down ? Step.GetUp : Step.Idle;
        return Step.Hold;
    }

    /// <summary>EndOfSequence of the sequence playing (<paramref name="getUp"/>: it is Damg_C): true when the npc goes to the
    /// idle state now; otherwise the end time is set.</summary>
    public bool OnSequenceEnd(bool getUp)
    {
        if (NearlyZero(pushEnd) && NearlyZero(stay) || getUp) return true;
        endTime = pushEnd + stay;
        return false;
    }

    /// <summary>The time the state ends at (0 until the sequence ended), for checks.</summary>
    public float EndTime => endTime;

    /// <summary>IsNearlyEqual(x, 0) (@0x14028d470, commonutil.cpp:669): closer than 1e-6.</summary>
    static bool NearlyZero(float x) => MathF.Abs(x) < 1e-6f;
}
