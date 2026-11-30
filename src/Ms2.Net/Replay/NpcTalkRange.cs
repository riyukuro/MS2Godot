using System.Numerics;

namespace Ms2.Net.Replay;

/// <summary>
/// The range an open npc talk is held within: UITalkManager::EndTalkIfNpcGone (uitalkcinematic.cpp:1612) asks
/// CNpc::IsInTalkRange (@0x141094300, npcactorandvibrate.cpp:1379) each frame, and the talk key's search
/// (MyPC::FindTalkableNpc, mypc.cpp:2827) uses the same TalkableDistance, so a talk opened at the edge of the range ends as soon
/// as the npc is a few units further away.
/// </summary>
public static class NpcTalkRange
{
    /// <summary>CNpc::IsInTalkRange: always in range with the "always talkable" property tag (0x1a), else the 3D distance
    /// (GameObject::FUN_14123daa0, from the npc to WorldService's focus position, the local player or its mount) within
    /// TalkableDistance plus the npc's capsule radius.</summary>
    public static bool InRange(bool alwaysInRange, float distance, float talkableDistance, float capsuleRadius, float distanceAtStop = 0f) =>
        alwaysInRange || distance <= System.Math.Max(talkableDistance + capsuleRadius, distanceAtStop);

    /// <summary>How long after a talk opens a walking npc may still be on its way to the server's talk block (retail: at most 0.34 s).</summary>
    public const int StopWindowMs = 1000;

    /// <summary>
    /// The distance the range is held to for a talk: the walk of the npc until the server stops it (a median 0.25 s after the
    /// key, 35-70 units along its path, away from the pc as often as toward it) is not the pc leaving. Through the stop window
    /// the largest distance seen is kept (<paramref name="floor"/>), and the range then is the larger of it and the limit. The
    /// pc walking farther than the stopped npc was still ends the talk. Deviation from the exe, which ends the talk at once
    /// (the same rule, no floor).
    /// </summary>
    public static float Floor(float floor, float distance) => System.Math.Max(floor, distance);

    /// <summary>
    /// The stop window of one open talk: from the open, for <see cref="StopWindowMs"/>, the floor grows with the npc's distance
    /// from where the pc stood at the open, so only the npc's own walk raises it; the pc moving (a push, a pull, a mount) in the
    /// window is measured against the floor like any time later.
    /// </summary>
    public sealed class StopWindow
    {
        long startMs = -1;
        Vector3 pcAtOpen;

        /// <summary>The range's floor so far (0 before a talk opened).</summary>
        public float Floor { get; private set; }

        /// <summary>The talk opened at <paramref name="nowMs"/> with the pc at <paramref name="pc"/>.</summary>
        public void Begin(long nowMs, Vector3 pc) { startMs = nowMs; pcAtOpen = pc; Floor = 0; }

        /// <summary>No talk: no floor.</summary>
        public void Clear() { startMs = -1; Floor = 0; }

        /// <summary>One frame of the talk with the npc drawn at <paramref name="npc"/>; returns the floor to pass to <see cref="InRange"/>.</summary>
        public float Observe(long nowMs, Vector3 npc)
        {
            if (startMs < 0) return Floor;
            Floor = NpcTalkRange.Floor(Floor, Vector3.Distance(npc, pcAtOpen));
            if (nowMs - startMs >= StopWindowMs) startMs = -1;
            return Floor;
        }
    }

    /// <summary>
    /// The drawn point of a walking npc after <paramref name="dt"/> (CNpc::vfunc_53 @0x1410952f0: position += velocity * time),
    /// with <paramref name="heldForTalk"/>: the npc the own pc has just asked to talk (the key press, until the server's answer and after it) stays where
    /// it is until the next sync block. The exe keeps extrapolating the block's walk until the server's talk block (velocity 0) arrives, a median 0.25 s and
    /// at most 0.34 s later in the retail captures, so a talk opened at the range's edge was ended by the walk (35-70 units, and the round trip to the server's open adds the same).
    /// Deviation from the exe, which shows that walk.
    /// </summary>
    public static Vector3 Step(Vector3 position, Vector3 velocity, float dt, bool heldForTalk) =>
        position + velocity * WalkTime(dt, heldForTalk);

    /// <summary>The time of this frame a walking npc advances by its velocity: none while held for the talk.</summary>
    public static float WalkTime(float dt, bool heldForTalk) => heldForTalk ? 0f : dt;
}
