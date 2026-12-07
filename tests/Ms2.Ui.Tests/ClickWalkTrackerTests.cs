using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>FUN_140ad3040 (mousecontroller.cpp:724-757): when a click walk ends.</summary>
public class ClickWalkTrackerTests
{
    [Test]
    public void TheFirstTickOnlyRecordsTheDistance()
    {
        var t = new ClickWalkTracker();
        Assert.That(t.Step(500, false, false), Is.False);
        Assert.That(t.LastDist, Is.EqualTo(500));
        // a first tick that already grows against 0 is not a growth
        Assert.That(t.Growth, Is.Zero);
    }

    [Test]
    public void ADistanceThatShrinksResetsTheGrowth()
    {
        var t = new ClickWalkTracker();
        t.Step(500, false, false);
        Assert.That(t.Step(510, false, false), Is.False);
        Assert.That(t.Growth, Is.EqualTo(10));
        Assert.That(t.Step(505, false, false), Is.False);
        Assert.That(t.Growth, Is.Zero, "the growth starts again from 0 whenever the distance does not grow");
        Assert.That(t.Step(515, false, false), Is.False);
        Assert.That(t.Growth, Is.EqualTo(10), "so a growth of 10 then 10 never reaches 15");
    }

    [Test]
    public void MoreThanFifteenOfSummedGrowthEndsTheWalk()
    {
        var t = new ClickWalkTracker();
        t.Step(500, false, false);
        Assert.That(t.Step(508, false, false), Is.False);
        Assert.That(t.Step(515, false, false), Is.False, "15 is not past 15");
        Assert.That(t.Step(516, false, false), Is.True);
    }

    [Test]
    public void TheJumpStateAddsNoGrowth()
    {
        var t = new ClickWalkTracker();
        t.Step(500, false, false);
        for (int i = 1; i <= 10; i++) Assert.That(t.Step(500 + i * 20, false, true), Is.False, "a jump moves away without giving up");
        Assert.That(t.Growth, Is.Zero);
        Assert.That(t.Step(720, false, false), Is.True, "the same growth in another state ends the walk");
    }

    [Test]
    public void AGrowingDistanceInsideTheArriveRingEndsTheWalkAtOnce()
    {
        var t = new ClickWalkTracker();
        t.Step(40, false, false);
        Assert.That(t.Step(41, false, false), Is.True, "past the target: arrived, whatever the growth");
        var j = new ClickWalkTracker();
        j.Step(40, false, true);
        Assert.That(j.Step(41, false, true), Is.True, "also in the jump state");
        var far = new ClickWalkTracker();
        far.Step(80, false, false);
        Assert.That(far.Step(81, false, false), Is.False, "outside 75 a small growth is only counted");
    }

    [Test]
    public void ACloserDistanceInsideTheArriveRingKeepsWalking()
    {
        var t = new ClickWalkTracker();
        t.Step(70, false, false);
        Assert.That(t.Step(60, false, false), Is.False, "arriving is not the end; the walk goes on to the target");
    }

    [Test]
    public void CubeModeOneEndsTheWalkOnAnyTick()
    {
        var t = new ClickWalkTracker();
        Assert.That(t.Step(500, true, false), Is.True, "even the first tick");
    }

    [Test]
    public void AResetStartsANewClick()
    {
        var t = new ClickWalkTracker();
        t.Step(500, false, false);
        t.Step(510, false, false);
        t.Reset();
        Assert.That(t.LastDist, Is.Zero);
        Assert.That(t.Growth, Is.Zero);
        Assert.That(t.Step(900, false, false), Is.False, "the first tick after a click only records");
    }
}
