using Ms2.Ui;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public class LabelLinesTests
{
    /// <summary>
    /// A field with no filter keeps a new LabelSettings' shadow: size 1, colour transparent. The label draws no shadow, LineFace
    /// draws its face past one line at a fractional spacing, so its lines go at the exact advance like a filtered field's
    /// (ParagraphFormatter::FinalizeLine, sfr_render_03b.cpp:1743). Only an outline or a coloured soft shadow keeps the
    /// label's truncated placement.
    /// </summary>
    [TestCase(0, 1, 0f, true, TestName = "NoFilterTheDefaultTransparentShadowIsExact")]
    [TestCase(0, 0, 0f, true, TestName = "BlurredFilterTheGlyphShadowIsExact")]
    [TestCase(0, 0, 1f, true, TestName = "HardDropShadowIsExact")]
    [TestCase(0, 1, 1f, false, TestName = "SoftLabelShadowKeepsTheLabelPlacement")]
    [TestCase(1, 0, 0f, false, TestName = "OutlineKeepsTheLabelPlacement")]
    public void TheLayoutIsExactUnlessTheLabelDrawsAnOutlineOrASoftShadow(int outline, int shadowSize, float shadowAlpha, bool exact)
        => Assert.That(LabelLines.Exact(outline, shadowSize, shadowAlpha), Is.EqualTo(exact));
}
