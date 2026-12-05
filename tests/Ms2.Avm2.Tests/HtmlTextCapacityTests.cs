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

    static readonly string[] Shapes =
    {
        "plain text",
        "<b>bold</b> &amp; <i>it</i>",
        "<p>a</p><p>b</p><li>c</li><li>d</li><br><br><br>",
        "a < b and c",
        "tail <font color='#ff0000'",
        "&lt;&gt;&quot;&#65;&#x42;&nbsp;&amp",                                                     // entities, one unended
        "<font color='#ff0000'><font size='14'>in<font color='#00ff00'>ner</font></font>out",       // nested, one left open
        "<p align='center'><p>inner p</p></p><textformat leading='2'><li>x</li></textformat>",
        "a<b>c</b>\\nd<tab>e<img src='x' width='4' height='4'>f<sbr>",                             // a literal \n, TAB, IMG, SBR
        "\ud83d\ude00 pair <u>\ud83d\ude00</u>",                                                // surrogate pairs
        "<![CDATA[x]]> <!-- note --> <unknown attr='>'>t</unknown>",
        "</font></p>closing only<a<b>",
        "",
    };

    // the three ways the parser is built: AsTextField.SetHtml, TextNode.SetHtml and HtmlText.Parse
    static readonly (char NewLine, bool Literal, bool PerChar)[] Modes = { ('\r', false, true), ('\n', true, false), ('\n', false, false) };

    [Test]
    public void TextAndFormatsMatchAnHtmlSizedParser([ValueSource(nameof(Shapes))] string html, [Values(0, 1, 2)] int mode, [Values(true, false)] bool multiline)
    {
        var (nl, literal, perChar) = Modes[mode];
        int capacity = HtmlText.TextCapacity(html);
        var a = new HtmlText.Parser(multiline, nl, literal, perChar, capacity);
        a.Feed(html);
        var b = new HtmlText.Parser(multiline, nl, literal, perChar, html.Length);
        b.Feed(html);
        Assert.That(a.Text(0), Is.EqualTo(b.Text(0)));
        Assert.That(a.Formats.AsSpan(0, a.Count).ToArray(), Is.EqualTo(b.Formats.AsSpan(0, b.Count).ToArray()));
        // the capacity is a bound on what one feed adds: the buffers never grow while it is parsed
        Assert.That(a.Length, Is.LessThanOrEqualTo(capacity));
        Assert.That(a.Formats.Length, Is.EqualTo(Math.Max(16, capacity)), "formats grew");
    }

    [Test]
    public void AnOpenTagIsCountedAsText()
    {
        Assert.That(HtmlText.TextCapacity("ab<c"), Is.EqualTo(4));
        Assert.That(HtmlText.TextCapacity("<b>ab</b>"), Is.EqualTo(4));
    }
}
