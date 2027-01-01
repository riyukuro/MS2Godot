using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The clock the notices the engine draws count their frames with (<see cref="NoticeClock"/>).</summary>
public class NoticeClockTests
{
    [Test]
    public void AStallCatchesUpAFewFramesAndLeavesNothingOver()
    {
        var clock = new NoticeClock(1000);
        Assert.That(clock.Frames(6000), Is.EqualTo(4));
        Assert.That(clock.Frames(6000), Is.Zero);
        Assert.That(clock.Frames(6017), Is.EqualTo(1));
    }

    [Test]
    public void AfterARestTheCountBeginsAnew()
    {
        var clock = new NoticeClock(1000);
        Assert.That(clock.Frames(1012), Is.Zero);
        clock.Rest(5000);
        Assert.That(clock.Frames(5012), Is.Zero, "what was left before the rest is gone, and the rest itself is no frame");
        Assert.That(clock.Frames(5017), Is.EqualTo(1));
    }

    [Test]
    public void NoFrameGoesByWhileItIsHeld()
    {
        var clock = new NoticeClock(1000);
        for (uint at = 1017; at < 3000; at += 17) Assert.That(clock.Frames(at, held: true), Is.Zero);
        Assert.That(clock.Frames(3000), Is.Zero);
        Assert.That(clock.Frames(3017), Is.EqualTo(1));
    }

    /// <summary>Whole milliseconds: a frame reads as 16 or 17 of its 16.67.</summary>
    [Test]
    public void EveryPictureOfAnEvenGameIsOneFrame()
    {
        // over the end of the counter too
        uint start = uint.MaxValue - 5000;
        var clock = new NoticeClock(start);
        for (int i = 1; i <= 1200; i++) Assert.That(clock.Frames(unchecked(start + (uint)(i * NoticeClock.FrameMs))), Is.EqualTo(1), "frame " + i);
    }
}
