using System.Text;
using System.Text.Json.Nodes;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// A field whose text grows by appendHtml keeps the lines of its paragraphs before the last one and lays out only the rest
/// (DocView::Format lays out the paragraphs that changed, sfr_render_03b.cpp:2282). Its lines, their offsets and heights
/// are those of a field given the whole html at once, whatever the pieces are: partial paragraphs, IMG chars, runs in another
/// size, line breaks, and an image whose size arrives after the text did.
/// </summary>
public class TextAppendLayoutTests
{
    static string Line(int i) => $"<img src='icon'/> <font color='#ffd200'>Player{i % 7}</font> : a chat line number {i} long enough to wrap once or twice in the log";

    (AsTextField Field, Player Player) Field(int icon = 16)
    {
        var rt = new Runtime();
        var layout = new JsonObject { ["movie"] = "t", ["stage"] = new JsonObject { ["width"] = 800, ["height"] = 600 }, ["symbols"] = new JsonObject(), ["root"] = new JsonObject() };
        var p = new Player(rt, layout);
        Runtime.Current = rt;
        p.ExportedImageSize = (movie, name) => name == "icon" ? (icon, icon) : null;
        var tf = (AsTextField)rt.GetClass("flash.text.TextField").Construct();
        tf.multiline = true; tf.wordWrap = true; tf.width = 300; tf.height = 100;
        p.Stage.addChild(tf);
        return (tf, p);
    }

    Func<string, double, string, double> width;
    Func<string, double> height, ascent;

    [SetUp]
    public void Measure()
    {
        (width, height, ascent) = (TextMeasure.Width, TextMeasure.HeightRatio, TextMeasure.AscentRatio);
        TextMeasure.Width = (font, size, s) => { double w = 0; foreach (char c in s) w += c == ' ' ? 0.3 : 0.55; return w * size; };
        TextMeasure.HeightRatio = _ => 1.0;
        TextMeasure.AscentRatio = _ => 0.8;
    }

    [TearDown]
    public void Restore() => (TextMeasure.Width, TextMeasure.HeightRatio, TextMeasure.AscentRatio) = (width, height, ascent);

    public static IEnumerable<TestCaseData> Appends()
    {
        foreach (var pieces in TextAppendHtmlTests.Pieces()) yield return new TestCaseData((object)pieces).SetName($"Pieces {pieces[0]}");
        yield return new TestCaseData((object)Enumerable.Range(0, 40).Select(i => (i == 0 ? "" : "<br>") + Line(i)).ToArray()).SetName("Chat log");
        yield return new TestCaseData((object)Enumerable.Range(0, 60).Select(i => $"word{i} ").ToArray()).SetName("One growing paragraph");
        yield return new TestCaseData((object)Enumerable.Range(0, 30).Select(i => i % 3 == 0 ? $"<p>para {i} starts</p>"
            : i % 3 == 1 ? $"<font size='{10 + i}'>big {i} run that is long enough to wrap</font>" : $" and <img src='icon'/> {i}").ToArray()).SetName("Sizes and images");
        yield return new TestCaseData((object)new[] { "a<br>", "<br>", "b<br><br>", "<img src='icon'/>", "<img src='none' width='40' height='30'/> c", "<br>" }).SetName("Empty lines and images at the end");
    }

    [TestCaseSource(nameof(Appends))]
    public void LinesOfAnAppendedFieldAreThoseOfTheWholeHtml(string[] pieces)
    {
        var (a, _) = Field();
        a.htmlText = pieces[0];
        Same(a, pieces[..1]);
        for (int i = 1; i < pieces.Length; i++)
        {
            a.AppendHtml(pieces[i]);
            Same(a, pieces[..(i + 1)]);
        }
    }

