using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public class PcNameTagRulesTests
{
    [Test]
    public void ALivingPlayerHiddenByItsBuffsOrCulledHasNoTag()
    {
        Assert.That(PcNameTagRules.Hidden(dead: false, culled: false, buffHidden: true), Is.True, "stealth buff");
        Assert.That(PcNameTagRules.Hidden(dead: false, culled: true, buffHidden: false), Is.True, "culled");
        Assert.That(PcNameTagRules.Hidden(dead: false, culled: false, buffHidden: false), Is.False, "plain");
    }

    [Test]
    public void ADeadPlayerKeepsItsTag()
    {
        Assert.That(PcNameTagRules.Hidden(dead: true, culled: false, buffHidden: true), Is.False);
        Assert.That(PcNameTagRules.Hidden(dead: true, culled: true, buffHidden: false), Is.False);
    }
}
