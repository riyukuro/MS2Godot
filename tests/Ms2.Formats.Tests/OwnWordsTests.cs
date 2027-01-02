using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Ms2.Formats.Options;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>Our own sentences that stand in the code (<see cref="OwnWords"/>): every one a player reads has a row, so that it is in every
/// language (<see cref="OwnTranslationTests"/> holds the rows of the languages against the English ones).</summary>
[NonParallelizable]
public class OwnWordsTests
{
    [TearDown]
    public void English() => OwnWords.Tables = null;

    static Dictionary<string, string> Rows(string folder) => new(OwnTexts.Of(folder));

    [Test]
    public void ASentenceIsReadByItsKeyInTheLanguageOfTheGame()
    {
        Assert.That(OwnWords.Of("Accessibility"), Is.EqualTo("Accessibility"), "no tables: English");
        OwnWords.Tables = Rows("de").GetValueOrDefault;
        Assert.That(OwnWords.Of("Accessibility"), Is.EqualTo(Rows("de")["$s_ms2godot_say_accessibility"]).And.Not.EqualTo("Accessibility"));
        Assert.That(OwnWords.Of("and {0} more", 3), Is.EqualTo(Rows("de")["$s_ms2godot_say_and_n0_more"].Replace("{0}", "3")).And.Not.EqualTo("and 3 more"));
        Assert.That(OwnWords.Of("40 lines"), Is.EqualTo(Rows("de")[OwnWords.Key("{0} lines")].Replace("{0}", "40")).And.Not.EqualTo("40 lines"), "a number in the text is the value of the row");
        Assert.That(OwnWords.Of("1920 x 1080"), Is.EqualTo("1920 x 1080"), "no text of ours stays as it is");
        Assert.That(OwnWords.Of(null), Is.Null);
        OwnWords.Tables = _ => null;
        Assert.That(OwnWords.Of("and {0} more", 3), Is.EqualTo("and 3 more"), "a table without the row: English");
    }

    [Test]
    public void TheHeadingOfTheBackupButtonsIsInEveryLanguage([Values("kr", "jp", "cn", "fr", "de", "pt", "es")] string folder)
    {
        OwnWords.Tables = Rows(folder).GetValueOrDefault;
        string text = OwnWords.Of(Ms2.Formats.Options.ExperimentalOptionPage.BackupHeading);
        Assert.That(text, Is.Not.Empty.And.Not.EqualTo(Ms2.Formats.Options.ExperimentalOptionPage.BackupHeading), "the row of the tab's name is the heading's too");
    }

    [Test]
    public void ATooltipKeepsTheFormOfItsDefaultLine()
    {
        string english = OptionTooltips.Of("alert_whisper");
        OwnWords.Tables = Rows("de").GetValueOrDefault;
        string german = OwnWords.Tip(english);
        Assert.That(german, Is.Not.EqualTo(english).And.Contain(OwnWords.TipBreak).And.EndWith(OwnWords.TipEnd));
        Assert.That(german, Does.Contain("Standard:").And.Not.Contain("Default:"));
    }

    [Test]
    public void TheTooltipsOfAPageAreInTheLanguageOfTheGame([Values("kr", "jp", "cn", "fr", "de", "pt", "es")] string folder)
    {
        OwnWords.Tables = Rows(folder).GetValueOrDefault;
        var tips = new OwnOptionSlice(OwnOptionTab.Sound, new Store()).Rows.Select(r => r.Tip).ToList();
        foreach (string english in new[] { SoundCurve.Key, MasterLimiterOptions.Key }.Select(OptionTooltips.Of))
        {
            string text = OwnWords.Tip(english);
            Assert.That(text, Is.Not.EqualTo(english).And.EndWith(OwnWords.TipEnd).And.Not.Contain("Default:"), english);
            Assert.That(tips, Does.Contain(text));
        }
    }

    [Test]
    public void AWordOfTheGameThatIsOnlyOurEnglishOneGivesWayToOurs()
    {
        const string key = "$s_ms2godot_bag_equip";
        string spanish = Rows("es")[key], english = GameStrings.OwnFlashText[key];
        Assert.That(spanish, Is.Not.EqualTo(english));
        Assert.That(OwnWords.GameWord(english, key, spanish), Is.EqualTo(spanish), "an untranslated row of the game's table");
        Assert.That(OwnWords.GameWord(null, key, spanish), Is.EqualTo(spanish), "no row");
        Assert.That(OwnWords.GameWord("Anlegen", key, spanish), Is.EqualTo("Anlegen"), "the game's own word stays");
        Assert.That(OwnWords.GameWord(english, key, english), Is.EqualTo(english));
    }

