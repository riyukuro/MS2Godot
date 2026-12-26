using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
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

    static readonly Dictionary<string, string> Names = new()
    {
        ["en"] = "English", ["ko"] = "Korean", ["ja"] = "Japanese", ["zh_Hans"] = "Chinese", ["fr"] = "French", ["de"] = "German", ["pt_BR"] = "Portuguese", ["es"] = "Spanish",
    };
    /// <summary>A file with its language, as every fault names it.</summary>
    static string At(string language, string key = null) => $"{language}.resx ({Names.GetValueOrDefault(language, "no language of the game")}){(key == null ? "" : ", " + key)}:";

    /// <summary>The rows of a file, read under the game's own rules; what is wrong with the file itself goes to <paramref name="faults"/>.
    /// Null for a file that cannot be read.</summary>
    static List<Entry> ReadFile(string language, byte[] file, List<string> faults)
    {
        if (file == null) { faults.Add($"{At(language)} the file is not there"); return null; }
        XDocument xml;
        try { using var reader = XmlReader.Create(new MemoryStream(file), OwnTexts.Xml); xml = XDocument.Load(reader, LoadOptions.PreserveWhitespace); }
        catch (XmlException e)
        {
            string before = string.Join("\n", Encoding.UTF8.GetString(file).Split('\n').Take(e.LineNumber));
            string key = Regex.Matches(before, "<data name=\"([^\"]*)\"").LastOrDefault()?.Groups[1].Value;
            faults.Add($"{At(language, key)} {(Encoding.UTF8.GetString(file).Contains("<!DOCTYPE", StringComparison.OrdinalIgnoreCase) ? "the file has a DOCTYPE, which is not allowed; take that line out" : "the file cannot be read from here on. " + e.Message)}");
            return null;
        }
        var rows = new List<Entry>();
        foreach (var data in xml.Root!.Elements("data"))
        {
            string key = (string)data.Attribute("name");
            var values = data.Elements("value").ToList();
            if (string.IsNullOrEmpty(key)) { faults.Add($"{At(language)} a data element has no name; its text is \"{(string)values.FirstOrDefault()}\""); continue; }
            if (values.Count > 1) faults.Add($"{At(language, key)} has {values.Count} value elements");
            if (values.Any(v => v.HasElements)) faults.Add($"{At(language, key)} has a real XML element in its text; write its < as &lt;");
            rows.Add(new(key, (string)values.FirstOrDefault() ?? "", (string)data.Element("comment") ?? "", (string)data.Attribute("weblate-flags") ?? ""));
        }
        return rows;
    }

    /// <summary>Fails with every fault, a line each: a collection in an assertion is cut after ten.</summary>
    static void None(IEnumerable<string> faults, string what = "What is wrong with the texts (docs/translations.md)")
    {
        var all = faults.ToList();
        if (all.Count > 0) Assert.Fail($"{what}:\n{string.Join("\n", all)}");
    }

    static byte[] Bytes(string language) => File.Exists(FileOf(language)) ? File.ReadAllBytes(FileOf(language)) : null;

    static readonly Lazy<(List<Entry> Rows, List<string> Faults)> english = new(() => { var faults = new List<string>(); return (ReadFile("en", Bytes("en"), faults) ?? new(), faults); });

    // ---- the checks ----

    static readonly Regex place = new(@"\{[^{}]*\}?|\}"), tag = new(@"<[^<>]*>?"), fontTag = new(@"^</?(?:font|img)(?: [a-z]+='[^'<>]*')* ?>$", RegexOptions.IgnoreCase), sign = new("&(?:[a-z]+|#[0-9]+|#x[0-9a-f]+);", RegexOptions.IgnoreCase);
    static string Same(IEnumerable<string> parts) => string.Join(" ", parts.Order(StringComparer.Ordinal));
    static string Places(string text) => Same(place.Matches(text).Select(m => m.Value));
    static string Tags(string text) => Same(tag.Matches(text).Select(m => m.Value.ToLowerInvariant()));
    static string Told(string list) => list.Length == 0 ? "none" : list;

    /// <summary>How wide a text is, in letters: one of Korean, Japanese or Chinese takes the room of two.</summary>
    static int Letters(string text) => text.EnumerateRunes().Sum(r => r.Value is >= 0x1100 and <= 0x115f or >= 0x2e80 and <= 0xa4cf or >= 0xac00 and <= 0xd7a3 or >= 0xf900 and <= 0xfaff or >= 0xff00 and <= 0xff60 ? 2 : 1);

    /// <summary>What is wrong with a text by itself.</summary>
    static IEnumerable<string> Faults(string text, string flags)
    {
        foreach (var rune in text.EnumerateRunes().Where(r => r.Value != '\n').Distinct())
            if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned)
                yield return $"has the invisible character U+{rune.Value:X4}";
            else if (rune.Value is '\ufffd') yield return "has U+FFFD, the sign for a letter that was lost";
        if (text.FirstOrDefault(c => c is not (' ' or '\u00a0' or '\u3000') && char.GetUnicodeCategory(c) == UnicodeCategory.SpaceSeparator) is var space and not '\0')
            yield return $"has the special space U+{(int)space:X4}, which the fonts may lack";
        if (text.Contains('\\')) yield return "has a backslash; a line break is a real one, not \\n";
        foreach (Match m in tag.Matches(text)) if (!fontTag.IsMatch(m.Value)) yield return $"has the markup {m.Value}; only <font ...>, <img ...> and their ends are read";
        int open = 0;
        foreach (Match m in tag.Matches(text).Where(m => m.Value.Contains("font", StringComparison.OrdinalIgnoreCase)))
            if ((open += m.Value.StartsWith("</", StringComparison.Ordinal) ? -1 : 1) < 0) { yield return "ends a <font> before it begins"; break; }
        if (open > 0) yield return "has a <font ...> without its </font>";
        if (Regex.Match(flags, @"max-length:(\d+)") is { Success: true } limit && Letters(text) is var letters && letters > int.Parse(limit.Groups[1].Value, CultureInfo.InvariantCulture))
            yield return $"is {letters} letters long, and there is room for {limit.Groups[1].Value} (a Korean, Japanese or Chinese letter counts as two)";
    }

    /// <summary>The first letter of a text that its language is not written in: a Greek or Cyrillic one that only looks like a Latin one,
    /// one written from right to left, a Korean one in a Chinese text.</summary>
    static Rune? Foreign(string language, string text, string source)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            int c = rune.Value;
            if (c < 0x250 || !Rune.IsLetter(rune) || source.Contains(rune.ToString(), StringComparison.Ordinal)) continue;
            bool han = c is >= 0x3400 and <= 0x9fff or 0x3005 or 0x3006, own = language switch
            {
                "ko" => c is >= 0x1100 and <= 0x11ff or >= 0x3130 and <= 0x318f or >= 0xac00 and <= 0xd7a3,
                "ja" => han || c is >= 0x3040 and <= 0x30ff, "zh_Hans" => han, _ => !Names.ContainsKey(language),
            };
            if (!own) return rune;
        }
        return null;
    }

    /// <summary>The longest a translation may be: a short word can take several, a sentence at most twice its room.</summary>
    static int Longest(string source) => Letters(source) * 2 + 20;

    static bool InItsLetters(string language, string text) => language switch
    {
        "ko" => GameStrings.IsKorean(text), "ja" or "zh_Hans" => text.Any(c => c is >= '\u3040' and <= '\u9fff'), _ => true,
    };

    /// <summary>Everything wrong with the file of one language, a line each.</summary>
    static List<string> Problems(string language, IReadOnlyList<Entry> source, byte[] file, IEnumerable<string> kept)
    {
        var problems = new List<string>();
        return ReadFile(language, file, problems) is { } rows ? [.. problems, .. Problems(language, source, rows, kept)] : problems;
    }

    static List<string> Problems(string language, IReadOnlyList<Entry> source, IReadOnlyList<Entry> rows, IEnumerable<string> kept)
    {
        var problems = new List<string>();
        void Say(string key, string what) => problems.Add($"{At(language, key)} {what}");
        var byKey = source.DistinctBy(e => e.Key).ToDictionary(e => e.Key);
        foreach (var twice in rows.GroupBy(r => r.Key).Where(g => g.Count() > 1)) Say(twice.Key, "stands there more than once");
        foreach (var row in rows)
        {
            if (!byKey.TryGetValue(row.Key, out var ours)) { Say(row.Key, "is not a key of the English file"); continue; }
            if (row.Text.Length == 0) continue;
            if (string.IsNullOrWhiteSpace(row.Text)) { Say(row.Key, "is only spaces; leave it empty until it is translated"); continue; }
            foreach (string fault in Faults(row.Text, ours.Flags)) Say(row.Key, fault);
            if (row.Text != row.Text.Trim() && ours.Text == ours.Text.Trim()) Say(row.Key, "begins or ends with a space or a line break");
            if (Letters(row.Text) > Longest(ours.Text)) Say(row.Key, $"is {Letters(row.Text)} letters long, more than twice the English text; no field has room for that");
            if (sign.Match(row.Text) is { Success: true } code && !sign.IsMatch(ours.Text)) Say(row.Key, $"has {code.Value} in the text; write the sign itself");
            if (Foreign(language, row.Text, ours.Text) is { } letter) Say(row.Key, $"has the letter {letter} (U+{letter.Value:X4}), which the language is not written with");
            if (Places(row.Text) != Places(ours.Text)) Say(row.Key, $"has the placeholders {Told(Places(row.Text))}; the English text has {Told(Places(ours.Text))}");
            if (Tags(row.Text) != Tags(ours.Text)) Say(row.Key, $"has the markup {Told(Tags(row.Text))}; the English text has {Told(Tags(ours.Text))}");
            int lines = row.Text.Count(c => c == '\n'), wanted = ours.Text.Count(c => c == '\n');
            // a field of the game that does not wrap is broken where the words of the language need it (OwnTextFieldFitTests measures them)
            if (lines != wanted && !ours.Flags.Split(',', StringSplitOptions.TrimEntries).Contains("ignore-newline-count")) Say(row.Key, $"has {lines} line break{(lines == 1 ? "" : "s")}; the English text has {wanted}");
            // a word can be the same in two languages, and an abbreviation is one everywhere (BGM); a sentence is one that was not translated
            if (row.Text == ours.Text ? ours.Text.Count(c => c == ' ') > 2 : row.Text.Any(char.IsLower) && !InItsLetters(language, row.Text)) Say(row.Key, "is not in the language; leave it empty until it is translated");
        }
        var there = rows.Where(r => !string.IsNullOrWhiteSpace(r.Text)).Select(r => r.Key).ToHashSet();
        foreach (string key in kept.Where(k => byKey.ContainsKey(k) && !there.Contains(k))) Say(key, "had a text before and has none now (translations/kept.tsv)");
        return problems;
    }

    /// <summary>The keys a language had a text for when the record was last written (tools/texts/kept.py).</summary>
    static IEnumerable<string> Kept(string language) => File.ReadLines(Path.Combine(Root(), "translations", "kept.tsv"))
        .Select(l => l.Split('\t')).Where(c => c.Length == 2 && c[1].Split(' ').Contains(language)).Select(c => c[0]);

    // ---- the files ----

    [TestCaseSource(nameof(Translated))]
    public void TheTextsOfALanguageFitTheEnglishOnes(string language) =>
        None(Problems(language, english.Value.Rows, Bytes(language), Kept(language)));

    /// <summary>A file of a language the game has no string folder for is built in and never read: told, no fault. A second file of a
    /// language the game has (pt-BR beside pt_BR) is one: its texts would be missed in the other.</summary>
    [Test]
    public void EveryFileIsOfALanguageOfTheGame()
    {
        var (faults, told) = Unread(Directory.EnumerateFiles(Path.Combine(Root(), "translations"), "*.resx").Select(f => (Path.GetFileNameWithoutExtension(f), File.ReadAllBytes(f))), english.Value.Rows);
        None(faults);
        if (told.Count > 0) Assert.Warn(string.Join("\n", told));
    }

    static (List<string> Faults, List<string> Told) Unread(IEnumerable<(string Name, byte[] File)> files, IReadOnlyList<Entry> source)
    {
        List<string> faults = [], told = [];
        foreach (var (name, file) in files.OrderBy(f => f.Name, StringComparer.Ordinal).Where(f => !Names.ContainsKey(f.Name)))
            if (Names.Keys.FirstOrDefault(n => n.Split('_')[0].Equals(name.Split('_', '-')[0], StringComparison.OrdinalIgnoreCase)) is { } read)
                faults.Add($"{name}.resx: the game reads {read}.resx for {Names[read]}, and no second file of it; move its texts there");
            else told.AddRange([$"{At(name)} built in and never read", .. Problems(name, source, file, [])]);
        return (faults, told);
    }

    [Test]
    public void EveryEnglishTextIsWholeAndHasANoteForTranslators()
    {
        None(english.Value.Faults);
        None(english.Value.Rows.GroupBy(e => e.Key).Where(g => g.Count() > 1).Select(g => $"{At("en", g.Key)} stands there more than once"));
        None(english.Value.Rows.Where(e => string.IsNullOrWhiteSpace(e.Text)).Select(e => $"{At("en", e.Key)} has no text"));
        None(english.Value.Rows.Where(e => e.Note.Length == 0).Select(e => $"{At("en", e.Key)} has no note to translators (comment)"));
        None(english.Value.Rows.Where(e => e.Text.Contains('{') != e.Flags.Split(',', StringSplitOptions.TrimEntries).Contains("c-sharp-format")).Select(e => $"{At("en", e.Key)} the flag c-sharp-format belongs to the texts with a placeholder"));
        None(english.Value.Rows.SelectMany(e => Faults(e.Text, e.Flags).Select(f => $"{At("en", e.Key)} {f}")));
    }

    [Test]
    public void TheFilesOfTheTreeAreTheOnesTheGameReads()
    {
        Assert.That(Names.Keys, Is.EquivalentTo(OwnTexts.Languages.Select(l => l.File)));
        foreach (var (file, folder) in OwnTexts.Languages)
        {
            if (file != "en" && Problems(file, english.Value.Rows, Bytes(file), Kept(file)).Count > 0) continue;   // told by the test of its texts
            Assert.That(OwnTexts.Of(folder).Concat(folder == "en" ? OwnTexts.EnglishCommon : OwnTexts.CommonOf(folder)).ToDictionary(e => e.Key, e => e.Value),
                Is.EqualTo((ReadFile(file, Bytes(file), []) ?? []).Where(e => !string.IsNullOrWhiteSpace(e.Text)).DistinctBy(e => e.Key).ToDictionary(e => e.Key, e => e.Text)), At(file) + " the game has other texts than the file");
        }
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
            .AsParallel().WithDegreeOfParallelism(8)
            .Select(file => (Name: Path.GetFileName(file), Code: File.ReadAllText(file))).Where(f => f.Code.Contains("s_ms2godot_", StringComparison.Ordinal)).ToList();
        foreach (var (name, code) in naming)
            foreach (Match m in Regex.Matches(code, "\"\\$?(s_ms2godot_[a-z0-9_]+)"))
            {
                named++;
                string key = "$" + m.Groups[1].Value;
                if (key.EndsWith('_') ? !keys.Any(k => k.StartsWith(key, StringComparison.Ordinal)) : !keys.Contains(key)) missing.Add($"{At("en", key)} is missing, and {name} asks for it");
            }
        Assert.That(named, Is.GreaterThan(50));
        None(missing);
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
    [TestCase("Hallo\nzwei", "de.resx (German), $a: has the placeholders none; the English text has {0}")]
    [TestCase("Hallo {1}\nzwei", "de.resx (German), $a: has the placeholders {1}; the English text has {0}")]
    [TestCase("Hallo {0\nzwei", "de.resx (German), $a: has the placeholders {0\nzwei; the English text has {0}")]
    [TestCase("Hallo {0} zwei", "de.resx (German), $a: has 0 line breaks; the English text has 1")]
    [TestCase("Hallo {0}\\nzwei\n", "de.resx (German), $a: has a backslash; a line break is a real one, not \\n")]
    [TestCase("{0}\nHallo\u200b", "de.resx (German), $a: has the invisible character U+200B")]
    [TestCase("{0}\nHallo\u202f!", "de.resx (German), $a: has the special space U+202F, which the fonts may lack")]
    [TestCase("{0} {0}\nzwei", "de.resx (German), $a: has the placeholders {0} {0}; the English text has {0}")]
    [TestCase("{0}\nzwei\u202e", "de.resx (German), $a: has the invisible character U+202E")]
    [TestCase("{0}\nzwei\U000E0041", "de.resx (German), $a: has the invisible character U+E0041")]
    [TestCase("{0}\n\u05d0\u05d1", "de.resx (German), $a: has the letter \u05d0 (U+05D0), which the language is not written with")]
    [TestCase("H\u0430llo {0}\nzwei", "de.resx (German), $a: has the letter \u0430 (U+0430), which the language is not written with")]
    [TestCase("Hallo {0} &nbsp;!\nzwei", "de.resx (German), $a: has &nbsp; in the text; write the sign itself")]
    [TestCase("{0} & du;\nzwei", null)]
    [TestCase("Hallo {0}\n&lt;b&gt;", "de.resx (German), $a: has &lt; in the text; write the sign itself")]
    [TestCase("Hallo {0}\nzwei\ndrei", "de.resx (German), $a: has 2 line breaks; the English text has 1")]
    [TestCase("Hallo {0}\nzwei ", "de.resx (German), $a: begins or ends with a space or a line break")]
    [TestCase(" \n ", "de.resx (German), $a: is only spaces; leave it empty until it is translated")]
    [TestCase("{0}\nviel zu lang f\u00fcr hier", "de.resx (German), $a: is 25 letters long, and there is room for 16 (a Korean, Japanese or Chinese letter counts as two)")]
    [TestCase("{0}\n\u6211\u4eec\u7684\u6e38\u620f\u754c", null, "zh_Hans")]
    [TestCase("{0}\n\u6211\u4eec\u7684\u6e38\u620f\u754c\u9762", "zh_Hans.resx (Chinese), $a: is 18 letters long, and there is room for 16 (a Korean, Japanese or Chinese letter counts as two)", "zh_Hans")]
    [TestCase("{0}\n\u6211\uac00", "zh_Hans.resx (Chinese), $a: has the letter \uac00 (U+AC00), which the language is not written with", "zh_Hans")]
    public void AFaultOfATextNamesTheLanguageAndTheKey(string text, string problem, string language = "de")
    {
        var source = new List<Entry> { new("$a", "Hello {0}\ntwo", "note", "c-sharp-format, max-length:16") };
        Assert.That(Problems(language, source, [new Entry("$a", text, "", "")], []), problem == null ? Is.Empty : Does.Contain(problem));
    }

    [Test]
    public void OnlyTheMarkupOfTheEnglishTextIsAllowed()
    {
        var source = new List<Entry> { new("$a", "one <font color='#ec686e'>two</font>", "note", "") };
        List<string> Of(string text) => Problems("de", source, [new Entry("$a", text, "", "")], []);
        Assert.That(Of("<FONT color='#ec686e'>zwei</FONT> eins"), Is.Empty, "another order of the words");
        Assert.That(Of("eins zwei"), Is.EqualTo(new[] { "de.resx (German), $a: has the markup none; the English text has </font> <font color='#ec686e'>" }));
        Assert.That(Of("eins <font color='#ec686e'>zwei"), Does.Contain("de.resx (German), $a: has a <font ...> without its </font>"));
        Assert.That(Of("eins</font> <font color='#ec686e'>zwei"), Is.EqualTo(new[] { "de.resx (German), $a: ends a <font> before it begins" }));
        Assert.That(Of("<img src='x'/><font color='#ec686e'>zwei</font>"), Does.Contain("de.resx (German), $a: has the markup <img src='x'/>; only <font ...>, <img ...> and their ends are read"));
        Assert.That(Of("eins < <font color='#ec686e'>zwei</font>"), Is.Not.Empty, "a sign that opens no tag");
    }

    [Test]
    public void ACopyOfTheEnglishIsToldAndAFlagFreesTheLineBreaks()
    {
        var source = new List<Entry> { new("$a", "Drag it to the bag", "note", ""), new("$b", "BGM", "note", ""), new("$c", "one\ntwo", "note", "ignore-newline-count, max-length:9") };
        Assert.That(Problems("de", source, [new Entry("$a", "Drag it to the bag", "", ""), new("$b", "BGM", "", ""), new("$c", "eins", "", "")], []),
            Is.EqualTo(new[] { "de.resx (German), $a: is not in the language; leave it empty until it is translated" }));
        Assert.That(Problems("ko", source, [new Entry("$a", "Drag it", "", ""), new("$b", "BGM", "", "")], []), Has.Count.EqualTo(1), "no Korean letter");
    }

    [Test]
    public void ATextALanguageHadMayNotGoAndAKeyNobodyKnowsIsTold()
    {
        var source = new List<Entry> { new("$a", "one", "note", ""), new("$b", "two", "note", "") };
        Assert.That(Problems("fr", source, [new Entry("$a", "un", "", "")], ["$a"]), Is.Empty, "a text that was never translated is no fault");
        Assert.That(Problems("fr", source, [new Entry("$a", "un", "", "")], ["$a", "$b"]), Is.EqualTo(new[] { "fr.resx (French), $b: had a text before and has none now (translations/kept.tsv)" }));
        Assert.That(Problems("fr", source, [new Entry("$a", "", "", "")], ["$a"]), Has.Count.EqualTo(1), "nor become empty");
        Assert.That(Problems("fr", source, [new Entry("$a", "un", "", ""), new("$x", "?", "", ""), new("$a", "un", "", "")], ["$gone"]),
            Is.EqualTo(new[] { "fr.resx (French), $a: stands there more than once", "fr.resx (French), $x: is not a key of the English file" }));
    }

    // ---- whole files, as they can come from a translator ----

    static readonly List<Entry> Two = [new("$a", "one {0}", "note", ""), new("$b", "two", "note", "")];

    static IEnumerable<TestCaseData> BrokenFiles()
    {
        TestCaseData Case(string name, byte[] file, string[] told, Dictionary<string, string> read) => new TestCaseData(file, told, read) { TestName = "ABrokenFileIsToldAndStopsNothing(" + name + ")" };
        byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);
        const string A = "de.resx (German), $a: ", B = "de.resx (German), $b: ", File = "de.resx (German): ", Cut = "the file cannot be read from here on.";
        string good = Row("$a", "eins {0}") + Row("$b", "zwei");
        Dictionary<string, string> both = new() { ["$a"] = "eins {0}", ["$b"] = "zwei" }, first = new() { ["$a"] = "eins {0}" }, none = new();
        yield return Case("good", Utf8(Resx(good)), [], both);
        yield return Case("not there", null, [File + "the file is not there"], none);
        yield return Case("empty", [], [File + Cut], none);
        yield return Case("no rows", Utf8("<root/>"), [A + "had a text before", B + "had a text before"], none);
        yield return Case("CRLF", Utf8(Resx(good).Replace("\n", "\r\n")), [], both);
        yield return Case("BOM", [0xef, 0xbb, 0xbf, .. Utf8(Resx(good))], [], both);
        yield return Case("UTF-16", [0xff, 0xfe, .. Encoding.Unicode.GetBytes(Resx(good).Replace("utf-8", "utf-16"))], [], both);
        yield return Case("Latin-1", Encoding.Latin1.GetBytes(Resx(Row("$a", "eins {0}") + Row("$b", "f\u00fcnf"))), [Cut], null);
        yield return Case("cut off", Utf8(Resx(good)[..^40]), [B + Cut], first);
        yield return Case("an end tag missing", Utf8(Resx(Row("$a", "eins {0}") + Row("$b", "zwei").Replace("</value>", ""))), [B + Cut], first);
        yield return Case("a bare &", Utf8(Resx(Row("$a", "eins {0}") + Row("$b", "zwei & drei"))), [B + Cut], first);
        yield return Case("an HTML entity", Utf8(Resx(Row("$a", "eins {0}") + Row("$b", "f&uuml;nf"))), [B + Cut], first);
        yield return Case("a DOCTYPE", Utf8(Resx(good).Replace("<root>", "<!DOCTYPE root [<!ENTITY x \"y\">]>\n<root>")), [File + "the file has a DOCTYPE, which is not allowed"], none);
        yield return Case("an outside entity", Utf8(Resx(Row("$a", "eins {0}") + Row("$b", "&x;")).Replace("<root>", "<!DOCTYPE root [<!ENTITY x SYSTEM \"file:///etc/hostname\">]>\n<root>")), [File + "the file has a DOCTYPE, which is not allowed"], none);
        yield return Case("numbers for letters", Utf8(Resx(Row("$a", "eins {0}") + Row("$b", "f&#252;nf &amp; mehr"))), [], new() { ["$a"] = "eins {0}", ["$b"] = "f\u00fcnf & mehr" });
        yield return Case("a control character as a number", Utf8(Resx(Row("$a", "eins {0}") + Row("$b", "zw&#13;ei"))), [B + "has the invisible character U+000D"], null);
        yield return Case("CDATA and a comment inside", Utf8(Resx(Row("$a", "ei<!-- x --><![CDATA[ns ]]>{0}") + Row("$b", "zwei"))), [], both);
        yield return Case("real markup", Utf8(Resx(Row("$a", "eins {0}") + Row("$b", "<b>zwei</b>"))), [B + "has a real XML element in its text"], first);
        yield return Case("two values", Utf8(Resx(Row("$a", "eins {0}", "\n    <value>uno {0}</value>") + Row("$b", "zwei"))), [A + "has 2 value elements"], null);
        yield return Case("a doubled key", Utf8(Resx(good + Row("$b", "zwei"))), [B + "stands there more than once"], both);
        yield return Case("an unknown key", Utf8(Resx(good + Row("$c", "drei"))), ["de.resx (German), $c: is not a key of the English file"], null);
        yield return Case("a row without a name", Utf8(Resx(good + Row("$c", "drei").Replace(" name=\"$c\"", ""))), [File + "a data element has no name; its text is \"drei\""], both);
        yield return Case("only spaces", Utf8(Resx(Row("$a", "eins {0}") + Row("$b", "  "))), [B + "is only spaces"], first);
        yield return Case("very long", Utf8(Resx(Row("$a", "eins {0}") + Row("$b", new string('w', 100_000)))), [B + "is 100000 letters long, more than twice the English text"], null);
    }

    /// <summary>What the tests say of a file, and what the game reads of it: never an error.</summary>
    [TestCaseSource(nameof(BrokenFiles))]
    public void ABrokenFileIsToldAndStopsNothing(byte[] file, string[] told, Dictionary<string, string> read)
    {
        var problems = Problems("de", Two, file, ["$a", "$b"]);
        if (told.Length == 0) Assert.That(problems, Is.Empty);
        foreach (string part in told) Assert.That(problems, Has.Some.Contains(part));
        var rows = new Dictionary<string, string>();
        var warnings = new List<string>();
        OwnTexts.ReadOrWarn(file == null ? null : new MemoryStream(file), "de", rows, warnings.Add);
        if (read != null) Assert.That(rows, Is.EqualTo(read));
        Assert.That(warnings.Count, Is.EqualTo(problems.Any(p => p.Contains("cannot be read") || p.Contains("DOCTYPE") || p.Contains("not there")) ? 1 : 0));
        Assert.That(warnings, Is.All.StartsWith("translations/de.resx: "));
    }

    /// <summary>A text that would show a number nowhere, or fail when it is filled in, gives way to the English in the game too.</summary>
    [TestCase("Hallo {0}", true), TestCase("{0}", true), TestCase("Hallo", false), TestCase("Hallo {0} {0}", false), TestCase("Hallo {1}", false), TestCase("Hallo {0", false), TestCase("Hallo {0}}", false),
     TestCase("Hallo {0} <font color='#ec686e'>", false)]
    public void ATextThatDoesNotFitTheEnglishOneIsNotShown(string text, bool fits)
    {
        Assert.That(OwnTexts.Fits("Hello {0}", text), Is.EqualTo(fits));
        Assert.That(OwnTexts.Fits("one <font color='#ec686e'>two</font>", "<FONT color='#ec686e'>zwei</FONT> eins"), Is.True);
    }

    [Test]
    public void ASecondFileOfALanguageIsToldAndANewLanguageIsLeftAlone()
    {
        byte[] file = Encoding.UTF8.GetBytes(Resx(Row("$a", "uno") + Row("$b", "due")));
        var (faults, told) = Unread([("en", file), ("pt-BR", file), ("it", file), ("pt_BR", file)], Two);
        Assert.That(faults, Is.EqualTo(new[] { "pt-BR.resx: the game reads pt_BR.resx for Portuguese, and no second file of it; move its texts there" }));
        Assert.That(told, Is.EqualTo(new[] { "it.resx (no language of the game): built in and never read", "it.resx (no language of the game), $a: has the placeholders none; the English text has {0}" }));
    }
}
