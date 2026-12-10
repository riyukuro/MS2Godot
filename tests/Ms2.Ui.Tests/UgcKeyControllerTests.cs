using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>UGCKeyController (uiugccubepalettedialog.cpp:2136-2216): the F1-F3 mode switch and what each mode lets the
/// mouse do.</summary>
public class UgcKeyControllerTests
{
    [Test]
    public void TheControllerStartsInModeOne()
    {
        var k = new UgcKeyController();
        Assert.That(k.Mode, Is.EqualTo(UgcKeyMode.Pick));
        Assert.That((k.Picks, k.PickSkips, k.PlaceRemove, k.Wheel), Is.EqualTo((true, true, true, true)));
    }

    [Test]
    public void FOneTakesEveryMouseActionAwayAndFTwoBringsThemBack()
    {
        var k = new UgcKeyController();
        Assert.That(k.KeyReleased(0x3b, inCubeMode: true), Is.True);
        Assert.That(k.Mode, Is.EqualTo(UgcKeyMode.Plain));
        Assert.That((k.Picks, k.PickSkips, k.PlaceRemove, k.Wheel), Is.EqualTo((false, false, false, false)));
        Assert.That(k.KeyReleased(0x3c, inCubeMode: true), Is.True);
        Assert.That(k.Mode, Is.EqualTo(UgcKeyMode.Pick));
        Assert.That((k.Picks, k.PlaceRemove, k.Wheel), Is.EqualTo((true, true, true)));
    }

    [Test]
    public void FThreePicksWithoutTheSkipsAndHasNoWheel()
    {
        var k = new UgcKeyController();
        Assert.That(k.KeyReleased(0x3d, inCubeMode: true), Is.True);
        Assert.That(k.Mode, Is.EqualTo(UgcKeyMode.PickAll));
        Assert.That((k.Picks, k.PickSkips, k.PlaceRemove, k.Wheel), Is.EqualTo((true, false, true, false)));
    }

    [Test]
    public void TheKeysDoNothingOutsideCubeModeOrForOtherKeys()
    {
        var k = new UgcKeyController();
        Assert.That(k.KeyReleased(0x3b, inCubeMode: false), Is.False);
        Assert.That(k.Mode, Is.EqualTo(UgcKeyMode.Pick));
        Assert.That(k.KeyReleased(0x3e, inCubeMode: true), Is.False);
        Assert.That(k.KeyReleased(0x39, inCubeMode: true), Is.False);
        Assert.That(k.Mode, Is.EqualTo(UgcKeyMode.Pick));
    }
}
