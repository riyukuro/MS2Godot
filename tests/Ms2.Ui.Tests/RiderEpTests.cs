using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The EP the mount's dash and the move states test (PCBase::FUN_141670a00(10), statemanager.cpp:788) is stat 10's current value, not
/// the HUD gauge, which an EP ball and a state's consume move on their own; the HUD's copy is only the answer before the first Stat.
/// </summary>
public class RiderEpTests
{
    [Test]
    public void TheRidersEpIsTheStatsCurrentValueOnceTheTotalIsKnownAndTheHudsBefore()
    {
        Assert.That(RiderEp.Current(total: 100, current: 19, hud: 80), Is.EqualTo(19), "the stat, not the gauge");
        Assert.That(RiderEp.Current(total: 100, current: 0, hud: 80), Is.Zero, "an empty stat stays empty");
        Assert.That(RiderEp.Current(total: 0, current: 0, hud: 80), Is.EqualTo(80), "before the first Stat");
    }
}
