using System.Collections.Generic;
using Ms2.Ui.Skills;

namespace Ms2.Ui.Tests;

/// <summary>
/// An <see cref="NpcCastLoop"/> with its cast sequence on a clock of the test's, in place of the body whose engine clock throws
/// the keys in the game: each step throws the keys up to the sequence's time (the one at the start too, none past the
/// duration) into <see cref="NpcCastLoop.Key"/>, and a next round starts the sequence again, its keys from 0.
/// </summary>
internal sealed class CastClock
{
    public readonly NpcCastLoop Cast = new();
    public SkillLoop Loop => Cast.Loop;
    public bool HoldsEnd => Cast.HoldsEnd;
    public float Speed => Cast.Speed;
    public bool EndOfSequence() => Cast.EndOfSequence();

    IReadOnlyList<(double time, string text)> keys;
    double start, mark, duration;
    bool first;

    /// <summary>The cast with its loop keys alone (below 0: none), its sequence at <paramref name="position"/> at <paramref name="now"/>.</summary>
    public void Begin(int loopCount, bool chargingSkill, double now, float position, float speed, float loopStart, float loopEnd)
    {
        var own = new List<(double, string)>();
        if (loopStart >= 0f) own.Add((loopStart, NpcCastLoop.LoopStartKey));
        if (loopEnd >= 0f) own.Add((loopEnd, NpcCastLoop.LoopEndKey));
        Begin(loopCount, chargingSkill, now, position, speed, loopStart, loopEnd, own, double.PositiveInfinity, null, null, null, 0);
    }

    /// <summary>The cast with its sequence's keys; one played from a later position has thrown those before it already.</summary>
    public void Begin(int loopCount, bool chargingSkill, double now, float position, float speed, float loopStart, float loopEnd,
        IReadOnlyList<(double time, string text)> seqKeys, double seqDuration, IReadOnlyDictionary<string, string> tagEffects,
        IReadOnlyList<string> attackPoints, NpcCastLoop.IKeys sink, int owner)
    {
        Cast.Begin(loopCount, chargingSkill, speed, loopStart, loopEnd, seqKeys, tagEffects, attackPoints, sink, owner);
        keys = seqKeys;
        duration = seqDuration;
        start = now - position / Cast.Speed;
        mark = position;
        first = position <= 0f;
    }

    /// <summary>A cast whose sequence did not play.</summary>
    public void Begin(int loopCount, bool chargingSkill)
    {
        Cast.Begin(loopCount, chargingSkill);
        keys = null;
    }

    /// <summary>The time a next round takes the sequence back to, else -1.</summary>
    public float Step(double now, uint tickMs, float rateNow = 0f)
    {
        double at = (now - start) * Cast.Speed;
        for (int k = 0; k < (keys?.Count ?? 0); k++)
        {
            var (time, text) = keys[k];
            if (time > at || time > duration || (first ? time < 0 : time <= mark)) continue;
            float to = Cast.Key(text, (float)time, now, tickMs, rateNow);
            if (to < 0f) continue;
            start = now - to / Cast.Speed;
            first = true;
            return to;
        }
        mark = at;
        first = false;
        return -1f;
    }
}
