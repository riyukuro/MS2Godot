using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The files of our own texts (translations/*.resx, docs/translations.md). They come from translators, so every fault is
/// told with the language and the key. A text that is not translated is no fault: its English shows. One a language already had
/// (translations/kept.tsv) may not go again.</summary>
public class OwnTextFilesTests
{
    sealed record Entry(string Key, string Text, string Note, string Flags);

    static string Root([System.Runtime.CompilerServices.CallerFilePath] string path = null) => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, "..", ".."));
    static string FileOf(string language) => Path.Combine(Root(), "translations", language + ".resx");
    static readonly string[] Translated = OwnTexts.Languages.Select(l => l.File).Where(f => f != "en").ToArray();

    static List<Entry> Parse(string xml) => XDocument.Parse(xml, LoadOptions.PreserveWhitespace).Root!.Elements("data")
        .Select(d => new Entry((string)d.Attribute("name"), (string)d.Element("value") ?? "", (string)d.Element("comment") ?? "", (string)d.Attribute("weblate-flags") ?? "")).ToList();

    static readonly Lazy<List<Entry>> english = new(() => Parse(File.ReadAllText(FileOf("en"))));

    // ---- the checks ----

    static readonly Regex place = new(@"\{[^{}]*\}?|\}"), tag = new(@"<[^<>]*>?"), fontTag = new(@"^</?(?:font|img)(?: [a-z]+='[^'<>]*')* ?>$", RegexOptions.IgnoreCase);
    static string Same(IEnumerable<string> parts) => string.Join(" ", parts.Order(StringComparer.Ordinal));
    static string Places(string text) => Same(place.Matches(text).Select(m => m.Value));
    static string Tags(string text) => Same(tag.Matches(text).Select(m => m.Value.ToLowerInvariant()));
    static string Told(string list) => list.Length == 0 ? "none" : list;

    /// <summary>How wide a text is, in letters: one of Korean, Japanese or Chinese takes the room of two.</summary>
    static int Letters(string text) => text.EnumerateRunes().Sum(r => r.Value is >= 0x1100 and <= 0x115f or >= 0x2e80 and <= 0xa4cf or >= 0xac00 and <= 0xd7a3 or >= 0xf900 and <= 0xfaff or >= 0xff00 and <= 0xff60 ? 2 : 1);

    /// <summary>What is wrong with a text by itself.</summary>
    static IEnumerable<string> Faults(string text, string flags)
    {
        if (text.FirstOrDefault(c => c != '\n' && char.GetUnicodeCategory(c) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.PrivateUse) is var odd and not '\0')
            yield return $"has the invisible character U+{(int)odd:X4}";
        if (text.FirstOrDefault(c => c is not (' ' or '\u00a0' or '\u3000') && char.GetUnicodeCategory(c) == UnicodeCategory.SpaceSeparator) is var space and not '\0')
            yield return $"has the special space U+{(int)space:X4}, which the fonts may lack";
        if (text.Contains('\\')) yield return "has a backslash; a line break is a real one, not \\n";
        foreach (Match m in tag.Matches(text)) if (!fontTag.IsMatch(m.Value)) yield return $"has the markup {m.Value}; only <font ...>, <img ...> and their ends are read";
        if (Regex.Match(flags, @"max-length:(\d+)") is { Success: true } limit && Letters(text) is var letters && letters > int.Parse(limit.Groups[1].Value, CultureInfo.InvariantCulture))
            yield return $"is {letters} letters long, and there is room for {limit.Groups[1].Value} (a Korean, Japanese or Chinese letter counts as two)";
    }

    static bool InItsLetters(string language, string text) => language switch
    {
        "ko" => GameStrings.IsKorean(text), "ja" or "zh_Hans" => text.Any(c => c is >= '\u3040' and <= '\u9fff'), _ => true,
    };

    /// <summary>Everything wrong with the file of one language, a line each.</summary>
    static List<string> Problems(string language, IReadOnlyList<Entry> source, IReadOnlyList<Entry> rows, IEnumerable<string> kept)
    {
        var problems = new List<string>();
        void Say(string key, string what) => problems.Add($"{language}: {key} {what}");
        var byKey = source.ToDictionary(e => e.Key);
        foreach (var twice in rows.GroupBy(r => r.Key).Where(g => g.Count() > 1)) Say(twice.Key, "stands there more than once");
        foreach (var row in rows)
        {
            if (!byKey.TryGetValue(row.Key, out var ours)) { Say(row.Key, "is not a key of the English file"); continue; }
            if (row.Text.Length == 0) continue;
            foreach (string fault in Faults(row.Text, ours.Flags)) Say(row.Key, fault);
            if (Places(row.Text) != Places(ours.Text)) Say(row.Key, $"has the placeholders {Told(Places(row.Text))}; the English text has {Told(Places(ours.Text))}");
            if (Tags(row.Text) != Tags(ours.Text)) Say(row.Key, $"has the markup {Told(Tags(row.Text))}; the English text has {Told(Tags(ours.Text))}");
            int lines = row.Text.Count(c => c == '\n'), wanted = ours.Text.Count(c => c == '\n');
            // a field of the game that does not wrap is broken where the words of the language need it (OwnTextFieldFitTests measures them)
            if (lines != wanted && !ours.Flags.Split(", ").Contains("ignore-newline-count")) Say(row.Key, $"has {lines} line breaks; the English text has {wanted}");
            // a word can be the same in two languages, and an abbreviation is one everywhere (BGM); a sentence is one that was not translated
            if (row.Text == ours.Text ? ours.Text.Count(c => c == ' ') > 2 : row.Text.Any(char.IsLower) && !InItsLetters(language, row.Text)) Say(row.Key, "is not in the language; leave it empty until it is translated");
        }
        var there = rows.Where(r => r.Text.Length > 0).Select(r => r.Key).ToHashSet();
        foreach (string key in kept.Where(k => byKey.ContainsKey(k) && !there.Contains(k))) Say(key, "had a text before and has none now (translations/kept.tsv)");
        return problems;
    }

    /// <summary>The keys a language had a text for when the record was last written (tools/texts/kept.py).</summary>
    static IEnumerable<string> Kept(string language) => File.ReadLines(Path.Combine(Root(), "translations", "kept.tsv"))
        .Select(l => l.Split('\t')).Where(c => c.Length == 2 && c[1].Split(' ').Contains(language)).Select(c => c[0]);

    // ---- the files ----

    [TestCaseSource(nameof(Translated))]
    public void TheTextsOfALanguageFitTheEnglishOnes(string language) =>
        Assert.That(Problems(language, english.Value, Parse(File.ReadAllText(FileOf(language))), Kept(language)), Is.Empty);

    [Test]
    public void EveryEnglishTextIsWholeAndHasANoteForTranslators()
    {
        Assert.That(english.Value.GroupBy(e => e.Key).Where(g => g.Count() > 1).Select(g => g.Key), Is.Empty, "a key stands there once");
        Assert.That(english.Value.Where(e => e.Text.Length == 0).Select(e => $"en: {e.Key} has no text"), Is.Empty);
        Assert.That(english.Value.Where(e => e.Note.Length == 0).Select(e => $"en: {e.Key} has no note to translators (comment)"), Is.Empty);
        Assert.That(english.Value.Where(e => e.Text.Contains('{') != e.Flags.Split(',').Contains("c-sharp-format")).Select(e => $"en: {e.Key}: the flag c-sharp-format belongs to the texts with a placeholder"), Is.Empty);
        Assert.That(english.Value.SelectMany(e => Faults(e.Text, e.Flags).Select(f => $"en: {e.Key} {f}")), Is.Empty);
    }

    [Test]
    public void TheFilesOfTheTreeAreTheOnesTheGameReads()
    {
        foreach (var (file, folder) in OwnTexts.Languages)
            Assert.That(OwnTexts.Of(folder).Concat(folder == "en" ? OwnTexts.EnglishCommon : OwnTexts.CommonOf(folder)).ToDictionary(e => e.Key, e => e.Value), Is.EqualTo(Parse(File.ReadAllText(FileOf(file))).Where(e => e.Text.Length > 0).ToDictionary(e => e.Key, e => e.Text)), file);
        Assert.That(OwnTexts.Of("it"), Is.Null, "a language the game has no folder for");
        Assert.That(OwnTexts.Of(null), Is.Null);
    }

    /// <summary>A key put together in the code ends in _ there: then at least one key starts with it.</summary>
    [Test]
    public void EveryKeyOfOursTheCodeNamesIsInTheEnglishFile()
    {
        var keys = OwnTexts.English.Keys.ToHashSet();
        var missing = new SortedSet<string>(StringComparer.Ordinal);
        int named = 0;
        // read side by side: thousands of files, and only a few name a key
        var naming = new[] { "src", "game" }.SelectMany(folder => CodeUnder(Path.Combine(Root(), folder)))
            .Where(file => Path.GetFileName(file) is not ("GameStrings.cs" or "OwnDialogText.cs" or "OwnKoreanText.cs" or "OwnChineseText.cs" or "OwnPhoneText.cs" or "OwnWordsText.cs" or "OwnGermanText.cs" or "OwnFrenchText.cs" or "OwnSpanishText.cs" or "OwnPortugueseText.cs" or "OwnJapaneseText.cs"))   // the lists the files were written from
            .AsParallel().WithDegreeOfParallelism(8)
            .Select(file => (Name: Path.GetFileName(file), Code: File.ReadAllText(file))).Where(f => f.Code.Contains("s_ms2godot_", StringComparison.Ordinal)).ToList();
        foreach (var (name, code) in naming)
            foreach (Match m in Regex.Matches(code, "\"\\$?(s_ms2godot_[a-z0-9_]+)"))
            {
                named++;
                string key = "$" + m.Groups[1].Value;
                if (key.EndsWith('_') ? !keys.Any(k => k.StartsWith(key, StringComparison.Ordinal)) : !keys.Contains(key)) missing.Add($"en: {key} is missing, and {name} asks for it");
            }
        Assert.That(named, Is.GreaterThan(50));
        Assert.That(missing, Is.Empty);
    }

    /// <summary>The C# files below a folder, without what a build or the editor puts there.</summary>
    static IEnumerable<string> CodeUnder(string folder) => Directory.EnumerateFiles(folder, "*.cs").Concat(Directory.EnumerateDirectories(folder)
        .Where(d => Path.GetFileName(d) is not ("obj" or "bin") && !Path.GetFileName(d).StartsWith('.')).SelectMany(CodeUnder));

    // ---- the reader and the checks themselves ----

    static string Resx(string rows) => $"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<root>\n  <resheader name=\"version\">\n    <value>2.0</value>\n  </resheader>\n{rows}\n</root>";
    static string Row(string key, string text, string more = "", string flags = "") => $"  <data name=\"{key}\" xml:space=\"preserve\"{flags}>\n    <value>{text}</value>{more}\n  </data>\n";

    [Test]
    public void AFileIsReadAsATranslatorsToolWritesIt()
    {
        // Windows line ends, a note copied beside a text, a text left empty, one taken away whole, notes of an XML editor
        string file = Resx("  <!-- a note -->\n" + Row("$a", "one\ntwo &lt;font&gt; &amp; \"three\"", "\n    <comment>note</comment>", " weblate-flags=\"max-length:9\"")
            + Row("$b", "") + "  <data name=\"$c\" xml:space=\"preserve\">\n    <comment>note</comment>\n  </data>\n  <data name=\"$d\">\n    <value />\n  </data>\n" + Row("$e", "last")).Replace("\n", "\r\n");
        var rows = OwnTexts.Read(new MemoryStream(Encoding.UTF8.GetBytes(file)));
        Assert.That(rows, Is.EqualTo(new Dictionary<string, string> { ["$a"] = "one\ntwo <font> & \"three\"", ["$e"] = "last" }));
    }

    [TestCase("Hallo {0}\nzwei", null)]
    [TestCase("", null)]
    [TestCase("Hallo\nzwei", "de: $a has the placeholders none; the English text has {0}")]
    [TestCase("Hallo {1}\nzwei", "de: $a has the placeholders {1}; the English text has {0}")]
    [TestCase("Hallo {0\nzwei", "de: $a has the placeholders {0\nzwei; the English text has {0}")]
    [TestCase("Hallo {0} zwei", "de: $a has 0 line breaks; the English text has 1")]
    [TestCase("Hallo {0}\\nzwei\n", "de: $a has a backslash; a line break is a real one, not \\n")]
    [TestCase("{0}\nHallo\u200b", "de: $a has the invisible character U+200B")]
    [TestCase("{0}\nHallo\u202f!", "de: $a has the special space U+202F, which the fonts may lack")]
    [TestCase("{0}\nviel zu lang f\u00fcr hier", "de: $a is 25 letters long, and there is room for 16 (a Korean, Japanese or Chinese letter counts as two)")]
    [TestCase("{0}\n\u6211\u4eec\u7684\u6e38\u620f\u754c", null)]
    [TestCase("{0}\n\u6211\u4eec\u7684\u6e38\u620f\u754c\u9762", "de: $a is 18 letters long, and there is room for 16 (a Korean, Japanese or Chinese letter counts as two)")]
    public void AFaultOfATextNamesTheLanguageAndTheKey(string text, string problem)
    {
        var source = new List<Entry> { new("$a", "Hello {0}\ntwo", "note", "c-sharp-format, max-length:16") };
        Assert.That(Problems("de", source, [new("$a", text, "", "")], []), problem == null ? Is.Empty : Does.Contain(problem));
    }

    [Test]
    public void OnlyTheMarkupOfTheEnglishTextIsAllowed()
    {
        var source = new List<Entry> { new("$a", "one <font color='#ec686e'>two</font>", "note", "") };
        List<string> Of(string text) => Problems("de", source, [new("$a", text, "", "")], []);
        Assert.That(Of("<FONT color='#ec686e'>zwei</FONT> eins"), Is.Empty, "another order of the words");
        Assert.That(Of("eins zwei"), Is.EqualTo(new[] { "de: $a has the markup none; the English text has </font> <font color='#ec686e'>" }));
        Assert.That(Of("eins <font color='#ec686e'>zwei"), Has.Count.EqualTo(1), "a tag left open");
        Assert.That(Of("<img src='x'/><font color='#ec686e'>zwei</font>"), Does.Contain("de: $a has the markup <img src='x'/>; only <font ...>, <img ...> and their ends are read"));
        Assert.That(Of("eins < <font color='#ec686e'>zwei</font>"), Is.Not.Empty, "a sign that opens no tag");
    }

    [Test]
    public void ACopyOfTheEnglishIsToldAndAFlagFreesTheLineBreaks()
    {
        var source = new List<Entry> { new("$a", "Drag it to the bag", "note", ""), new("$b", "BGM", "note", ""), new("$c", "one\ntwo", "note", "ignore-newline-count, max-length:9") };
        Assert.That(Problems("de", source, [new("$a", "Drag it to the bag", "", ""), new("$b", "BGM", "", ""), new("$c", "eins", "", "")], []),
            Is.EqualTo(new[] { "de: $a is not in the language; leave it empty until it is translated" }));
        Assert.That(Problems("ko", source, [new("$a", "Drag it", "", ""), new("$b", "BGM", "", "")], []), Has.Count.EqualTo(1), "no Korean letter");
    }

    [Test]
    public void ATextALanguageHadMayNotGoAndAKeyNobodyKnowsIsTold()
    {
        var source = new List<Entry> { new("$a", "one", "note", ""), new("$b", "two", "note", "") };
        Assert.That(Problems("fr", source, [new("$a", "un", "", "")], ["$a"]), Is.Empty, "a text that was never translated is no fault");
        Assert.That(Problems("fr", source, [new("$a", "un", "", "")], ["$a", "$b"]), Is.EqualTo(new[] { "fr: $b had a text before and has none now (translations/kept.tsv)" }));
        Assert.That(Problems("fr", source, [new("$a", "", "", "")], ["$a"]), Has.Count.EqualTo(1), "nor become empty");
        Assert.That(Problems("fr", source, [new("$a", "un", "", ""), new("$x", "?", "", ""), new("$a", "un", "", "")], ["$gone"]),
            Is.EqualTo(new[] { "fr: $a stands there more than once", "fr: $x is not a key of the English file" }));
    }
}
