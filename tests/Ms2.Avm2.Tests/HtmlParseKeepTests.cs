using System.Text;
using System.Text.Json.Nodes;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// The AS3 tooltips build a new tooltip and set the same htmlText on its new fields on each rollOver. An html set a second
/// time is kept parsed: a field set from the kept parse reads back as one that parsed it (text, htmlText, lines, formats,
/// appendHtml), and the set no longer makes the per-char formats.
/// </summary>
public class HtmlParseKeepTests
{
    static string Tooltip(int salt)
    {
        var sb = new StringBuilder();
        for (int i = 0; sb.Length < 1500; i++)
            sb.Append("<textformat leading='2' indent='0' blockindent='4' leftmargin='1' rightmargin='1' tabstops='20,40'>")
              .Append("<p align='left'><font color='#ffd200' size='12'>Line ").Append(i + salt).Append("</font> ")
              .Append("<a href='event:item").Append(i).Append("'><b>link</b></a> <font color=\"#ff5ad35f\">grade</font> ")
              .Append("<img src='icon' width='12' height='12' vspace='1' hspace='2' id='i").Append(i).Append("'></p></textformat>");
        return sb.ToString();
    }

    static readonly string[] Htmls =
    {
        Tooltip(0),
        "<p align='center'><font size='14' color='#ffffff'><b>Skill</b></font></p>",
        "<font color='#ff0000'>red</font> and plain<br>second line",
        "plain text with no markup",
        "<p>one</p><p>two</p>",
    };

    static (Runtime rt, Player p) Empty()
    {
        var rt = new Runtime();
        var layout = new JsonObject { ["movie"] = "t", ["stage"] = new JsonObject { ["width"] = 800, ["height"] = 600 }, ["symbols"] = new JsonObject(), ["root"] = new JsonObject() };
        var p = new Player(rt, layout);
        Runtime.Current = rt;
        return (rt, p);
    }

    static AsTextField Field(Runtime rt, Player p, bool multiline)
    {
        var tf = (AsTextField)rt.GetClass("flash.text.TextField").Construct();
        tf.multiline = multiline; tf.wordWrap = true; tf.width = 300; tf.height = 400;
        p.Stage.addChild(tf);
        return tf;
    }

    /// <summary>What a field set to <paramref name="html"/> reads back: text, htmlText, lines, each char's color and bold,
    /// then the same after an appendHtml.</summary>
    static string Read(Runtime rt, Player p, string html, bool multiline)
    {
        var tf = Field(rt, p, multiline);
        tf.htmlText = html;
        var sb = new StringBuilder();
        void Dump()
        {
            sb.Append(tf.text).Append('|').Append(tf.htmlText).Append('|').Append(tf.numLines).Append('|');
            for (int i = 0; i < tf.numLines; i++) sb.Append(tf.getLineText(i)).Append('/');
            for (int i = 0; i < tf.text.Length; i++) { var f = tf.getTextFormat(i, i + 1); sb.Append(f.color).Append(f.bold).Append(f.size).Append(f.align).Append(','); }
            sb.Append('\n');
        }
        Dump();
        tf.AppendHtml("<font color='#00ff00'>more</font>");
        Dump();
        p.Stage.removeChild(tf);
        return sb.ToString();
    }

    [Test]
    public void AKeptParseReadsBackAsAParsedOne()
    {
        var (rt, p) = Empty();
        foreach (bool multiline in new[] { true, false })
            foreach (var html in Htmls)
            {
                string parsed;
                AsTextField.ParsedHtml.Off = true;
                try { parsed = Read(rt, p, html, multiline); }
                finally { AsTextField.ParsedHtml.Off = false; }
                // the first set is remembered, the second kept, the third and fourth set from the kept parse
                for (int k = 0; k < 4; k++)
                    Assert.That(Read(rt, p, html, multiline), Is.EqualTo(parsed), $"set {k + 1}, multiline {multiline}: {html[..Math.Min(40, html.Length)]}");
            }
        Assert.That(rt.Errors, Is.Empty);
    }

