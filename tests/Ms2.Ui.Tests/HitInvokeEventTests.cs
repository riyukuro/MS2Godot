using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Which invoke event a damage record plays on its target's buff list (PlayInvokeEffectsByEvent @0x14096fb20 from the hit
/// records): a dot 0, a cast's hit and a splash's 1 when the attack is found and does not disable it, for a PC and for an npc
/// alike (CNpc::vfunc_35 calls it at 0x141098aa1 as PC::vfunc_35 does).
/// </summary>
public class HitInvokeEventTests
{
    [Test]
    public void ACastOrASplashPlaysTheHitEventADotTheTickEvent()
    {
        var plain = new SkillAttackDamage();
        var off = new SkillAttackDamage { InvokeEffectDisable = 1 };
        Assert.That(new[] { 1, 5, 6 }.Select(m => AdditionalBuffList.HitInvokeEvent(m, plain)), Is.EqualTo(new[] { 1, 1, 1 }));
        Assert.That(new[] { 1, 5, 6 }.Select(m => AdditionalBuffList.HitInvokeEvent(m, off)), Is.EqualTo(new[] { -1, -1, -1 }),
            "invokeEffectDisable");
        Assert.That(AdditionalBuffList.HitInvokeEvent(5, null), Is.EqualTo(-1), "an attack that is not found");
        Assert.That(new[] { AdditionalBuffList.HitInvokeEvent(3, null), AdditionalBuffList.HitInvokeEvent(3, off) }, Is.EqualTo(new[] { 0, 0 }),
            "a dot plays the tick event whatever its attack");
        Assert.That(new[] { 0, 2, 4, 7 }.Select(m => AdditionalBuffList.HitInvokeEvent(m, plain)), Is.EqualTo(new[] { -1, -1, -1, -1 }),
            "no other record plays one");
    }
}