    [Test]
    public void AnImageSizeArrivingLateRelaysTheLinesBeforeIt()
    {
        var (a, p) = Field();
        var pieces = Enumerable.Range(0, 12).Select(i => (i == 0 ? "" : "<br>") + Line(i)).ToList();
        a.htmlText = pieces[0];
        for (int i = 1; i < 6; i++) { a.AppendHtml(pieces[i]); _ = a.numLines; }
        // the icon is wider now: every line with it wraps again, not only the appended ones
        p.ExportedImageSize = (movie, name) => name == "icon" ? (120, 40) : null;
        for (int i = 6; i < pieces.Count; i++) { a.AppendHtml(pieces[i]); _ = a.numLines; }
        Same(a, pieces.ToArray(), 120, 40);
    }

    static void Same(AsTextField a, string[] pieces, int iconW = 16, int iconH = 16)
    {
        var rt = new Runtime();
        var layout = new JsonObject { ["movie"] = "t", ["stage"] = new JsonObject { ["width"] = 800, ["height"] = 600 }, ["symbols"] = new JsonObject(), ["root"] = new JsonObject() };
        var p = new Player(rt, layout);
        var was = Runtime.Current;
        Runtime.Current = rt;
        p.ExportedImageSize = (movie, name) => name == "icon" ? (iconW, iconH) : null;
        var whole = (AsTextField)rt.GetClass("flash.text.TextField").Construct();
        whole.multiline = true; whole.wordWrap = true; whole.width = 300; whole.height = 100;
        p.Stage.addChild(whole);
        whole.htmlText = string.Concat(pieces);
        Runtime.Current = was;
        string at = $"after {pieces.Length} pieces";
        Assert.That(a.text, Is.EqualTo(whole.text), at);
        Assert.That(a.numLines, Is.EqualTo(whole.numLines), at);
        for (int i = 0; i < whole.numLines; i++)
        {
            Assert.That(a.getLineText(i), Is.EqualTo(whole.getLineText(i)), $"{at} line {i}");
            Assert.That(a.getLineOffset(i), Is.EqualTo(whole.getLineOffset(i)), $"{at} line {i}");
            Assert.That(a.getLineLength(i), Is.EqualTo(whole.getLineLength(i)), $"{at} line {i}");
        }
        Assert.That(a.textHeight, Is.EqualTo(whole.textHeight), at);
        Assert.That(a.maxScrollV, Is.EqualTo(whole.maxScrollV), at);
        Assert.That(a.bottomScrollV, Is.EqualTo(whole.bottomScrollV), at);
    }

    /// <summary>The asks after an append (numLines, maxScrollV, textHeight, the last line) cost the appended line's layout,
    /// not the log's: a 400 line log and a 100 line one pay the same, and far less than laying out the log again (~200 KB a
    /// line on an 1800 line chat log before).</summary>
    [Test]
    public void AsksAfterAnAppendLayOutOnlyTheNewParagraph()
    {
        long AfterAppend(int lines)
        {
            var (tf, _) = Field();
            var sb = new StringBuilder();
            for (int i = 0; i < lines; i++) sb.Append(i == 0 ? "" : "<br>").Append(Line(i));
            tf.htmlText = sb.ToString();
            _ = tf.maxScrollV;
            int k = lines;
            return Alloc.Least(() =>
            {
                tf.AppendHtml("<br>" + Line(k++));
                long before = GC.GetAllocatedBytesForCurrentThread();
                int n = tf.numLines + tf.maxScrollV + (int)tf.textHeight + tf.getLineText(tf.numLines - 1).Length;
                return GC.GetAllocatedBytesForCurrentThread() - before + (n < 0 ? 1 : 0);
            });
        }
        long small = AfterAppend(100), big = AfterAppend(400);
        TestContext.WriteLine($"asks after an append: {small} B on 100 lines, {big} B on 400 lines");
        Assert.That(big, Is.LessThan(MaxAskBytes));
        Assert.That(big - small, Is.LessThan(MaxGrowthBytes));
    }

    const long MaxAskBytes = 16_000;
    const long MaxGrowthBytes = 1_000;
}