    // names, the same in every language; everything else a player reads on our option pages needs a row
    static readonly HashSet<string> Names = new()
    {
        "Xbox", "PlayStation", "Nintendo Switch", "Nintendo Switch 2", "Steam Deck", "Steam Controller", "SMAA", "FXAA",
    };
    static bool SaysNothing(string text) => string.IsNullOrWhiteSpace(text) || Names.Contains(text) || Regex.IsMatch(text, @"^[\d.,:%+\- ]*(x|px|ms|dB|FPS)?$");

    static bool Known(string text)
    {
        if (SaysNothing(text) || OwnWords.Has(text)) return true;
        OwnWords.Tables = _ => "a row {0}";
        bool numbered = OwnWords.Of(text) != text;
        OwnWords.Tables = null;
        return numbered;
    }

    [Test]
    public void EveryTextOfOurOptionPagesHasARow()
    {
        var missing = new SortedSet<string>();
        void Read(string text) { if (!Known(text)) missing.Add(text); }
        void Tip(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            int at = text.IndexOf(OwnWords.TipBreak, StringComparison.Ordinal);
            if (at < 0) { Read(text); return; }
            Read(text[..at]);
            Read(text[(at + OwnWords.TipBreak.Length)..^OwnWords.TipEnd.Length]);
        }
        foreach (var tab in Enum.GetValues<OwnOptionTab>())
            foreach (bool simple in new[] { false, true })
            {
                var page = new OwnOptionSlice(tab, new Store());
                page.SetSimpleMode(simple);
                foreach (var row in page.Rows)
                {
                    Read(row.Section);
                    Read(row.Text);
                    Tip(row.Tip);
                    foreach (string item in row.Items ?? Array.Empty<string>()) Read(item);
                }
            }
        foreach (var entry in OwnPages.Entries) { Read(entry.Label); Read(entry.About); }
        // the choices the host lists when the page opens
        Read(AudioOutputOptions.DefaultLabel);
        foreach (var (_, label) in FsrScaling.ChoiceRows(0.77f)) Read(label);
        Assert.That(missing, Is.Empty, "each needs a text in translations/en.resx, under a key that starts with $s_ms2godot_opt_ or $s_ms2godot_say_");
    }

    /// <summary>A slider's title carries its value, so it is put together while the page is open: both parts in the language of the game.</summary>
    [Test]
    public void ASliderNamesItselfAndItsValueInTheLanguageOfTheGame()
    {
        var fov = ExperimentalOptionPage.IntOptions.First(o => o.Key == "camera_fov");
        Assert.That(OwnOptionSlice.IntSliderLabelText(fov, 0), Is.EqualTo("Field of view: Default"));
        OwnWords.Tables = Rows("fr").GetValueOrDefault;
        Assert.That(OwnOptionSlice.IntSliderLabelText(fov, 0), Is.EqualTo(OwnWords.Of("Field of view") + " : Par d\u00E9faut").And.Not.Contain("Field"));
        Assert.That(OwnOptionSlice.IntSliderLabelText(fov, 5), Does.EndWith(" : +5\u00B0"));
        var volume = ExperimentalOptionPage.Sliders[0];
        Assert.That(ExperimentalOptionPage.SliderLabelText(volume, volume.Default), Does.Not.Contain(volume.Label).And.Contain(" : "));
    }

