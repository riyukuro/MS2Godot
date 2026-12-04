using System.Xml.Linq;
using Ms2.Formats.Options;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The depth of field step (<see cref="DepthOfField"/>): on only with GameOption.xml's advancedEffect
/// (CDepthOfFieldManager::Initialize, depthoffieldmanager.cpp:56-79), and the postprocessing.fxo Dof_* pixel shaders' math:
/// the depth mask with gfStrength 1.5, the fore blur and the blur weights.
/// </summary>
public class DepthOfFieldTests
{
    static GameOption.Graphic Loaded(string graphic)
    {
        var o = new GameOption(0);
        o.Load(XDocument.Parse($"<ms2>{graphic}</ms2>"), _ => true);
        return o.GraphicOption;
    }

    [Test]
    public void OnlyAdvancedEffectTurnsItOn()
    {
        Assert.That(DepthOfField.Enabled(new GameOption.Graphic()), Is.False, "off by default (Reset)");
        Assert.That(DepthOfField.Enabled(Loaded(@"<graphic quality=""3"" displayHdr=""true""/>")), Is.False);
        Assert.That(DepthOfField.Enabled(Loaded(@"<graphic advancedEffect=""true""/>")), Is.True);
        Assert.That(DepthOfField.Enabled(null), Is.False);
    }

    [Test]
    public void TheMaskBlursNearerThanNearAndFadesInPastFar()
    {
        const float near = 250, far = 18000;
        Assert.That(DepthOfField.Mask(0, near, far), Is.EqualTo(0f), "nothing drawn: killed, the click's black");
        Assert.That(DepthOfField.Mask(50, near, far), Is.EqualTo(1f), "1.5 * 0.8 clamps");
        Assert.That(DepthOfField.Mask(200, near, far), Is.EqualTo(0.3f).Within(1e-6f), "1.5 * (1 - 200 / 250)");
        Assert.That(DepthOfField.Mask(250, near, far), Is.EqualTo(0f));
        Assert.That(DepthOfField.Mask(5000, near, far), Is.EqualTo(0f), "in focus between near and far");
        Assert.That(DepthOfField.Mask(18000, near, far), Is.EqualTo(0f));
        Assert.That(DepthOfField.Mask(18400, near, far), Is.EqualTo(0.3f).Within(1e-6f), "1.5 * 400 * 0.0005");
        Assert.That(DepthOfField.Mask(19000, near, far), Is.EqualTo(0.75f).Within(1e-6f));
        Assert.That(DepthOfField.Mask(40000, near, far), Is.EqualTo(1f));
    }

    [Test]
    public void TheForeBlurSpreadsTheLargestWeightedTap()
    {
        var taps = new float[15];
        taps[7] = 1;
        Assert.That(DepthOfField.Fore(taps), Is.EqualTo(1f).Within(1e-5f), "the centre: w0 * 1 / w0");
        taps[7] = 0;
        taps[10] = 1;   // three texels off
        Assert.That(DepthOfField.Fore(taps), Is.EqualTo(0.081638f * 7.42951f).Within(1e-5f));
        taps[0] = 1;    // seven texels off: a smaller weight, the larger tap stays
        Assert.That(DepthOfField.Fore(taps), Is.EqualTo(0.081638f * 7.42951f).Within(1e-5f));
        Assert.That(DepthOfField.ForeScale * DepthOfField.BlurWeights[0], Is.EqualTo(1f).Within(1e-5f));
    }

    [Test]
    public void TheBlursFifteenTapsSumToOne()
    {
        var w = DepthOfField.BlurWeights;
        float sum = w[0];
        for (int i = 1; i < w.Length; i++) sum += 2 * w[i];
        Assert.That(w, Has.Length.EqualTo(8));
        Assert.That(sum, Is.EqualTo(1f).Within(1e-5f));
    }

    [Test]
    public void TheClientsDepthIsTheViewDepthLessTheNearPlane()
    {
        Assert.That(DepthOfField.ClientDepth(10, 10, 100000), Is.EqualTo(0f));
        Assert.That(DepthOfField.ClientDepth(260, 10, 100000), Is.EqualTo(250.025f).Within(1e-3f));
        Assert.That(DepthOfField.ClientDepth(100000, 10, 100000), Is.EqualTo(100000f).Within(1e-1f));
    }

    [Test]
    public void TheRangeStartsAtTheEffectFilesDefaults()
    {
        Assert.That((DepthOfField.DefaultNear, DepthOfField.DefaultFar, DepthOfField.Strength), Is.EqualTo((250f, 18000f, 1.5f)));
    }
}
