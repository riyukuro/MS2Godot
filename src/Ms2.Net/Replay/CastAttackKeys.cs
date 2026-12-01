using System.Collections.Generic;

namespace Ms2.Net.Replay;

/// <summary>
/// A cast sequence's text keys in time order: the kf's keys then its companion xml's (NiTextKeyExtraData.cpp:69-72) come out
/// of time order, and StateSkill::TextKeyEvent (stateskill.cpp:778-1045) sees them as the sequence passes them, its attack
/// points among them (FireAttacksAtPoint, :2272-2292; an npc's walk is NpcCastLoop's).
/// </summary>
public static class CastAttackKeys
{
    /// <summary>
    /// <paramref name="keys"/> put in time order in place, keys of one time keeping their order (a stable insertion sort, no
    /// allocation): a sequence's joined keys sorted once at its load, so every cast walks them as they are. Returns the list.
    /// </summary>
    public static List<(double time, string text)> SortByTime(List<(double time, string text)> keys)
    {
        for (int i = 1; i < keys.Count; i++)
        {
            var k = keys[i];
            int j = i - 1;
            while (j >= 0 && keys[j].time > k.time) { keys[j + 1] = keys[j]; j--; }
            keys[j + 1] = k;
        }
        return keys;
    }
}
