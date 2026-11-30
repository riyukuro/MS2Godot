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

    /// <summary>
    /// The label wraps a word to a line the client's layout keeps on the line before (a three-line face over a two-line
    /// layout and shadow, or a word moved up a line by a hanging space at the same count): the face is drawn from the
    /// layout. Equal counts with no moved break, a field that does not wrap, and a label that draws an outline or soft
    /// shadow of its own (LineFace cannot draw those) keep the label's face.
    /// </summary>
    [TestCase(0, 0, 0f, true, false, 2, 3, true, TestName = "LabelWrapsToMoreLinesThanTheLayoutDrawsTheFaceFromTheLayout")]
    [TestCase(0, 0, 0f, true, false, 3, 2, true, TestName = "LabelWrapsToFewerLinesThanTheLayoutDrawsTheFaceFromTheLayout")]
    [TestCase(0, 0, 0f, true, false, 1, 2, true, TestName = "LayoutOneLineLabelTwoDrawsTheFaceFromTheLayout")]
    [TestCase(0, 0, 0f, true, false, 2, 2, false, TestName = "SameLineCountKeepsTheLabelFace")]
    [TestCase(0, 0, 0f, true, true, 2, 2, true, TestName = "AHungSpaceAtTheSameLineCountDrawsTheFaceFromTheLayout")]
    [TestCase(0, 0, 0f, false, false, 2, 3, false, TestName = "NoWrapKeepsTheLabelFace")]
    [TestCase(1, 0, 0f, true, true, 2, 3, false, TestName = "OutlineKeepsTheLabelFaceWhateverTheWrap")]
    [TestCase(0, 1, 1f, true, true, 2, 3, false, TestName = "SoftLabelShadowKeepsTheLabelFaceWhateverTheWrap")]
    public void TheFaceIsDrawnFromTheLayoutWhenTheLabelWrapsElsewhere(int outline, int shadowSize, float shadowAlpha, bool wraps, bool hung, int layoutLines, int labelLines, bool byLayout)
        => Assert.That(LabelLines.FaceByLayout(outline, shadowSize, shadowAlpha, wraps, hung, layoutLines, labelLines), Is.EqualTo(byLayout));
}
