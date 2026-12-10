using Ms2.Formats.Options;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The outline blur's taps (<see cref="OutlineBlur"/>) against the client's registers in a 1280x720 frame: OuterBlur_H's
/// c0..c8 all zero, OuterBlur_V's c0..c8.x = (i - 4) * 0.00078125, the weights .05 .09 .13 .15 .16 (def c9 / c10); and
/// ResetScreenRatio's other branch for a window taller than wide (the across pass steps, the down pass is a copy).
/// </summary>
public class OutlineBlurTests
{
    [Test]
    public void WeightsAreTheShadersAndSumToOne()
    {
        Assert.That(OutlineBlur.Weights, Is.EqualTo(new[] { 0.05f, 0.09f, 0.13f, 0.15f, 0.16f, 0.15f, 0.13f, 0.09f, 0.05f }));
        Assert.That(OutlineBlur.Weights.Sum(), Is.EqualTo(1f).Within(1e-6f));
    }

    [Test]
    public void AcrossPassOffsetsAreAllZero()
    {
        Assert.That(OutlineBlur.AcrossStep(1280, 720), Is.EqualTo(0f));
        Assert.That(OutlineBlur.Offsets(OutlineBlur.AcrossStep(1280, 720)), Is.All.EqualTo(0f));
    }

    [Test]
    public void DownPassStepsOneTexelOfTheWidth()
    {
        var o = OutlineBlur.Offsets(OutlineBlur.DownStep(1280, 720));
        for (int i = 0; i < 9; i++) Assert.That(o[i], Is.EqualTo((i - 4) * 0.00078125f).Within(1e-9f), $"c{i}.x");
        Assert.That(OutlineBlur.DownStep(1024, 768), Is.EqualTo(1f / 1024f), "the upload at a 1024 wide window");
    }

    [Test]
    public void DownPassRowsAt1280x720()
    {
        var rows = OutlineBlur.Rows(1280, 720);
        Assert.That(rows.Keys, Is.EqualTo(new[] { -2, -1, 0, 1, 2 }));
        Assert.That(rows.Values, Is.EqualTo(new[] { 0.14f, 0.28f, 0.16f, 0.28f, 0.14f }).Within(1e-6f));
    }

    [Test]
    public void PortraitStepsAcrossOneTexelOfTheHeight()
    {
        Assert.That(OutlineBlur.AcrossStep(720, 1280), Is.EqualTo(1f / 1280f), "a taller window blurs across");
        Assert.That(OutlineBlur.DownStep(720, 1280), Is.EqualTo(0f), "and its down pass is a copy");
        Assert.That(OutlineBlur.Steps(720, 1280), Is.EqualTo((1f / 1280f, 0f)));
        var cols = OutlineBlur.Rows(720, 1280);
        Assert.That(cols.Keys, Is.EqualTo(new[] { -2, -1, 0, 1, 2 }), "the across taps land 0.5625 column apart");
        Assert.That(cols.Values, Is.EqualTo(new[] { 0.14f, 0.28f, 0.16f, 0.28f, 0.14f }).Within(1e-6f));
    }

    [Test]
    public void SquareWindowStepsDown()
    {
        Assert.That(OutlineBlur.AcrossStep(1000, 1000), Is.EqualTo(0f));
        Assert.That(OutlineBlur.DownStep(1000, 1000), Is.EqualTo(1f / 1000f));
    }
}
