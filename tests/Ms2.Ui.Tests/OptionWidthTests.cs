using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Options;
using Ms2.Formats.World;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The rows of ours in every language and at every text size, in both windows: no name is wider than its place (at 100 %, larger letters
/// shrink into it) or reaches the list beside it, the lists between two lines stand in one column, and none ends past the page (needs MS2_DATA).</summary>
[DataFixture]
[NonParallelizable]   // the language and the text size are one for the program
public class OptionWidthTests
{
    [TearDown]
    public void English() => OwnWords.Tables = null;

    /// <summary>The button in the search field says the same in both forms of the window, in every language.</summary>
    [Test, GameData]
    public void TheSearchButtonSaysTheSameInBothForms([Values("en", "de", "es", "pt", "fr", "jp", "cn", "kr")] string language)
    {
        var words = OwnTexts.Of(language);
        OwnWords.Tables = words.GetValueOrDefault;
        var b = OptionWindowTests.Open(features: true);
        var button = b.P.H.Invoke(b.P.H.Entity, "getChildByName", "m_optionSearchGo");
        string movie = Rt.ToString(b.P.H.Get(b.P.H.Get(button, "_tooltipData"), "text")), ours = b.W.TipOf(new(OptionSpot.SearchGo));
        Assert.That(movie, Is.Not.Empty.And.EqualTo(OwnWords.Row(ours)));
    }

    [Test, GameData]
    public void OurRowsFitInEveryLanguage([Values("en", "de", "es", "pt", "fr", "jp", "cn", "kr")] string language, [Values(100, 125, 150)] int percent)
    {
        var (was, height, ascent) = (Accessibility.DrawnText.Percent, TextMeasure.HeightRatio, TextMeasure.AscentRatio);
        // without the heights of a font a line of larger letters is taken for too tall and measured as at 100 %
        (TextMeasure.HeightRatio, TextMeasure.AscentRatio) = (_ => 1.0, _ => 0.8);
        Accessibility.DrawnText.Percent = () => percent;
        try
        {
            var words = OwnTexts.Of(language);
            OwnWords.Tables = words.GetValueOrDefault;
            var p = OptionFormTests.Open(features: true, setup: h => h.Words = words.GetValueOrDefault);
            var wrong = new List<string>();
            int texts = 0, lists = 0;
            double Num(object o, string n) => Rt.ToNumber(p.H.Get(o, n));
            void Measure(string page)
            {
                double end = OptionRows.LineWidth + 1 + p.Form.Current.Rows.Where(c => c.Shown && c.Kind == OptionKind.Line).Select(c => c.X).DefaultIfEmpty(0).Max();
                double? column = null;
                foreach (var c in p.Form.Current.Rows.Where(c => c.Shown).OrderBy(c => c.Y))
                {
                    if (c.Kind == OptionKind.Line) column = null;
                    if (!c.Own) continue;
                    string text = p.Form.Read(c.Label) ?? "", what = $"{page} {c.Kind} {c.Name}{c.Owner?.Name} \"{text}\"";
                    // the words of a button or of a list's entry are drawn smaller when they do not fit
                    double room = c.Kind switch
                    {
                        OptionKind.Check => c.Width - 28,
                        OptionKind.Heading => c.Width,
                        _ => double.PositiveInfinity,
                    };
                    // larger letters are drawn smaller where they do not fit, down to their 100 % size
                    Accessibility.DrawnText.Percent = () => 100;
                    double w = text.Length == 0 ? 0 : OptionFormTests.Width(p.H, text);
                    Accessibility.DrawnText.Percent = () => percent;
                    if (w > room + .5) wrong.Add(FormattableString.Invariant($"{what}: {w:0} wide, room for {room:0}"));
                    texts++;
                    if (c.Kind != OptionKind.Drop) continue;
                    lists++;
                    if (column is { } x && Math.Abs(x - c.X) > .5) wrong.Add(FormattableString.Invariant($"{what}: at {c.X:0}, the list above it at {column:0}"));
                    column = c.X;
                    if (c.X + c.Width > end) wrong.Add(FormattableString.Invariant($"{what}: ends at {c.X + c.Width:0}, the page at {end:0}"));
                    if (p.Control(c.Name) is not { } list || p.Control(ExperimentalOptionPage.LabelName(c.Name)) is not { } label || !Rt.ToBoolean(p.H.Get(label, "visible"))) continue;
                    double ends = Num(label, "x") + Accessibility.DrawnText.Width(p.H, label), at = Num(list, "x");
                    if (ends > at) wrong.Add(FormattableString.Invariant($"{what}: in the original window to {ends:0}, its list from {at:0}"));
                    if (Math.Abs(at - c.X) > 6) wrong.Add(FormattableString.Invariant($"{what}: its list at {at:0} in the original window, at {c.X:0} in ours"));
                }
            }
            foreach (int tab in p.Tabs.Keys)
            {
                p.Show(tab);
                Measure($"page {tab}");
                if (p.Row("m_hdrOutput") is not { Shown: true, Enabled: true } hdr) continue;
                p.Form.Press(hdr);
                p.Movie.Movie.SetSelected("m_hdrOutput", true);
                p.Native.Dialog.Update();
                p.Settle();
                Measure($"page {tab} with HDR");
            }
            Assert.That(texts, Is.GreaterThan(100));
            Assert.That(lists, Is.GreaterThan(15));
            Assert.That(wrong, Is.Empty, string.Join("\n", wrong));
        }
        finally { (Accessibility.DrawnText.Percent, TextMeasure.HeightRatio, TextMeasure.AscentRatio) = (was, height, ascent); }
    }
}
