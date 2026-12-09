using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The camera on the own construction guide (CGuideObject::vfunc_127 / vfunc_128, cubecraft_1.cpp:457-473; MyPC::FocusConstructionGuideCamera
/// and FUN_14152a700, mypc.cpp:3800-3858).</summary>
public class GuideCameraFocusTests
{
    [Test]
    public void AMadeGuideTakesTheCameraWithoutSnapInTheFollowMode()
    {
        var f = new GuideCameraFocus();
        var guide = new object();
        Assert.That(f.Tick(null, false, 2, out _), Is.EqualTo(GuideCameraFocus.Step.None));
        Assert.That(f.Tick(guide, false, 2, out bool snap), Is.EqualTo(GuideCameraFocus.Step.Focus));
        Assert.That(snap, Is.False);
        Assert.That(f.Focused, Is.SameAs(guide));
        Assert.That(f.Tick(guide, true, 2, out _), Is.EqualTo(GuideCameraFocus.Step.None));
    }

    [Test]
    public void InTheHomeCameraTheGuideIsSnappedTo()
    {
        var f = new GuideCameraFocus();
        Assert.That(f.Tick(new object(), false, 0x11, out bool snap), Is.EqualTo(GuideCameraFocus.Step.Focus));
        Assert.That(snap, Is.True);
    }

    [Test]
    public void AGoneGuideGivesTheCameraBackOnlyWhileItIsTheTarget()
    {
        var f = new GuideCameraFocus();
        var guide = new object();
        f.Tick(guide, false, 2, out _);
        Assert.That(f.Tick(null, true, 2, out bool snap), Is.EqualTo(GuideCameraFocus.Step.Return));
        Assert.That(snap, Is.False);
        Assert.That(f.Focused, Is.Null);

        f.Tick(guide, false, 2, out _);
        // something else took the camera (a trigger camera, a ride seat): the guide's removal leaves it there
        Assert.That(f.Tick(null, false, 2, out _), Is.EqualTo(GuideCameraFocus.Step.None));
        Assert.That(f.Focused, Is.Null);
    }

    [Test]
    public void AReplacedGuideGoesFirstAndTheNewOneIsFocusedNext()
    {
        var f = new GuideCameraFocus();
        var a = new object();
        var b = new object();
        f.Tick(a, false, 2, out _);
        Assert.That(f.Tick(b, true, 2, out _), Is.EqualTo(GuideCameraFocus.Step.Return));
        Assert.That(f.Tick(b, false, 2, out _), Is.EqualTo(GuideCameraFocus.Step.Focus));
        Assert.That(f.Focused, Is.SameAs(b));
    }
}
