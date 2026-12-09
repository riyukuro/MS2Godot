namespace Ms2.Formats.Model;

/// <summary>
/// How a kf sequence runs: by its own cycle type alone (<see cref="KfAnimation.Cycle"/>, NiTimeController::CycleType
/// {LOOP, REVERSE, CLAMP}). CAnimationManager::PlayAnimation (animationmanager.cpp:238-290) never overrides it, and
/// CAnimationManager::IsAnimationLooping (:365) reads the sequence's own GetCycleType() == LOOP; so a clip's loop mode is the
/// kf's, and "play once, then idle" or "hold the last frame" are what a play site does at the sequence's end, not a cycle.
/// </summary>
public static class KfCycle
{
    public enum Run
    {
        /// <summary>LOOP: plays again from its start at each end.</summary>
        Loop,
        /// <summary>REVERSE: runs back and forth.</summary>
        BackAndForth,
        /// <summary>CLAMP (and any other value): plays once and holds its last frame.</summary>
        Clamp,
    }

    /// <summary>The run of cycle type <paramref name="cycle"/>: 0 loop, 1 back and forth, any other value clamps.</summary>
    public static Run Of(int cycle) => cycle switch { 0 => Run.Loop, 1 => Run.BackAndForth, _ => Run.Clamp };

    /// <summary>Whether cycle type <paramref name="cycle"/> loops (IsAnimationLooping: LOOP only).</summary>
    public static bool Loops(int cycle) => cycle == 0;
}
