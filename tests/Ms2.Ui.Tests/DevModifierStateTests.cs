using Ms2Godot;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The dev endpoint's modifier bookkeeping: a mouse request must not release a modifier a script holds.</summary>
public class DevModifierStateTests
{
    static readonly DevModifierState.Mods None = default;

    [Test]
    public void AScriptedHoldInTheSameFrameIsNotSynthesizedOrReleased()
    {
        var s = new DevModifierState();
        s.Key("Shift", true);                  // buffered: the real keyboard state still says no Shift
        var (effective, synth) = s.Resolve(None, shift: true, ctrl: null, alt: null, meta: null);
        Assert.That(effective.Shift, Is.True);
        Assert.That(synth, Is.EqualTo(None), "no synthesized press, so no release at the end of the request");
    }

    [Test]
    public void AModifierNobodyHoldsIsSynthesizedForTheRequest()
    {
        var s = new DevModifierState();
        var (effective, synth) = s.Resolve(None, shift: true, ctrl: null, alt: null, meta: null);
        Assert.That((effective.Shift, synth.Shift), Is.EqualTo((true, true)));
    }

    [Test]
    public void AHeldModifierIsInheritedAndAReleasedOneIsNot()
    {
        var s = new DevModifierState();
        s.Key("Ctrl", true);
        Assert.That(s.Resolve(None, null, null, null, null).Effective.Ctrl, Is.True, "inherited from the scripted hold");
        s.Key("Ctrl", false);
        Assert.That(s.Resolve(None, null, null, null, null).Effective.Ctrl, Is.False);
        Assert.That(s.Resolve(new DevModifierState.Mods(false, true, false, false), null, null, null, null).Effective.Ctrl, Is.True, "inherited from the real keyboard");
        Assert.That(s.Resolve(new DevModifierState.Mods(false, true, false, false), null, false, null, null).Effective.Ctrl, Is.False, "an explicit false wins");
    }
}
