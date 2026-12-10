using System;
using System.Collections.Generic;

namespace Ms2.Ui;

/// <summary>
/// The placed cubes' turns in flight: CCubeMotionManager's rotate map (cubemotionmanager.cpp). FUN_1410c2840
/// (@0x1410c2840, cubemapinformationservice_3.cpp:1586-1600) adds one per rotate answer, AddRotate (@0x14115b260,
/// cubemotionmanager.cpp:241-245) from the entity's z rotation now (0x68c7c29d, so a turn still in flight starts where it
/// is) to the new one over 200 ms, SetAt replacing a turn of the same entity. Update (@0x14115b540, :291-327), each
/// CubeMapInformationService::OnTick (:4847-4856), sets the z rotation to from + (to - from) * Unk_EaseOut(ratio)
/// (<see cref="CubeGuide.EaseOut"/>), a straight blend of the degrees (0 to 270 turns back three quarters), and drops the
/// turn once its timer ran out (the last value is the target) or its entity is gone. Keyed here by the cube's cell key.
/// </summary>
public sealed class CubeTurns
{
    sealed class Turn
    {
        public float From, To, Ms, Elapsed;
    }

    readonly Dictionary<int, Turn> turns = new();
    readonly List<int> finished = new();

    /// <summary>The turns in flight.</summary>
    public int Count => turns.Count;

    /// <summary>AddRotate: the cube at <paramref name="key"/> turns from <paramref name="from"/> to <paramref name="to"/>
    /// degrees over <paramref name="ms"/>, replacing a turn it had.</summary>
    public void Add(int key, float from, float to, int ms)
    {
        if (!turns.TryGetValue(key, out var t)) turns[key] = t = new Turn();
        t.From = from;
        t.To = to;
        t.Ms = ms;
        t.Elapsed = 0f;
    }

    /// <summary>The z rotation the cube's turn has now, false when it has none in flight.</summary>
    public bool TryAt(int key, out float degrees)
    {
        if (turns.TryGetValue(key, out var t)) { degrees = At(t); return true; }
        degrees = 0f;
        return false;
    }

    /// <summary>Drops the cube's turn (its entity is gone).</summary>
    public void Remove(int key) => turns.Remove(key);

    /// <summary>
    /// Update's rotate pass: each turn advances by <paramref name="elapsedMs"/> and hands its z rotation to
    /// <paramref name="apply"/>; one whose apply answers false (no entity) or whose time ran out is dropped.
    /// </summary>
    public void Update(float elapsedMs, Func<int, float, bool> apply)
    {
        foreach (var (key, t) in turns)
        {
            t.Elapsed += elapsedMs;
            if (!apply(key, At(t)) || t.Elapsed >= t.Ms) finished.Add(key);
        }
        for (int i = 0; i < finished.Count; i++) turns.Remove(finished[i]);
        finished.Clear();
    }

    static float At(Turn t) => t.From + (t.To - t.From) * CubeGuide.EaseOut(t.Ms <= 0f ? 1f : t.Elapsed / t.Ms);
}
