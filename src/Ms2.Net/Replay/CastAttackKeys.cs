using System;
using System.Collections.Generic;

namespace Ms2.Net.Replay;

/// <summary>
/// When a cast sequence fires its attacks, for an owner whose StateSkill sees its text keys but whose keys are not walked
/// one by one (an npc): StateSkill::TextKeyEvent (stateskill.cpp:980-988) takes a key equal to the current attack's point
/// (m_nAttack, GetAttackDataAt) to FireAttacksAtPoint (@0x1417f0f10, stateskill.cpp:2272-2292), which fires the attacks
/// from m_nAttack on while each has a non-empty point equal to the first one's (FireCurrentAttack, :2255-2266, then
/// m_nAttack++). The keys come in time order, a CLAMP sequence's once each and none past its duration
/// (<see cref="SequenceEndClock"/>), so the attacks' fire times are known when the sequence starts.
/// STILL-OPEN: the "loopstart"/"loopend" repeat, the charging loop ("charging_attack", m_bLoop) and the record's m_n9c
/// test are not followed: an attack fires at most once, at its point's first key past the one before.
/// </summary>
public static class CastAttackKeys
{
    /// <summary>
    /// The fire times (seconds into the sequence) and attack indexes of <paramref name="points"/> (the motion's attacks'
    /// points, in order) over the sequence's text keys <paramref name="keys"/> (any order; keys of one time keep theirs),
    /// keys past <paramref name="duration"/> dropped. Fills <paramref name="into"/> after clearing it.
    /// </summary>
    public static void Schedule(IReadOnlyList<(double time, string text)> keys, IReadOnlyList<string> points, double duration,
        List<(float Time, int Attack)> into)
    {
        into.Clear();
        if (keys == null || points == null || points.Count == 0) return;
        int attack = 0;
        foreach (var (time, text) in Sorted(keys))
        {
            if (time > duration) break;
            if (attack >= points.Count) break;
            string point = points[attack];
            if (point.Length == 0 || !string.Equals(text, point, StringComparison.Ordinal)) continue;
            string first = null;
            while (attack < points.Count && points[attack].Length > 0 && (first == null || first == points[attack]))
            {
                first = points[attack];
                into.Add(((float)time, attack));
                attack++;
            }
        }
    }

    static IEnumerable<(double time, string text)> Sorted(IReadOnlyList<(double time, string text)> keys)
    {
        bool ordered = true;
        for (int i = 1; i < keys.Count && ordered; i++) ordered = keys[i - 1].time <= keys[i].time;
        if (ordered) return keys;
        var copy = new List<(double time, string text)>(keys);
        // stable: keys of one time keep their order (NiTextKeyExtraData's order)
        var idx = new int[copy.Count];
        for (int i = 0; i < idx.Length; i++) idx[i] = i;
        Array.Sort(idx, (a, b) => copy[a].time != copy[b].time ? copy[a].time.CompareTo(copy[b].time) : a.CompareTo(b));
        var sorted = new List<(double time, string text)>(copy.Count);
        foreach (int i in idx) sorted.Add(copy[i]);
        return sorted;
    }
}
