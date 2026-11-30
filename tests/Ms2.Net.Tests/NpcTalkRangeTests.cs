using System.Numerics;
using Ms2.Net.Replay;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The range an open npc talk is held within (NpcTalkRange): CNpc::IsInTalkRange and the walk of the talked-to npc.</summary>
public class NpcTalkRangeTests
{
    const float Limit = 150, Radius = 30;

    [Test]
    public void TheRangeIsTheTalkableDistancePlusTheCapsuleRadiusUnlessTheNpcIsAlwaysTalkable()
    {
        Assert.That(NpcTalkRange.InRange(false, 180f, Limit, Radius), Is.True);          // the edge counts
        Assert.That(NpcTalkRange.InRange(false, 180.01f, Limit, Radius), Is.False);
        Assert.That(NpcTalkRange.InRange(false, 400f, 400f, 0f), Is.True);
        Assert.That(NpcTalkRange.InRange(true, 5000f, Limit, Radius), Is.True);           // property tag 0x1a
    }

    /// <summary>Frames of a walking npc (200 units a second away from the pc) until the server's stop block, 0.34 s later.</summary>
    static float DistanceAfterTheStopBlockIsDue(bool held, float startDistance)
    {
        var pc = Vector3.Zero;
        var npc = new Vector3(startDistance, 0, 0);
        var walk = new Vector3(200, 0, 0);
        float worst = startDistance;
        for (int frame = 0; frame < 20; frame++)                    // 20 frames of 1/60 s = 0.33 s
        {
            npc = NpcTalkRange.Step(npc, walk, 1f / 60f, held);
            worst = System.Math.Max(worst, (npc - pc).Length());
        }
        return worst;
    }

    [Test]
    public void ATalkOpenedNearTheEdgeSurvivesTheWalkUntilTheTalkBlock()
    {
        float start = 150f;                                           // inside the 180 limit, as the talk key's search found it
        Assert.That(NpcTalkRange.InRange(false, start, Limit, Radius), Is.True);
        // the exe's walk (no hold) takes the npc 66 units on, past the limit: the talk would end one frame after it opened
        Assert.That(NpcTalkRange.InRange(false, DistanceAfterTheStopBlockIsDue(false, start), Limit, Radius), Is.False);
        // held for the talk: it stays, and is still in range when the block comes
        Assert.That(NpcTalkRange.InRange(false, DistanceAfterTheStopBlockIsDue(true, start), Limit, Radius), Is.True);
    }

    [Test]
    public void TheHeldNpcStandsAndAWalkingOneMovesByVelocityTimesTime()
    {
        var at = new Vector3(10, 20, 30);
        var v = new Vector3(60, 0, -30);
        Assert.That(NpcTalkRange.Step(at, v, 0.5f, true), Is.EqualTo(at));
        Assert.That(NpcTalkRange.Step(at, v, 0.5f, false), Is.EqualTo(new Vector3(40, 20, 15)));
    }

    [Test]
    public void ARealWalkAwayOfThePcStillEndsAHeldTalk()
    {
        var npc = new Vector3(100, 0, 0);
        var pc = Vector3.Zero;
        bool ended = false;
        for (int frame = 0; frame < 120 && !ended; frame++)           // the pc runs away at 250 units a second
        {
            npc = NpcTalkRange.Step(npc, new Vector3(200, 0, 0), 1f / 60f, true);
            pc -= new Vector3(250f / 60f, 0, 0);
            ended = !NpcTalkRange.InRange(false, (npc - pc).Length(), Limit, Radius);
        }
        Assert.That(ended, Is.True);
    }

    [Test]
    public void ATalkWhoseNpcIsStoppedFartherThanTheLimitHoldsToThatDistanceAndEndsWhenThePcLeavesFurther()
    {
        // the key found the npc at 164 (inside 180); the server's stop block puts it 203 away
        float floor = 0;
        foreach (float seen in new[] { 164f, 186f, 203f }) floor = NpcTalkRange.Floor(floor, seen);
        Assert.That(floor, Is.EqualTo(203f));
        Assert.That(NpcTalkRange.InRange(false, 203f, Limit, Radius, 0f), Is.False);           // the exe's rule alone ends it
        Assert.That(NpcTalkRange.InRange(false, 203f, Limit, Radius, floor), Is.True);
        Assert.That(NpcTalkRange.InRange(false, 203.5f, Limit, Radius, floor), Is.False);      // the pc stepping farther than the stop ends it
        Assert.That(NpcTalkRange.InRange(false, 170f, Limit, Radius, floor), Is.True);
        Assert.That(NpcTalkRange.InRange(false, 100f, Limit, Radius, 0f), Is.True);            // a talk that stopped in range has no floor above the limit
    }
}
