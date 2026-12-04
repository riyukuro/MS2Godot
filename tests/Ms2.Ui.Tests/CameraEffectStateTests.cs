using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The camera manager's trigger effect state (<see cref="CameraEffectState"/>): the depth of field request of
/// FUN_140af0b70 (camera.cpp:1588-1603), the follow mode's SetMode tail that resolves its fade-out (camera.cpp:2175-2182),
/// RememberSetting and its reset, and the stop of the effects (FUN_140af1a90, camera.cpp:1658-1673).
/// </summary>
public class CameraEffectStateTests
{
    [Test]
    public void TheRangeStartsAtTheEffectFilesDefaults()
    {
        var s = new CameraEffectState();
        Assert.That((s.DofOn, s.DofNear, s.DofFar), Is.EqualTo((false, 250f, 18000f)), "gfRange's default in postprocessing.fxo");
    }

    [Test]
    public void DofOnTakesNearAndFarAndAskingAgainChangesNothing()
    {
        var s = new CameraEffectState();
        s.Dof(true, 100, 5000);
        Assert.That((s.DofOn, s.DofFadeOut, s.DofNear, s.DofFar), Is.EqualTo((true, false, 100f, 5000f)));
        s.Dof(true, 1, 2);
        Assert.That((s.DofNear, s.DofFar), Is.EqualTo((100f, 5000f)), "already on: the values stay");
    }

    [Test]
    public void DofOffAsksForTheFadeAndTheFollowModeEndsIt()
    {
        var s = new CameraEffectState();
        s.Dof(false, 7, 8);
        Assert.That((s.DofOn, s.DofFadeOut), Is.EqualTo((false, false)), "off while off is nothing");
        s.Dof(true, 100, 5000);
        s.Dof(false, 250, 18000);
        Assert.That((s.DofOn, s.DofFadeOut, s.DofNear), Is.EqualTo((true, true, 100f)), "the off request waits");
        s.FollowModeSet(250, 18000);
        Assert.That((s.DofOn, s.DofFadeOut, s.DofNear, s.DofFar), Is.EqualTo((false, false, 250f, 18000f)));
    }

    [Test]
    public void FollowModeSetWithoutAnOffRequestKeepsTheDof()
    {
        var s = new CameraEffectState();
        s.Dof(true, 100, 5000);
        s.FollowModeSet(250, 18000);
        Assert.That((s.DofOn, s.DofNear, s.DofFar), Is.EqualTo((true, 100f, 5000f)));
    }

    [Test]
    public void AnOnAfterAnOffRequestCancelsTheFade()
    {
        var s = new CameraEffectState();
        s.Dof(true, 100, 5000);
        s.Dof(false, 0, 0);
        s.Dof(true, 1, 2);
        Assert.That(s.DofFadeOut, Is.True, "still on, so asking on again is nothing: the fade stays");
        s.FollowModeSet(250, 18000);
        s.Dof(true, 1, 2);
        Assert.That((s.DofOn, s.DofFadeOut, s.DofNear, s.DofFar), Is.EqualTo((true, false, 1f, 2f)));
    }

    [Test]
    public void RememberAndForgetSetTheFlag()
    {
        var s = new CameraEffectState();
        s.Remember();
        Assert.That(s.Remembered, Is.True);
        s.Forget();
        Assert.That(s.Remembered, Is.False);
    }

    [Test]
    public void StoppingTheEffectsZeroesTheEndInterpolation()
    {
        var s = new CameraEffectState { EndInterpolation = 0.8f };
        s.StopEffects();
        Assert.That(s.EndInterpolation, Is.EqualTo(0f));
    }
}
