using System.Collections.Generic;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>StateTaxiCall's own-player call (GitHub issue #62): the casting bar, the animation and the voice of vfunc_4
/// (@0x1417fd1d0, statetaxicalldata.cpp:228-236), vfunc_3's end of 0x65 and vfunc_5 (@0x1417fd600). No data.</summary>
public class TaxiCallCastTests
{
    [Test]
    public void TheLocalCallOpensTheBarWithTheCommonTextAndTheCallDuration()
    {
        var log = new List<string>();
        var s = new TaxiCallState { CastText = "calling", StartCasting = (t, ms) => log.Add($"bar {t} {ms}"), CancelCasting = () => log.Add("cancel") };
        s.Begin(true, 5, 3000, true);
        Assert.That(log, Is.EqualTo(new[] { "bar calling 3000" }));
    }

    [Test]
    public void AnotherPlayersCallHasNoBar()
    {
        var log = new List<string>();
        var s = new TaxiCallState { StartCasting = (t, ms) => log.Add("bar"), CancelCasting = () => log.Add("cancel") };
        s.Begin(true, 5, 3000, false);
        s.LeaveState();
        Assert.That(log, Is.Empty);
    }

    [Test]
    public void LeavingTheStateClosesTheBarOnce()
    {
        var log = new List<string>();
        var s = new TaxiCallState { StartCasting = (t, ms) => log.Add("bar"), CancelCasting = () => log.Add("cancel") };
        s.Begin(true, 5, 3000, true);
        s.LeaveState();
        s.LeaveState();
        Assert.That(log, Is.EqualTo(new[] { "bar", "cancel" }));
    }
}
