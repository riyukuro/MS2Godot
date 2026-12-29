using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Options;
using Ms2.Formats.World;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The rows of ours in every language and at every text size, in both windows: no name is wider than its place or reaches the
/// list beside it, the lists between two lines stand in one column, and none ends past the page (needs MS2_DATA).</summary>
[DataFixture]
[NonParallelizable]   // the language and the text size are one for the program
public class OptionWidthTests
{
    [TearDown]
    public void English() => OwnWords.Tables = null;

    [Test, GameData]
    public void OurRowsFitInEveryLanguage([Values("en", "de", "es", "pt", "fr", "jp", "cn", "kr")] string language, [Values(100, 125, 150)] int percent)
    {
        var was = Accessibility.DrawnText.Percent;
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
                    double w = text.Length == 0 ? 0 : OptionFormTests.Width(p.H, text);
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
        finally { Accessibility.DrawnText.Percent = was; }
    }

    /// <summary>The monitors are named in full in their list, which is as wide as the resolution's above it: the original window cuts
    /// what is longer.</summary>
    [Test, GameData]
    public void TheMonitorsFitTheirList([Values("en", "de", "es", "pt", "fr", "jp", "cn", "kr")] string language)
    {
        var words = OwnTexts.Of(language);
        OwnWords.Tables = words.GetValueOrDefault;
        var p = OptionFormTests.Open(setup: h => { h.Words = words.GetValueOrDefault; h.Dialog.AddOwnPages(new GameOptionTests.MonitorStore()); });
        p.Show(p.Movie.Dialog.MovieIndex(6));
        double room = p.Row("m_monitor").Width - 34;      // less the arrow
        var texts = MonitorChoice.BuildRows([new(0, 3840, 2160, true), new(1, 3840, 2160, false)]).Select(r => r.Item1).Append(OwnWords.Of("{0} (Disconnected)", 3)).ToList();
        Assert.That(p.Row("m_monitor").Width, Is.EqualTo(p.Row("m_resolution").Width));
        Assert.That(texts.Where(t => OptionFormTests.Width(p.H, t) > room).Select(t => FormattableString.Invariant($"{t}: {OptionFormTests.Width(p.H, t):0} of {room:0}")), Is.Empty);
    }
}
