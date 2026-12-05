using System.Text.Json.Nodes;
using Ms2.Avm2.Flash;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// A parser's buffers are sized by the text an html holds, not by the html's length: a field keeps the parser's formats, one per
/// char of the text, and a tooltip's html is mostly FONT markup (GitHub issue #12).
/// </summary>
public class HtmlTextCapacityTests
{
    // a gear tooltip row's shape: a few chars of text in several FONT elements
    static readonly string Row =
        "<font face='$NormalFont' size='12' color='#b4b4b4'>Attack</font><font face='$NormalFont' size='12' color='#5ad94f'> +12</font><br>";

    [Test]
    public void FormatsAreSizedByTheText()
    {
        var html = string.Concat(Enumerable.Repeat(Row, 8));
        var p = new HtmlText.Parser(true, '\r', false, true, HtmlText.TextCapacity(html));
        p.Feed(html);
        Assert.That(p.Count, Is.LessThan(html.Length / 4));
        Assert.That(p.Formats.Length, Is.LessThanOrEqualTo(Math.Max(16, 2 * p.Count)), "formats sized by the html, not its text");
    }

    // what setting a field's html allocates (the parser's text and formats, which the field keeps, and the field's own strings);
    // with the formats sized by the html it was 76.5 KB here, 37.9 KB sized by the text
    [Test]
    public void SettingATooltipHtmlAllocatesForItsText()
    {
        var rt = new Runtime();
        var layout = new JsonObject { ["movie"] = "t", ["stage"] = new JsonObject { ["width"] = 800, ["height"] = 600 }, ["symbols"] = new JsonObject(), ["root"] = new JsonObject() };
        var player = new Player(rt, layout);
        Runtime.Current = rt;
        var tf = (AsTextField)rt.GetClass("flash.text.TextField").Construct();
        tf.multiline = true; tf.wordWrap = true; tf.width = 300; tf.height = 100;
        player.Stage.addChild(tf);
        var html = string.Concat(Enumerable.Repeat(Row, 8));
        for (int i = 0; i < 3; i++) { tf.htmlText = ""; tf.htmlText = html + i; }
        long most = 0;
        for (int i = 0; i < 5; i++)
        {
            tf.htmlText = "";
            long before = GC.GetAllocatedBytesForCurrentThread();
            tf.htmlText = html + i;
            most = Math.Max(most, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        TestContext.Out.WriteLine($"htmlText set: {most} B for {html.Length} chars of html");
        Assert.That(most, Is.LessThan(CapBytes));
    }
    const long CapBytes = 48 * 1024;

    [TestCase("plain text")]
    [TestCase("<b>bold</b> &amp; <i>it</i>")]
    [TestCase("<p>a</p><p>b</p><li>c</li><li>d</li><br><br><br>")]
    [TestCase("a < b and c")]
    [TestCase("tail <font color='#ff0000'")]
    public void TextAndFormatsMatchAnHtmlSizedParser(string html)
    {
        var a = new HtmlText.Parser(true, '\r', false, true, HtmlText.TextCapacity(html));
        a.Feed(html);
        var b = new HtmlText.Parser(true, '\r', false, true, html.Length);
        b.Feed(html);
        Assert.That(a.Text(0), Is.EqualTo(b.Text(0)));
        Assert.That(a.Formats.AsSpan(0, a.Count).ToArray(), Is.EqualTo(b.Formats.AsSpan(0, b.Count).ToArray()));
    }

    [Test]
    public void AnOpenTagIsCountedAsText()
    {
        Assert.That(HtmlText.TextCapacity("ab<c"), Is.EqualTo(4));
        Assert.That(HtmlText.TextCapacity("<b>ab</b>"), Is.EqualTo(4));
    }
}
