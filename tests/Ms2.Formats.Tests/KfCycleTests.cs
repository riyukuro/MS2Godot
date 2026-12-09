using Ms2.Formats.Model;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The one loop rule: a kf runs by its own cycle type (NiTimeController::CycleType, unit_141851fd0.cpp:22: LOOP, REVERSE,
/// CLAMP), which CAnimationManager::PlayAnimation never overrides (animationmanager.cpp:238-290).
/// </summary>
public class KfCycleTests
{
    [Test]
    public void LoopCycleLoops()
    {
        Assert.That(KfCycle.Of(0), Is.EqualTo(KfCycle.Run.Loop));
        Assert.That(KfCycle.Loops(0), Is.True);                      // IsAnimationLooping (animationmanager.cpp:365)
    }

    [Test]
    public void ReverseCycleRunsBackAndForth()
    {
        Assert.That(KfCycle.Of(1), Is.EqualTo(KfCycle.Run.BackAndForth));
        Assert.That(KfCycle.Loops(1), Is.False);
    }

    [Test]
    public void ClampCycleHoldsTheLastFrame()
    {
        Assert.That(KfCycle.Of(2), Is.EqualTo(KfCycle.Run.Clamp));
        Assert.That(KfCycle.Loops(2), Is.False);
    }

    [Test]
    public void OutOfRangeCycleClamps()
    {
        // FromControllers reads two flag bits: 3 is MAX_CYCLE_TYPES, not a cycle; ActionAnims.SetOwnCycle took it as no loop
        Assert.That(KfCycle.Of(3), Is.EqualTo(KfCycle.Run.Clamp));
        Assert.That(KfCycle.Of(-1), Is.EqualTo(KfCycle.Run.Clamp));
    }
}
