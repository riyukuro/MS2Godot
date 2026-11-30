using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public class PcNameTagRulesTests
{
    const int Idle = 1, Observer = 0x3f;

    [Test]
    public void ALivingPlayerHiddenByItsBuffsOrCulledHasNoTag()
    {
        Assert.That(PcNameTagRules.Hidden(Idle, dead: false, culled: false, buffHidden: true), Is.True, "stealth buff");
        Assert.That(PcNameTagRules.Hidden(Idle, dead: false, culled: true, buffHidden: false), Is.True, "culled");
        Assert.That(PcNameTagRules.Hidden(Idle, dead: false, culled: false, buffHidden: false), Is.False, "plain");
    }

    [Test]
    public void ADeadPlayerKeepsItsTag()
    {
        Assert.That(PcNameTagRules.Hidden(Idle, dead: true, culled: false, buffHidden: true), Is.False);
        Assert.That(PcNameTagRules.Hidden(Idle, dead: true, culled: true, buffHidden: false), Is.False);
    }

    [Test]
    public void AnObservingPlayerHasNoTagDeadOrNot()
    {
        // uinametag.cpp:320-324: state 0x3f returns 1 before the death argument is read
        Assert.That(PcNameTagRules.Hidden(Observer, dead: false, culled: false, buffHidden: false), Is.True);
        Assert.That(PcNameTagRules.Hidden(Observer, dead: true, culled: false, buffHidden: false), Is.True);
    }
}
