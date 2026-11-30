using System.Xml.Linq;
using Ms2.Formats.World;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The screenMasking effect's clock (<see cref="ScreenMaskEffect"/>, CScreenEffectBase and ScreenMaskingEffect), worked by hand
/// on the effect the wizard tutorial's cut scene sets for its black fade: fade start 0.1 s (log), hold 1 s, fade end 3 s (exp),
/// looping, strength 0 to 1.
/// </summary>
public class ScreenMaskEffectTests
{
    static EffectScreenMaskParam Param(string attrs) =>
        EffectTable.Parse(XDocument.Parse("<ms2><effects><effect type=\"screenMasking\" " + attrs + "/></effects></ms2>"))[0].ScreenMask;

    const string FastFadeIn = "texture=\"black.tga\" fadeEndDuration=\"3\" holdDuration=\"1\" fadeStartDuration=\"0.1\" fadeStartInterpolator=\"log\""
        + " fadeEndInterpolator=\"exp\" useFade=\"true\" loop=\"true\" blendingMax=\"1.0\" blendingMin=\"0.0\"";

    [Test]
    public void ALoopingFadeInHoldsTheFullMaskUntilItIsRemoved()
    {
        var m = new ScreenMaskEffect(Param(FastFadeIn));
        m.Start(10);
        Assert.That(m.Active && m.Blend == 0f, "started: on, nothing covered");
        m.Tick(10.0);
        Assert.That(m.Blend, Is.EqualTo(0f).Within(1e-4), "at the first frame");
        m.Tick(10.05);
        // log curve: log(0.5 * 10 + 1) / 2.397895
        Assert.That(m.Blend, Is.EqualTo(MathF.Log(6f) / 2.397895f).Within(1e-3), "halfway through the fade start, on the log curve");
        m.Tick(10.1);
        Assert.That(m.Blend, Is.EqualTo(1f).Within(1e-4), "the fade start is over");
        foreach (double t in new[] { 10.5, 11.2, 15, 60, 600 })
        {
            Assert.That(m.Tick(t), Is.True, $"alive at {t}");
            Assert.That(m.Blend, Is.EqualTo(1f).Within(1e-4), $"held at {t}: a looping mask does not clear by itself");
        }
    }

    [Test]
    public void TheRemoveFadesTheMaskOutOverTheFadeEnd()
    {
        var m = new ScreenMaskEffect(Param(FastFadeIn));
        m.Start(10);
        m.Tick(15);
        m.RequestEnd(15);
        m.Tick(15);
        Assert.That(m.Blend, Is.EqualTo(1f).Within(1e-4), "the remove starts from the full mask");
        m.Tick(16.5);
        // exp curve at 0.5: (exp(2.5) - 1) / 147.41316, the mask is 1 minus that while fading out
        Assert.That(m.Blend, Is.EqualTo(1f - (MathF.Exp(2.5f) - 1f) / 147.41316f).Within(1e-3), "half way out on the exp curve");
        float last = m.Blend;
        for (double t = 16.6; t < 18; t += 0.1)
        {
            m.Tick(t);
            Assert.That(m.Blend, Is.LessThanOrEqualTo(last + 1e-6f), "never darker while fading out");
            last = m.Blend;
        }
        m.Tick(17.99);
        Assert.That(m.Blend, Is.LessThan(0.05f), "all but clear at the fade end");
        Assert.That(m.Tick(18.01), Is.False, "ended at the fade end");
        Assert.That((m.Done, m.Active, m.Blend), Is.EqualTo((true, false, 0f)), "stopped, the mask constant 0");
    }

    [Test]
    public void AFadeThatDoesNotLoopEndsByItself()
    {
        var m = new ScreenMaskEffect(Param("useFade=\"true\" fadeStartDuration=\"1\" holdDuration=\"1\" fadeEndDuration=\"1\" texture=\"white.tga\""));
        m.Start(0);
        m.Tick(0.5);
        Assert.That(m.Blend, Is.EqualTo(0.5f).Within(1e-4), "linear in");
        m.Tick(1.5);
        Assert.That(m.Blend, Is.EqualTo(1f).Within(1e-4), "held");
        m.Tick(2.5);
        Assert.That(m.Blend, Is.EqualTo(0.5f).Within(1e-4), "linear out");
        Assert.That(m.Tick(3.0), Is.True);
        Assert.That(m.Tick(3.1), Is.False, "over at the duration, the sum of the three");
        Assert.That(m.Blend, Is.EqualTo(0f));
    }

    [Test]
    public void TheStrengthRangeIsTheParamsOnlyInsideZeroToOne()
    {
        var m = new ScreenMaskEffect(Param("useFade=\"true\" fadeStartDuration=\"1\" loop=\"true\" blendingMin=\"0.2\" blendingMax=\"0.6\""));
        m.Start(0);
        m.Tick(2);
        Assert.That(m.Blend, Is.EqualTo(0.6f).Within(1e-4), "the largest is the param's blendingMax below 1");
        var n = new ScreenMaskEffect(Param("useFade=\"true\" fadeStartDuration=\"1\" loop=\"true\" blendingMin=\"-3\" blendingMax=\"9\""));
        n.Start(0);
        n.Tick(0.5);
        Assert.That(n.Blend, Is.EqualTo(0.5f).Within(1e-4), "a min at or below 0 and a max at or above 1 are not taken");
        n.Tick(2);
        Assert.That(n.Blend, Is.EqualTo(1f).Within(1e-4));
    }

    [Test]
    public void AnEffectWithoutFadeShowsTheMaskAtOnceUntilItsDuration()
    {
        var m = new ScreenMaskEffect(Param("duration=\"2\""));
        m.Start(0);
        m.Tick(0.1);
        Assert.That(m.Blend, Is.EqualTo(1f), "state 0 with alpha 1: the whole mask");
        Assert.That(m.Tick(1.9), Is.True);
        Assert.That(m.Tick(2.1), Is.False, "a non-looping effect without fade is set to end at construction: over at its duration");
        Assert.That(m.Blend, Is.EqualTo(0f));
    }

    [Test]
    public void AnEffectAskedToEndBeforeItStartsStops()
    {
        var m = new ScreenMaskEffect(Param(FastFadeIn));
        m.RequestEnd(0);
        Assert.That((m.Done, m.Active), Is.EqualTo((true, false)));
    }
}
