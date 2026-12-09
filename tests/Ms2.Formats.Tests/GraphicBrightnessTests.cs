using Ms2.Formats.Options;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The graphic brightness option: the client's gamma ramp (SetBrightness, gameoptionstruct.cpp:2141) as a shift of the
/// drawn image, identity at the option's reset value.</summary>
public class GraphicBrightnessTests
{
    [Test]
    public void TheResetValueLeavesTheImageUnchanged()
    {
        Assert.That(new GameOption.Graphic().Brightness, Is.EqualTo(GraphicBrightness.Baseline));
        Assert.That(GraphicBrightness.Offset(new GameOption.Graphic().Brightness), Is.EqualTo(0f));
    }

    [Test]
    public void TheShiftIsTheRampsStepsOver255()
    {
        Assert.That(GraphicBrightness.Offset(26), Is.EqualTo(25 / 255f).Within(1e-6f));
        Assert.That(GraphicBrightness.Offset(-24), Is.EqualTo(-25 / 255f).Within(1e-6f));
        Assert.That(GraphicBrightness.Offset(100), Is.GreaterThan(GraphicBrightness.Offset(50)));
    }

    /// <summary>The ramp is the client's for every level and for values outside the dialog range: the shift clamps at both ends.</summary>
    [Test]
    public void TheRampClampsAtBothEnds()
    {
        foreach (int n in new[] { -300, -64, -1, 0, 1, 5, 64, 300 })
            for (int level = 0; level < 256; level++)
            {
                int expect = level + n < 0 ? 0 : level + n > 255 ? 255 : level + n;
                Assert.That(GraphicBrightness.Ramp(n, level), Is.EqualTo(expect), $"n {n} level {level}");
            }
    }

    /// <summary>The value read from the option file reaches the shift (the consumer reads <see cref="GameOption.Graphic.Brightness"/>).</summary>
    [Test]
    public void TheFileValueReachesTheShift()
    {
        var d = System.Xml.Linq.XDocument.Parse("<GameOption><graphic brightness=\"41\"/></GameOption>");
        var g = new GameOption.Graphic();
        g.Load(d);
        Assert.That(g.Brightness, Is.EqualTo(41));
        Assert.That(GraphicBrightness.Offset(g.Brightness), Is.EqualTo(40 / 255f).Within(1e-6f));
    }

    /// <summary>The client's ramp acts only on an exclusive full-screen device (screen mode 0); window and full window show no shift.</summary>
    [Test]
    public void OnlyFullScreenShowsTheShift()
    {
        Assert.That(GraphicBrightness.Effective(1, 41), Is.EqualTo(GraphicBrightness.Baseline));
        Assert.That(GraphicBrightness.Effective(2, 41), Is.EqualTo(GraphicBrightness.Baseline));
        Assert.That(GraphicBrightness.Effective(0, 41), Is.EqualTo(41));
        Assert.That(GraphicBrightness.Offset(GraphicBrightness.Effective(2, 41)), Is.EqualTo(0f));
    }
}
