using System.Text.Json.Nodes;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// A text format's left and right margins (DefineEditText's, or a script's setTextFormat) inset every line the way Scaleform's
/// ParagraphFormatter does (sfr_render_03b.cpp:1712-1729, :1920-1922): a left line starts at the left margin, a right line ends
/// at the right margin, a centred line centres between them and a wrapped line breaks inside them. TextInputToken's price
/// field is right aligned with a 20 px right margin that keeps the digits clear of its currency icon.
/// </summary>
public class TextMarginTests
{
    static AsTextField Field(string text, string align, double left, double right, bool wrap = false, double width = 200)
    {
        var rt = new Runtime();
        var layout = new JsonObject { ["movie"] = "t", ["stage"] = new JsonObject { ["width"] = 800, ["height"] = 600 }, ["symbols"] = new JsonObject(), ["root"] = new JsonObject() };
        var p = new Player(rt, layout);
        Runtime.Current = rt;
        var tf = (AsTextField)rt.GetClass("flash.text.TextField").Construct();
        tf.multiline = wrap; tf.wordWrap = wrap; tf.width = width; tf.height = 100;
        tf.text = text;
        tf.Format ??= (AsTextFormat)rt.GetClass("flash.text.TextFormat").Construct();
        tf.Format.align = align;
        tf.Format.leftMargin = left;
        tf.Format.rightMargin = right;
        p.Stage.addChild(tf);
        return tf;
    }

    [Test]
    public void ARightMarginEndsARightLineThatFarIn()
    {
        double plain = Field("12345", "right", 0, 0).getCharBoundaries(0).x;
        var tf = Field("12345", "right", 0, 20);
        Assert.That(tf.getCharBoundaries(0).x, Is.EqualTo(plain - 20).Within(0.01));
        var end = tf.getCharBoundaries(4);
        Assert.That(end.x + end.width, Is.EqualTo(200 - 2 - 20).Within(0.01), "the last digit ends at the box less its gutter and margin");
    }

    [Test]
    public void ALeftMarginStartsALeftLineThatFarIn()
    {
        Assert.That(Field("12345", "left", 0, 0).getCharBoundaries(0).x, Is.EqualTo(2).Within(0.01));
        Assert.That(Field("12345", "left", 10, 0).getCharBoundaries(0).x, Is.EqualTo(12).Within(0.01));
    }

    [Test]
    public void ACentredLineCentresBetweenTheMargins()
    {
        var tf = Field("12345", "center", 10, 30);
        var first = tf.getCharBoundaries(0);
        var last = tf.getCharBoundaries(4);
        double w = last.x + last.width - first.x;
        Assert.That(first.x, Is.EqualTo(2 + (196 - 10) / 2.0 - (w + 30) / 2 + 10).Within(0.01));
    }

    [Test]
    public void APressGoesToTheCharWhereTheMarginPutsIt()
    {
        var tf = Field("12345", "right", 0, 20);
        var c = tf.getCharBoundaries(2);
        Assert.That(tf.CursorPosAtPoint(c.x + c.width * 0.25, c.y + c.height / 2), Is.EqualTo(2));
        Assert.That(tf.CursorPosAtPoint(c.x + c.width * 0.75, c.y + c.height / 2), Is.EqualTo(3));
        // just left of where the margin ends the line (the box less its gutter and margin): after the last digit
        Assert.That(tf.CursorPosAtPoint(200 - 2 - 20 - 0.5, c.y + c.height / 2), Is.EqualTo(5));
    }

    [Test]
    public void ALineWrapsInsideTheMargins()
    {
        const string text = "aaaa bbbb cccc dddd";
        var plain = Field(text, "left", 0, 0, wrap: true, width: 400);
        double full = plain.getCharBoundaries(text.Length - 1).x + plain.getCharBoundaries(text.Length - 1).width - 2;
        var tf = Field(text, "left", 0, 0, wrap: true, width: full + 4 + 1);
        Assert.That(tf.numLines, Is.EqualTo(1), "the line fits the box less its gutters");
        tf = Field(text, "left", 0, 20, wrap: true, width: full + 4 + 1);
        Assert.That(tf.numLines, Is.GreaterThan(1), "and breaks once the right margin takes its room");
    }
}