    [Test]
    public void EverySentenceTheCodeAsksForHasARow()
    {
        var missing = new SortedSet<string>();
        int found = 0;
        var sentence = new Regex("""\b(?:OwnWords\.(?:Of|Tip)|Try)\("((?:[^"\\]|\\.)*)"(?!\s*\+)""");   // Try: what went wrong with a profile
        foreach (string folder in new[] { "src", "game" })
            foreach (string file in Directory.EnumerateFiles(Path.Combine(OwnTranslationTests.RepoRoot(), folder), "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal)) continue;
                string code = File.ReadAllText(file);
                if (!code.Contains("OwnWords.", StringComparison.Ordinal)) continue;
                foreach (Match m in sentence.Matches(code))
                {
                    found++;
                    string english = Regex.Unescape(m.Groups[1].Value);
                    if (!OwnWords.Has(english)) missing.Add($"{Path.GetFileName(file)}: {english}");
                }
            }
        Assert.That(found, Is.GreaterThan(200), "the sentences are found");
        Assert.That(missing, Is.Empty, "each needs a text in translations/en.resx, under a key that starts with $s_ms2godot_opt_ or $s_ms2godot_say_");
    }

    /// <summary>The code finds a sentence by its English, so each stands in the English file once.</summary>
    [Test]
    public void EverySentenceFindsItsOwnKey()
    {
        var sentences = OwnTexts.English.Where(r => r.Key.StartsWith(OwnWords.Option, StringComparison.Ordinal) || r.Key.StartsWith(OwnWords.Sentence, StringComparison.Ordinal)).ToList();
        Assert.That(sentences, Has.Count.GreaterThan(900));
        Assert.That(sentences.Where(r => OwnWords.Key(r.Value) != r.Key).Select(r => $"en: {r.Key} has the same words as {OwnWords.Key(r.Value)}"), Is.Empty);
    }

    /// <summary>What reaches the lookup from a list and not as a sentence in the call.</summary>
    [Test]
    public void EveryNameOfAKeyAndAPadStyleHasARow()
    {
        var names = PadPromptOptions.Labels.Concat(Enumerable.Range(WheelKeys.FirstId, WheelKeys.Count).Select(WheelKeys.Name))
            .Concat(GameStrings.OwnCommonText.Where(r => !OwnTexts.EnglishCommon.ContainsKey(r.Key)).Select(r => r.Value)).ToList();
        Assert.That(names.Where(n => !Known(n)), Is.Empty, "each needs a text in translations/en.resx, under a key that starts with $s_ms2godot_opt_ or $s_ms2godot_say_");
    }

    /// <summary>Our stand-ins for rows of the game's string table are in the language of the game too.</summary>
    [TestCase("de"), TestCase("es"), TestCase("pt"), TestCase("fr"), TestCase("jp"), TestCase("cn"), TestCase("kr")]
    public void ALineThatStandsInForAMissingOneOfTheGameIsTranslated(string folder)
    {
        OwnWords.Tables = Rows(folder).GetValueOrDefault;
        var common = GameStrings.Common(new(), new(), ours: OwnTexts.CommonOf(folder));
        foreach (var (key, english) in GameStrings.OwnCommonText)
        {
            // the name of a limit break item is its places alone, the same in every language
            bool there = OwnTexts.CommonOf(folder).ContainsKey(key) || OwnWords.Key(english) is { } sentence && OwnTexts.Of(folder).ContainsKey(sentence);
            if (there && english.Replace("{0}", "").Any(char.IsLetter)) Assert.That(common(key), Is.Not.EqualTo(english).And.Not.Empty, key);
            Assert.That(common(key).Contains("{0}", StringComparison.Ordinal), Is.EqualTo(english.Contains("{0}", StringComparison.Ordinal)), key);
        }
    }

    /// <summary>The German and the Japanese game have a name of their own for mesos, and our French says tu to the player: the texts of
    /// every list of ours keep to it.</summary>
    [TestCase("de", @"\bmesos?\b"), TestCase("jp", "\u30E1\u30BD"), TestCase("fr", @"\b(?:vous (?:n'avez|avez|n'êtes|êtes|devez|pouvez)|veuillez)\b")]
    public void OurTextsUseTheWordsOfTheGame(string folder, string not)
    {
        var wrong = OwnTexts.Of(folder).Concat(OwnTexts.CommonOf(folder))
            .Where(r => Regex.IsMatch(r.Value, not, RegexOptions.IgnoreCase)).Select(r => r.Key + ": " + r.Value).ToList();
        Assert.That(wrong, Is.Empty);
    }

    /// <summary>The system's file dialogs show a filter by its name.</summary>
    [Test]
    public void NoFileDialogNamesItsFilterInEnglishOnly()
    {
        var english = new List<string>();
        var filter = new Regex("""\bAddFilter\("[^";]*;\s*[^"\s][^"]*\x22""");
        foreach (string file in Directory.EnumerateFiles(Path.Combine(OwnTranslationTests.RepoRoot(), "game", "ui"), "*.cs", SearchOption.AllDirectories))
            english.AddRange(filter.Matches(File.ReadAllText(file)).Select(m => Path.GetFileName(file) + ": " + m.Value));
        Assert.That(english, Is.Empty);
    }

    sealed class Store : IExperimentalStore
    {
        public bool Get(string key) => false;
        public string Lock(string key) => null;
        public void Save(IReadOnlyList<KeyValuePair<string, bool>> values) { }
        public IReadOnlyList<(string Label, int Index)> Choices(string key) => new[] { ("1", 0) };
        public IReadOnlyList<(string Value, string Label)> ChoicesOf(string key) => new[] { ("a", "1") };
    }

    /// <summary>A translation file is a player's own: a text of it with a value that is not there leaves the English, not an error.</summary>
    [TestCase("{1} da")]
    [TestCase("{0 da")]
    public void ABrokenTextOfATranslationFileLeavesTheEnglish(string broken)
    {
        try
        {
            OwnWords.Tables = _ => broken;
            Assert.That(OwnWords.Of("Pin {0}", 3), Is.EqualTo("Pin 3"));
        }
        finally { OwnWords.Tables = null; }
    }
}
