using System.Xml.Linq;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The screenMasking part (<see cref="EffectScreenMaskParam"/>): CPostEffectParam::vfunc_1, CEffectParam::vfunc_1 and
/// ScreenMaskingEffectParam::vfunc_1 read each value, the constructor keeps a min above 0 and a max below 1.</summary>
public class ScreenMaskParamTests
{
    static EffectPart Part(string effect) =>
        EffectTable.Parse(XDocument.Parse("<ms2><effects>" + effect + "</effects></ms2>"))[0];

    [Test]
    public void ThePartReadsTheFadeValuesAndTheInterpolators()
    {
        var part = Part("<effect type=\"screenMasking\" texture=\"black.tga\" fadeEndDuration=\"3\" holdDuration=\"1\" fadeStartDuration=\"0.1\""
            + " fadeStartInterpolator=\"log\" fadeEndInterpolator=\"exp\" useFade=\"true\" loop=\"true\" startDelay=\"0.5\" blendingMax=\"1.0\" blendingMin=\"0.0\"/>");
        Assert.That(part.TypeId, Is.EqualTo(EffectSkipTable.TypeScreenMasking));
        var p = part.ScreenMask;
        Assert.That(p, Is.Not.Null, "the part has a param");
        Assert.That((p.Texture, p.UseFade, p.Loop, p.FadeStart, p.Hold, p.FadeEnd), Is.EqualTo(("black.tga", true, true, 0.1f, 1f, 3f)));
        Assert.That((p.FadeStartInterpolator, p.FadeEndInterpolator, p.StartDelay), Is.EqualTo((2, 3, 0.5f)));
    }

    [Test]
    public void AbsentValuesKeepTheClientsDefaults()
    {
        var p = Part("<effect type=\"screenMasking\"/>").ScreenMask;
        Assert.That((p.Texture, p.UseFade, p.Loop, p.FadeStartInterpolator, p.FadeEndInterpolator), Is.EqualTo(("title_make_ch.tga", false, false, 1, 1)));
        Assert.That((p.EffectiveMin, p.EffectiveMax), Is.EqualTo((0f, 1f)));
    }

    [Test]
    public void TheRangeIsTakenOnlyInsideZeroToOne()
    {
        var p = Part("<effect type=\"screenMasking\" blendingMin=\"0.25\" blendingMax=\"0.5\"/>").ScreenMask;
        Assert.That((p.EffectiveMin, p.EffectiveMax), Is.EqualTo((0.25f, 0.5f)));
        p = Part("<effect type=\"screenMasking\" blendingMin=\"-1\" blendingMax=\"2\"/>").ScreenMask;
        Assert.That((p.EffectiveMin, p.EffectiveMax), Is.EqualTo((0f, 1f)));
    }
}