    [Test]
    public void ASetFromTheKeptParseMakesNoFormats()
    {
        var (rt, p) = Empty();
        string html = Tooltip(7);
        long Set(bool off)
        {
            var tf = Field(rt, p, true);
            AsTextField.ParsedHtml.Off = off;
            try
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                tf.htmlText = html;
                return GC.GetAllocatedBytesForCurrentThread() - before;
            }
            finally { AsTextField.ParsedHtml.Off = false; p.Stage.removeChild(tf); }
        }
        Set(false); Set(false);     // remembered, then kept
        long parsed = Alloc.Least(() => Set(true)), kept = Alloc.Least(() => Set(false));
        TestContext.WriteLine($"htmlText set on a new field ({html.Length} chars): parsed {parsed} B, kept {kept} B");
        Assert.That(rt.Errors, Is.Empty);
        // the formats alone are 40 B per char of the text
        Assert.That(parsed - kept, Is.GreaterThan(40L * 300));
    }

    [Test]
    public void ParagraphOnlySetTextFormatDoesNotReadStaleHtmlText()
    {
        var (rt, p) = Empty();
        const string html = "<font color='#ff0000'>hello</font>";
        var w1 = Field(rt, p, true); w1.htmlText = html;
        var w2 = Field(rt, p, true); w2.htmlText = html;

        var baseline = Field(rt, p, true);
        baseline.htmlText = html;
        _ = baseline.htmlText;

        var edited = Field(rt, p, true);
        edited.htmlText = html;
        var center = (AsTextFormat)rt.GetClass("flash.text.TextFormat").Construct();
        center.align = "center";
        edited.setTextFormat(center, 0, edited.text.Length);
        Assert.That(edited.htmlText, Does.Contain("ALIGN=\"CENTER\""));
        Assert.That(edited.RenderHtml, Does.Contain("ALIGN=\"CENTER\""));
    }

    [Test]
    public void ParagraphOnlySetTextFormatDoesNotPoisonSharedParsedHtml()
    {
        var (rt, p) = Empty();
        const string html = "<font color='#00ff00'>world</font>";
        var x1 = Field(rt, p, true); x1.htmlText = html;
        var x2 = Field(rt, p, true); x2.htmlText = html;

        var mutator = Field(rt, p, true);
        mutator.htmlText = html;
        var center = (AsTextFormat)rt.GetClass("flash.text.TextFormat").Construct();
        center.align = "center";
        mutator.setTextFormat(center, 0, mutator.text.Length);
        Assert.That(mutator.htmlText, Does.Contain("ALIGN=\"CENTER\""));

        var victim = Field(rt, p, true);
        victim.htmlText = html;
        Assert.That(victim.htmlText, Does.Contain("ALIGN=\"LEFT\"").And.Not.Contain("ALIGN=\"CENTER\""));
    }

    static string FullRead(AsTextField tf)
    {
        var sb = new StringBuilder();
        sb.Append(tf.text).Append('|').Append(tf.htmlText).Append('|').Append(tf.RenderHtml ?? "<null>").Append('|');
        for (int i = 0; i < tf.text.Length; i++)
        {
            var f = tf.getTextFormat(i, i + 1);
            sb.Append(f.color).Append('/').Append(f.size).Append('/').Append(f.bold).Append('/').Append(f.italic)
              .Append('/').Append(f.underline).Append('/').Append(f.align).Append('/').Append(f.leftMargin).Append(',');
        }
        return sb.ToString();
    }

    static void AssertMutationMatchesParsed(string html, Action<Runtime, AsTextField> mutate, string label)
    {
        var (rt, p) = Empty();
        string baseline, expected;
        AsTextField.ParsedHtml.Off = true;
        try
        {
            var b = Field(rt, p, true);
            b.htmlText = html;
            baseline = FullRead(b);
            p.Stage.removeChild(b);

            var e = Field(rt, p, true);
            e.htmlText = html;
            mutate(rt, e);
            expected = FullRead(e);
            p.Stage.removeChild(e);
        }
        finally { AsTextField.ParsedHtml.Off = false; }

        // warm the keep (seen -> kept) and also populate Built on an unedited field
        for (int i = 0; i < 3; i++)
        {
            var w = Field(rt, p, true);
            w.htmlText = html;
            if (i == 2) _ = w.htmlText;
            p.Stage.removeChild(w);
        }

        // mutate a kept-parse field and verify read-back matches the uncached parse
        var kept = Field(rt, p, true);
        kept.htmlText = html;
        mutate(rt, kept);
        Assert.That(FullRead(kept), Is.EqualTo(expected), label);
        p.Stage.removeChild(kept);

        // verify the shared kept parse was not poisoned for subsequent unedited fields
        var victim = Field(rt, p, true);
        victim.htmlText = html;
        Assert.That(FullRead(victim), Is.EqualTo(baseline), $"{label}: victim read-back");
        p.Stage.removeChild(victim);
        Assert.That(rt.Errors, Is.Empty, label);
    }

    [Test]
    public void KeptParseMutationsReadBackAsParsed()
    {
        const string singlePara = "<font color='#ff0000' size='12'>hello world</font>";
        const string twoParas = "<p align='left'><font color='#ff0000'>first</font></p><p align='left'><font color='#00ff00'>second</font></p>";

        AssertMutationMatchesParsed(singlePara, (_, tf) => tf.appendText(" tail"), "appendText single para");
        AssertMutationMatchesParsed(twoParas, (_, tf) => tf.appendText(" end"), "appendText two paras");
        AssertMutationMatchesParsed(singlePara, (_, tf) => tf.replaceText(1, 5, "i"), "replaceText styled");
        AssertMutationMatchesParsed(twoParas, (_, tf) => tf.replaceText(2, 8, "X"), "replaceText across para break");
        AssertMutationMatchesParsed(singlePara, (rt, tf) =>
        {
            var fmt = (AsTextFormat)rt.GetClass("flash.text.TextFormat").Construct();
            fmt.color = Rt.Uint(0x0000ff);
            fmt.bold = true;
            tf.setTextFormat(fmt, 2, 7);
        }, "partial-range setTextFormat char-only");
        AssertMutationMatchesParsed(twoParas, (rt, tf) =>
        {
            var fmt = (AsTextFormat)rt.GetClass("flash.text.TextFormat").Construct();
            fmt.align = "right";
            fmt.leftMargin = Rt.Num(10);
            int secondStart = tf.text.IndexOf("second", StringComparison.Ordinal);
            tf.setTextFormat(fmt, secondStart, secondStart + 3);
        }, "partial-range setTextFormat paragraph-only (second para)");
        AssertMutationMatchesParsed(singlePara, (rt, tf) =>
        {
            var fmt = (AsTextFormat)rt.GetClass("flash.text.TextFormat").Construct();
            fmt.align = "center";
            tf.setTextFormat(fmt, 0, 5);
        }, "partial-range setTextFormat paragraph-only (single para)");
        AssertMutationMatchesParsed(singlePara, (_, tf) => tf.text = "plain replacement", "text setter after kept html");
    }

    [Test]
    public void ParsedHtmlEvictsWhenByteBudgetExceeded()
    {
        AsTextField.ParsedHtml.Clear();
        try
        {
            var (rt, p) = Empty();
            // each ~7400-char styled html costs ~325 KB (> 12 entries exceed the 4 MB budget, well under MaxEntries = 128)
            string Big(int i) => $"<font color='#ff0000'>{new string('a', 7350)}{i:D4}</font>";
            void SetTwice(string h)
            {
                for (int k = 0; k < 2; k++)
                {
                    var tf = Field(rt, p, true);
                    tf.htmlText = h;
                    p.Stage.removeChild(tf);
                }
            }

            string first = Big(0);
            SetTwice(first);
            Assert.That(AsTextField.ParsedHtml.Find(first, true), Is.Not.Null, "first entry should be kept after second set");
            int firstBudget = AsTextField.ParsedHtml.BudgetBytes;
            Assert.That(firstBudget, Is.GreaterThan(250_000));

            string last = first;
            int added = 1;
            while (added * firstBudget <= AsTextField.ParsedHtml.MaxBudgetBytes && added < AsTextField.ParsedHtml.MaxEntries)
            {
                last = Big(added++);
                SetTwice(last);
            }
            // one more entry pushes past MaxBudgetBytes and evicts the earlier entries
            last = Big(added);
            SetTwice(last);

            Assert.That(added, Is.LessThan(AsTextField.ParsedHtml.MaxEntries), "eviction must be triggered by byte budget, not MaxEntries");
            Assert.That(AsTextField.ParsedHtml.Find(first, true), Is.Null, "first entry should be evicted once byte budget is exceeded");
            Assert.That(AsTextField.ParsedHtml.Find(last, true), Is.Not.Null, "most recent entry should be kept after budget reset");
            Assert.That(AsTextField.ParsedHtml.BudgetBytes, Is.GreaterThan(0).And.LessThanOrEqualTo(AsTextField.ParsedHtml.MaxBudgetBytes));

            AsTextField.ParsedHtml.Clear();
            Assert.That(AsTextField.ParsedHtml.BudgetBytes, Is.EqualTo(0));
            Assert.That(AsTextField.ParsedHtml.Find(last, true), Is.Null);
            Assert.That(rt.Errors, Is.Empty);
        }
        finally { AsTextField.ParsedHtml.Clear(); }
    }
}
