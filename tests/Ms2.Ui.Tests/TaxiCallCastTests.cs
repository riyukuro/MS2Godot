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

    [Test]
    public void TheCallAnimationPlaysBeforeTheBar()
    {
        var log = new List<string>();
        var s = new TaxiCallState { PlayAnimation = n => log.Add("anim " + n), StartCasting = (t, ms) => log.Add("bar") };
        s.Begin(true, 5, 3000, true);
        Assert.That(log, Is.EqualTo(new[] { "anim Object_React_B", "bar" }));
    }

    [Test]
    public void TheEndOfTheCallPhaseIsIdleThenTheSurprisedFace()
    {
        var log = new List<string>();
        var s = new TaxiCallState { Surprise = true, PlayIdle = () => log.Add("idle"), PlayFace = n => log.Add("face " + n), SpawnEffect = e => log.Add("fx"), CallEffect = "a.xml" };
        s.Begin(true, 5, 1000, true);
        s.Tick(0.5);
        Assert.That(log, Is.Empty);
        s.Tick(0.6);
        Assert.That(log, Is.EqualTo(new[] { "fx", "idle", "face suprise_A" }));
    }

    [Test]
    public void WithoutTheSurpriseRollThereIsNoFace()
    {
        var log = new List<string>();
        var s = new TaxiCallState { PlayIdle = () => log.Add("idle"), PlayFace = n => log.Add("face " + n) };
        s.Begin(true, 5, 1000, true);
        s.Tick(1.1);
        Assert.That(log, Is.EqualTo(new[] { "idle" }));
    }

    [Test]
    public void TheLocalCallPlaysTheTaxiVoiceAfterTheBar()
    {
        var log = new List<string>();
        var s = new TaxiCallState { StartCasting = (t, ms) => log.Add("bar"), PlaySound = k => log.Add("sound " + k) };
        s.Begin(true, 5, 3000, true);
        Assert.That(log, Is.EqualTo(new[] { "bar", "sound PC_Taxi_Call" }));
    }

    [Test]
    public void AnotherPlayersCallHasNoVoice()
    {
        var log = new List<string>();
        var s = new TaxiCallState { PlaySound = k => log.Add(k) };
        s.Begin(true, 5, 3000, false);
        Assert.That(log, Is.Empty);
    }
}
