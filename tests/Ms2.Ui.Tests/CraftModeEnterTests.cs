using System.Collections.Generic;
using Ms2.Ui;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>MyPC::FUN_14152feb0 (@0x14152feb0, mypc.cpp:4151-4191): the build mode request's checks in order.</summary>
public class CraftModeEnterTests
{
    readonly List<string> calls = new();
    bool Cells(bool ok) { calls.Add("cells"); return ok; }
    bool RideOff(bool ok) { calls.Add("rideoff"); return ok; }

    [SetUp]
    public void Clear() => calls.Clear();

    [Test]
    public void AStandingPcOnItsPlotSendsWithoutARideOff()
    {
        Assert.That(CraftModeEnter.Check(1, false, () => Cells(true), false, () => RideOff(true), false), Is.EqualTo(CraftModeEnter.Outcome.Send));
        Assert.That(calls, Is.EqualTo(new[] { "cells" }));
    }

    [Test]
    public void AMountedPcSendsTheRideOffFirstThenTheRequest()
    {
        Assert.That(CraftModeEnter.Check(1, false, () => Cells(true), true, () => RideOff(true), false), Is.EqualTo(CraftModeEnter.Outcome.Send));
        Assert.That(calls, Is.EqualTo(new[] { "cells", "rideoff" }));
    }

    [Test]
    public void ARefusedRideOffSendsNothing() =>
        Assert.That(CraftModeEnter.Check(1, false, () => Cells(true), true, () => RideOff(false), false), Is.EqualTo(CraftModeEnter.Outcome.RideOffRefused));

    [Test]
    public void APcHeldOnARidingPcSendsNothing()
    {
        Assert.That(CraftModeEnter.Check(1, false, () => Cells(true), false, () => RideOff(true), true), Is.EqualTo(CraftModeEnter.Outcome.HeldOnMount));
        Assert.That(calls, Is.EqualTo(new[] { "cells" }), "the hold is checked after the ride-off, which a non-rider skips");
    }

    [Test]
    public void OffThePlotNeitherRidesOffNorSends()
    {
        Assert.That(CraftModeEnter.Check(1, false, () => Cells(false), true, () => RideOff(true), false), Is.EqualTo(CraftModeEnter.Outcome.OffPlot));
        Assert.That(calls, Is.EqualTo(new[] { "cells" }));
    }

    [TestCase(1, CraftModeEnter.Outcome.Dead)]
    [TestCase(2, CraftModeEnter.Outcome.Dead)]
    [TestCase(0, CraftModeEnter.Outcome.Send)]
    public void ADeadPcIsRefusedOnlyForModes1And2(int mode, CraftModeEnter.Outcome want)
    {
        Assert.That(CraftModeEnter.Check(mode, true, () => Cells(true), false, () => RideOff(true), false), Is.EqualTo(want));
        if (want == CraftModeEnter.Outcome.Dead) Assert.That(calls, Is.Empty, "before the cell check");
    }
}
