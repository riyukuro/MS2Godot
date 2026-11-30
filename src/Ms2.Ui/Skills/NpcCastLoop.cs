namespace Ms2.Ui.Skills;

/// <summary>
/// An npc's StateSkill loop (stateskill.cpp) on a layer clock: the motion's repeats (FUN_1417f0940 :2226-2238, m_nRepeat the
/// motion's loopCount, 0x14 more for a charging skill since an npc is not the own pc), the "loopstart" and "loopend" text keys
/// of the cast sequence (TextKeyEvent :844-944, <see cref="SkillLoop.OnLoopStart"/> and <see cref="SkillLoop.OnLoopEnd"/>),
/// and the hold of the sequence's end while repeats are left (EndOfSequence :1056-1060, <see cref="SkillLoop.HoldsEnd"/>).
/// An npc has no held key, so it never charges (m_bCharging stays off): the rounds are the repeats alone.
/// The sequence's position is the clock's time since its start times its speed; a loopend with a repeat left takes the
/// sequence back to loopstart plus the charge tick (SetTargetAnimation(m_nLoopSequenceId, m_fSpeed, true) and SetOffset,
/// :930-942), which activates it again, so its keys are thrown from 0 once more (loopstart again).
/// </summary>
public sealed class NpcCastLoop
{
    /// <summary>The state's loop fields.</summary>
    public readonly SkillLoop Loop = new();

    float loopStartKey = -1f, loopEndKey = -1f, speed = 1f;
    double start;     // the clock time the sequence was at 0
    double thrown;    // the sequence time keys are thrown up to; just below 0 after an activation

    const double FromStart = -1e-9;

    /// <summary>The state's entry for a cast (StateSkill::vfunc_4 then FUN_1417f0940): the loop fields anew, the repeats, and the
    /// cast sequence at <paramref name="position"/> seconds (0 when it was played from its start, which throws its keys from 0)
    /// at <paramref name="now"/>, played at <paramref name="seqSpeed"/>, with its loop keys' times (below 0: none).</summary>
    public void Begin(int loopCount, bool chargingSkill, double now, float position, float seqSpeed, float loopStart, float loopEnd)
    {
        Loop.Reset();
        Loop.StartSequence(loopCount, chargingSkill);
        loopStartKey = loopStart;
        loopEndKey = loopEnd;
        speed = Math.Max(seqSpeed, 0.01f);
        start = now - position / speed;
        thrown = position > 0f ? position : FromStart;
    }

    /// <summary>No cast sequence to follow (a cast whose sequence did not play): the keys are left out, the repeats kept.</summary>
    public void Begin(int loopCount, bool chargingSkill)
    {
        Loop.Reset();
        Loop.StartSequence(loopCount, chargingSkill);
        loopStartKey = loopEndKey = -1f;
    }

    /// <summary>EndOfSequence returns while a repeat is left.</summary>
    public bool HoldsEnd => Loop.HoldsEnd;

    /// <summary>The speed the sequence plays at now (m_fSpeed): the entry's, or the one the last next round took.</summary>
    public float Speed => speed;

    /// <summary>
    /// The keys the sequence passes up to <paramref name="now"/>: the time the sequence is taken back to (a next round), else
    /// -1. <paramref name="tickMs"/> is the clock in ms (GetTickCountMs2). <paramref name="rateNow"/>, when above 0, is
    /// GetMotionSpeedScale now: a next round takes it as m_fSpeed (the loopend branch reads it again, stateskill.cpp:902), both
    /// for the loop's length and for the play from loopstart (:930); otherwise the speed stays.
    /// </summary>
    public float Step(double now, uint tickMs, float rateNow = 0f)
    {
        if (loopStartKey < 0f && loopEndKey < 0f) return -1f;
        double pos = (now - start) * speed;
        if (loopStartKey >= 0f && thrown < loopStartKey && loopStartKey <= pos) Loop.OnLoopStart(loopStartKey, tickMs);
        float next = rateNow > 0f ? Math.Max(rateNow, 0.01f) : speed;
        if (loopEndKey >= 0f && thrown < loopEndKey && loopEndKey <= pos && Loop.OnLoopEnd((float)now, loopEndKey, next, tickMs))
        {
            speed = next;
            float target = Loop.LoopStart + Loop.ChargeTick * 0.001f;
            start = now - target / speed;
            thrown = FromStart;
            return target;
        }
        thrown = pos;
        return -1f;
    }

    /// <summary>The time of the text key <paramref name="name"/> in a sequence's keys (the first such key); -1 when none.</summary>
    public static float KeyTime(IReadOnlyList<(double time, string text)> keys, string name)
    {
        if (keys == null) return -1f;
        for (int i = 0; i < keys.Count; i++)
            if (string.Equals(keys[i].text, name, StringComparison.Ordinal)) return (float)keys[i].time;
        return -1f;
    }

    public const string LoopStartKey = "loopstart", LoopEndKey = "loopend";
}
