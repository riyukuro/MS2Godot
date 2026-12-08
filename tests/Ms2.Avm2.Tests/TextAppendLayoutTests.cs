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

    static void Same(AsTextField a, string[] pieces, int iconW = 16, int iconH = 16) =>
        Same(a, string.Concat(pieces), $"after {pieces.Length} pieces", iconW, iconH);

    /// <summary>The field answers every line, char, metric and scroll getter as a field given <paramref name="html"/> at once.</summary>
    static void Same(AsTextField a, string html, string at, int iconW = 16, int iconH = 16)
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
        whole.htmlText = html;
        Runtime.Current = was;
        Assert.That(a.text, Is.EqualTo(whole.text), at);
        Assert.That(a.numLines, Is.EqualTo(whole.numLines), at);
        for (int i = 0; i < whole.numLines; i++)
        {
            Assert.That(a.getLineText(i), Is.EqualTo(whole.getLineText(i)), $"{at} line {i}");
            Assert.That(a.getLineOffset(i), Is.EqualTo(whole.getLineOffset(i)), $"{at} line {i}");
            Assert.That(a.getLineLength(i), Is.EqualTo(whole.getLineLength(i)), $"{at} line {i}");
            var (ma, mw) = (a.getLineMetrics(i), whole.getLineMetrics(i));
            Assert.That((ma.width, ma.height, ma.ascent, ma.descent, ma.x), Is.EqualTo((mw.width, mw.height, mw.ascent, mw.descent, mw.x)), $"{at} metrics {i}");
        }
        for (int c = 0; c < whole.text.Length; c++)
        {
            var (ra, rw) = (a.getCharBoundaries(c), whole.getCharBoundaries(c));
            Assert.That((ra.x, ra.y, ra.width, ra.height), Is.EqualTo((rw.x, rw.y, rw.width, rw.height)), $"{at} char {c}");
            Assert.That(a.getLineIndexOfChar(c), Is.EqualTo(whole.getLineIndexOfChar(c)), $"{at} line of char {c}");
        }
        Assert.That(a.textHeight, Is.EqualTo(whole.textHeight), at);
        Assert.That(a.maxScrollV, Is.EqualTo(whole.maxScrollV), at);
        Assert.That(a.bottomScrollV, Is.EqualTo(whole.bottomScrollV), at);
        // both ends of the scroll range, then back where the field was
        int scroll = a.scrollV;
        a.scrollV = a.maxScrollV; whole.scrollV = whole.maxScrollV;
        Assert.That((a.scrollV, a.bottomScrollV), Is.EqualTo((whole.scrollV, whole.bottomScrollV)), $"{at} scrolled to the end");
        a.scrollV = 1; whole.scrollV = 1;
        Assert.That((a.scrollV, a.bottomScrollV), Is.EqualTo((whole.scrollV, whole.bottomScrollV)), $"{at} scrolled to the top");
        a.scrollV = scroll;
    }

    /// <summary>htmlText set after appends (not appended: the same text and more, with earlier chars in another size or
    /// other image sizes) lays the field out as a new field would.</summary>
    [Test]
    public void HtmlSetAfterAppendsLaysOutTheNewHtml()
    {
        var (a, _) = Field();
        string html = Line(0);
        a.htmlText = html;
        for (int i = 1; i < 8; i++) { a.AppendHtml("<br>" + Line(i)); html += "<br>" + Line(i); _ = a.numLines; _ = a.textHeight; }
        string bigger = "<font size='24'>" + html + "</font><br>tail words here";
        a.htmlText = bigger;
        Same(a, bigger, "set in a bigger size");
        string images = html.Replace("<img src='icon'/>", "<img src='icon' width='60' height='30'/>") + "<br>tail";
        a.htmlText = images;
        Same(a, images, "set with other image sizes");
    }

    /// <summary>A log trimmed at the front (htmlText set to its later lines) and appended to again.</summary>
    [Test]
    public void FrontTrimThenAppendsMatchTheWholeHtml()
    {
        var (a, _) = Field();
        var lines = Enumerable.Range(0, 20).Select(i => (i == 0 ? "" : "<br>") + Line(i)).ToList();
        a.htmlText = string.Concat(lines.Take(10));
        _ = a.numLines; _ = a.textHeight;
        string trimmed = string.Concat(lines.Skip(3).Take(7))[4..];
        a.htmlText = trimmed;
        Same(a, trimmed, "trimmed");
        for (int i = 10; i < 20; i++) { a.AppendHtml(lines[i]); trimmed += lines[i]; Same(a, trimmed, $"append {i} after the trim"); }
    }

    /// <summary>appendText into a field with a selection keeps the selection and lays out as the whole text.</summary>
    [Test]
    public void AppendTextKeepsTheSelectionAndTheLines()
    {
        var (a, _) = Field();
        a.text = "first words of a plain paragraph";
        _ = a.numLines;
        a.setSelection(3, 9);
        for (int i = 0; i < 12; i++) { a.appendText($" word{i} more"); _ = a.numLines; }
        var (w, _) = Field();
        w.text = a.text;
        w.setSelection(3, 9);
        Assert.That(a.numLines, Is.EqualTo(w.numLines));
        for (int i = 0; i < w.numLines; i++) Assert.That(a.getLineText(i), Is.EqualTo(w.getLineText(i)), $"line {i}");
        Assert.That((a.selectionBeginIndex, a.selectionEndIndex, a.caretIndex), Is.EqualTo((w.selectionBeginIndex, w.selectionEndIndex, w.caretIndex)));
        Assert.That(a.textHeight, Is.EqualTo(w.textHeight));
    }

    /// <summary>Typing at the end of one paragraph (each append continues it) keeps the paragraph's layout once, not every
    /// prefix of it: 300 one-char appends kept 301 paragraphs (45k chars of keys) when the continued one stayed kept.</summary>
    [Test]
    public void TypingIntoOneParagraphKeepsOneLaidParagraph()
    {
        var (a, _) = Field();
        a.text = "x";
        _ = a.numLines;
        for (int i = 0; i < 300; i++) { a.appendText(i % 6 == 5 ? " " : "w"); _ = a.numLines; }
        Assert.That(a.KeptParagraphs, Is.LessThanOrEqualTo(2));
        var (w, _) = Field();
        w.text = a.text;
        Assert.That(a.numLines, Is.EqualTo(w.numLines));
        for (int i = 0; i < w.numLines; i++) Assert.That(a.getLineText(i), Is.EqualTo(w.getLineText(i)), $"line {i}");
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
