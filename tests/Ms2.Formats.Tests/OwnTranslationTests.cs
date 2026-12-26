using System;
using System.IO;
using System.Linq;
using System.Text;
using Ms2.Formats.Options;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>Our translation file (Xml/string/&lt;folder&gt;/ms2godot.xml, docs/translations.md): its rows, and that every own key
/// has text in every string folder of the data.</summary>
[DataFixture]
public class OwnTranslationTests
{
    static byte[] Xml(string rows) => Encoding.UTF8.GetBytes($"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<ms2>\n{rows}\n</ms2>");

    [Test]
    public void RowsAreReadLikeKorflash()
    {
        var map = GameStrings.OwnTranslationRows(Xml(
            "<key id=\"$a\" value=\"one\\ntwo\"/>\n<key id=\"$b\" value=\"first\"/>\n<key id=\"$b\" value=\"second\"/>"), "");
        Assert.That(map["$a"], Is.EqualTo("one\ntwo"), "\\n is a line break");
        Assert.That(map["$b"], Is.EqualTo("second"), "a later row replaces an earlier one");
    }

    const string Key = "$s_unlimited_enchant_dialog_retry";

    static System.Collections.Generic.Dictionary<string, string> One(string text) => text == null ? new() : new() { [Key] = text };

    [Test]
    public void TheDataRowWinsThenTheFileThenTheKrFolderThenBuiltInEnglish()
    {
        string Fill(string data, string own, string kr) =>
            GameStrings.FillFlashTable(One(data), own == null ? null : One(own), kr == null ? null : One(kr), null)[Key];
        Assert.That(Fill("data", "own", "kr"), Is.EqualTo("data"), "the folder's own table keeps its row");
        Assert.That(Fill(null, "own", "kr"), Is.EqualTo("own"), "ms2godot.xml fills before the kr folder");
        Assert.That(Fill(null, null, "kr"), Is.EqualTo("kr"), "the kr folder fills before the built-in English");
        Assert.That(Fill(null, null, "\uD55C\uAE00"), Is.EqualTo(GameStrings.OwnFlashText[Key]), "a kr row in Hangul is skipped outside kr");
        Assert.That(Fill(null, null, null), Is.EqualTo(GameStrings.OwnFlashText[Key]), "the built-in English fills last");
    }

    [Test]
    public void TheKrFolderIsFilledFromTheEnFolder()
    {
        var map = GameStrings.FillFlashTable(One(null), null, null, One("en"));
        Assert.That(map[Key], Is.EqualTo("en"), "the kr folder takes the en folder's row before the built-in English");
    }

    /// <summary>What a language's own table lacks, or holds only as a marker, is the en folder's text, before anything of the kr folder.</summary>
    [Test]
    public void AnotherLanguageTakesTheEnglishRowBeforeTheKrFolders()
    {
        string Fill(string data, string en, string kr) => GameStrings.FillFlashTable(One(data), null, kr == null ? null : One(kr), One(en))[Key];
        Assert.That(Fill(null, "en", "\uD55C\uAE00"), Is.EqualTo("en"));
        Assert.That(Fill(null, "en", "kr"), Is.EqualTo("en"));
        Assert.That(Fill("KORFLASH_X_VALUE", "en", null), Is.EqualTo("en"), "a marker, and no kr folder");
        var ours = GameStrings.FillFlashTable(One("KORFLASH_X_VALUE"), null, null, One("en"), ours: One("ours"));
        Assert.That(ours[Key], Is.EqualTo("ours"), "a marker is no text, and ours is in the language");
        Assert.That(Fill("data", "en", "kr"), Is.EqualTo("data"));
    }

    /// <summary>In every language, also one the data has no folder of (French), each text the en folder has shows as words.</summary>
    [Test, GameData]
    public void NoLanguageShowsTheKeyOfATextTheEnglishTableHas()
    {
        var packs = PackSet.Shared(DataSets.Dir());
        string locale = Ms2.Ui.LobbyFeatures.LocaleOf(packs);
        var english = GameStrings.FlashTable(packs, "en", locale);
        var words = english.Where(r => r.Value != r.Key && !GameStrings.IsUntranslated(r.Value) && !GameStrings.HasHangul(r.Value)).Select(r => r.Key).ToList();
        foreach (string folder in Enumerable.Range(0, 8).Select(GameOptionLocale.StringDirectory))
        {
            var map = GameStrings.FlashTable(packs, folder, locale);
            Assert.That(words.Where(k => !map.TryGetValue(k, out var text) || text == k), Is.Empty, folder);
        }
    }

    [Test]
    public void AKoreanFolderTakesOurKoreanTextsBeforeAnyEnglish()
    {
        const string Own = "$s_ms2godot_shop_price";
        string Fill(string file, bool korean) => GameStrings.FillFlashTable(new(), file == null ? null : new System.Collections.Generic.Dictionary<string, string> { [Own] = file },
            null, new System.Collections.Generic.Dictionary<string, string> { [Own] = "en" }, korean)[Own];
        Assert.That(Fill(null, true), Is.EqualTo("\uAC00\uACA9"));
        Assert.That(Fill("file", true), Is.EqualTo("file"), "a translation file wins over ours");
        Assert.That(Fill(null, false), Is.EqualTo("en"), "a kr folder in another language keeps it");
    }

    /// <summary>Texts in fields of the game's windows that do not wrap: each language breaks them where its own words need it
    /// (OwnTextFieldFitTests measures them).</summary>
    static readonly string[] BrokenByHand =
    {
        "$s_wedding_affinity_info_desc1", "$s_wedding_affinity_info_desc3", "$s_weddinghall_reservation_public", "$s_mentoring_buff_desc",
    };

    /// <summary>Every text of ours stands in every language a player can choose: a new key without one of them fails here. Only a text
    /// without a letter (12:00) reads the same everywhere and needs no row.</summary>
    [Test]
    public void EveryTextOfOursIsThereInEveryLanguage()
    {
        var languages = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.IReadOnlyDictionary<string, string>>(OwnPhoneText.Languages) { ["kr"] = OwnKoreanText.Rows };
        Assert.That(languages.Keys.Append("en"), Is.EquivalentTo(Enumerable.Range(0, 8).Select(GameOptionLocale.StringDirectory).Distinct()));
        static string Marks(string s) => string.Join(" ", System.Text.RegularExpressions.Regex.Matches(s, @"\{\d\}|<[^>]*>").Select(m => m.Value).Order());
        var wrong = new System.Collections.Generic.List<string>();
        foreach (var (folder, rows) in languages)
        {
            foreach (var (key, english) in GameStrings.OwnFlashText)
            {
                if (!english.Any(char.IsLetter)) continue;
                if (!rows.TryGetValue(key, out string text) || string.IsNullOrWhiteSpace(text)) { wrong.Add($"{folder}: {key} has no text"); continue; }
                if (Marks(text) != Marks(english)) wrong.Add($"{folder}: {key} has other places or markup than the English");
                if (!BrokenByHand.Contains(key) && text.Count(c => c == '\n') != english.Count(c => c == '\n')) wrong.Add($"{folder}: {key} has other line breaks than the English");
                // a word can be the same in two languages, a sentence is one that was not translated
                if (text == english && english.Count(c => c == ' ') > 2) wrong.Add($"{folder}: {key} is still English");
                // (an abbreviation in capitals is a word there too: BGM)
                bool ownLetters = folder switch { "kr" => GameStrings.IsKorean(text), "cn" or "jp" => text.Any(c => c is >= '\u3040' and <= '\u9fff'), _ => true };
                if (!ownLetters && text != english && text.Any(char.IsLower)) wrong.Add($"{folder}: {key} is not in the language: {text}");
            }
            foreach (string key in rows.Keys.Where(k => !GameStrings.OwnFlashText.ContainsKey(k))) wrong.Add($"{folder}: {key} is no key of ours");
        }
        Assert.That(wrong, Is.Empty);
    }

    [Test]
    public void OurTextInTheLanguageComesBeforeAnyEnglish()
    {
        foreach (var (folder, rows) in OwnPhoneText.Languages)
        {
            var map = GameStrings.FillFlashTable(new(), null, new System.Collections.Generic.Dictionary<string, string> { ["$s_ms2godot_shop_price"] = "Price" }, null, ours: rows);
            foreach (var (key, text) in rows) Assert.That(map[key], Is.EqualTo(text), $"{folder}: {key}");
        }
    }

    [Test]
    public void TheSetupsStatusLinesAreShownInTheLanguageOfTheFiles()
    {
        const string Line = "Reading the UI movies", Key = SetupTexts.Prefix + "movies";
        Assert.That(SetupTexts.Shown(Line, OwnKoreanText.Rows), Is.EqualTo(OwnKoreanText.Rows[Key]).And.Not.EqualTo(Line));
        Assert.That(SetupTexts.Shown(Line, OwnPhoneText.Languages["cn"]), Is.EqualTo(OwnPhoneText.Languages["cn"][Key]).And.Not.EqualTo(Line));
        Assert.That(SetupTexts.Shown(Line, null), Is.EqualTo(Line), "the table is not read yet");
        Assert.That(SetupTexts.Shown("Another step", OwnPhoneText.Languages["cn"]), Is.EqualTo("Another step"));
    }

    /// <summary>A step whose English line was changed at one side only would be shown in English again.</summary>
    [Test]
    public void EveryStatusLineTheSetupNamesHasItsTexts()
    {
        string root = TestContext.CurrentContext.TestDirectory;
        while (root != null && !File.Exists(Path.Combine(root, "MS2Godot.sln"))) root = Path.GetDirectoryName(root);
        if (root == null) Assert.Ignore("no source tree above the tests");
        var named = new System.Collections.Generic.HashSet<string>();
        foreach (string file in new[] { "game/scripts/SetupScreen.cs", "game/scripts/DataCache.cs", "game/scripts/PipelineWarmup.cs", "src/Ms2.UiGen/UiGenerator.cs" })
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(root, file)),
                @"(?:progress\??(?:\.Invoke)?\(|uiPhase = |(?:Building|Label|Opening|Field|Frames)Text = |(?:layout|atlas)Phase = )""([^""]+)"""))
                named.Add(m.Groups[1].Value);
        var keys = GameStrings.OwnFlashText.Where(r => r.Key.StartsWith(SetupTexts.Prefix, StringComparison.Ordinal)).ToList();
        Assert.That(named, Is.EquivalentTo(keys.Select(r => r.Value)));
    }

    /// <summary>The name of a text of ours is put together in the code, so nothing else notices when a text is taken away that a
    /// window still asks for: the player then reads its key.</summary>
    [Test]
    public void EveryTextThatAPhoneWindowAsksForIsThere()
    {
        string ui = Path.Combine(Path.GetDirectoryName(ThisFile())!, "..", "..", "src", "Ms2.Ui");
        var asked = new System.Collections.Generic.SortedSet<string>(StringComparer.Ordinal);
        foreach (var (folder, files, prefix) in new[]
        {
            ("Shop", "PhoneShopWindow*.cs", "shop_"), ("Shop", "ShopController*.cs", "shop_"), ("Hud", "PhoneBagWindow*.cs", "bag_"),
            ("Hud", "InventoryController.Offers.cs", "bag_"), ("Hud", "PhoneSkillWindow*.cs", "skill_"), ("Hud", "PhoneMapWindow*.cs", "map_"),
            ("Hud", "PhoneQuestWindow*.cs", "quest_"),
        })
        {
            int before = asked.Count;
            foreach (string file in Directory.GetFiles(Path.Combine(ui, folder), files))
            {
                string code = File.ReadAllText(file);
                foreach (System.Text.RegularExpressions.Match call in System.Text.RegularExpressions.Regex.Matches(code, @"\b(?:(?<how>Own|With|Amount|Bags|Why)\((?<args>[^()]*)|Word\(""[a-z_]+"", (?<args>""[a-z_]+""))"))
                    foreach (System.Text.RegularExpressions.Match name in System.Text.RegularExpressions.Regex.Matches(call.Groups["args"].Value, "\"(?<name>[a-z_]+)\""))
                        asked.Add("$s_ms2godot_" + (call.Groups["how"].Value == "Bags" ? "bag_" : prefix) + name.Groups["name"].Value);
            }
            Assert.That(asked.Count, Is.GreaterThan(before), files + ": no text found, so nothing is checked");
        }
        Assert.That(asked.Where(k => !GameStrings.OwnFlashText.ContainsKey(k)), Is.Empty);
        Assert.That(asked, Does.Contain("$s_ms2godot_shop_locked"));
    }

    static string ThisFile([System.Runtime.CompilerServices.CallerFilePath] string path = null) => path;

    static (System.Collections.Generic.Dictionary<string, string> Rows, System.Collections.Generic.List<string> Warnings) ReadUntrusted(byte[] xml)
    {
        var warnings = new System.Collections.Generic.List<string>();
        return (GameStrings.OwnTranslationOrEmpty(xml, "", "string/de/ms2godot.xml", warnings.Add), warnings);
    }

    [Test]
    public void AFileThatDoesNotReadIsLeftOutWithOneWarning()
    {
        var (rows, warnings) = ReadUntrusted(Encoding.UTF8.GetBytes("<ms2>\n<key id=\"$a\" value=\"one\"/>\n<key id=\"$b\" value=\"two"));
        Assert.That(rows, Is.Empty, "a bad file is left out whole, so the data's tables and the English fill");
        Assert.That(warnings, Has.Count.EqualTo(1));
        Assert.That(warnings[0], Does.StartWith("string/de/ms2godot.xml: left out"));
    }

    [Test]
    public void AFileWithADoctypeIsLeftOut()
    {
        var (rows, warnings) = ReadUntrusted(Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\"?>\n<!DOCTYPE ms2 [<!ENTITY e \"expanded\">]>\n<ms2><key id=\"$a\" value=\"&e;\"/></ms2>"));
        Assert.That(rows, Is.Empty, "no DTD is read and no entity expanded");
        Assert.That(warnings, Has.Count.EqualTo(1));
    }

    [Test]
    public void AFileOverTheCapIsLeftOut()
    {
        var big = new byte[GameStrings.OwnTranslationMaxBytes + 1];
        Assert.Throws<InvalidDataException>(() => GameStrings.OwnTranslationRows(big, ""));
        var (rows, warnings) = ReadUntrusted(big);
        Assert.That(rows, Is.Empty);
        Assert.That(warnings, Has.Count.EqualTo(1));
    }

    [Test]
    public void RowsWithoutTextAreLeftOut()
    {
        var map = GameStrings.OwnTranslationRows(Xml(
            "<key id=\"$none\"/>\n<key id=\"$empty\" value=\"\"/>\n<key id=\"$self\" value=\"$self\"/>\n<key id=\"$ok\" value=\"x\"/>"), "");
        Assert.That(map.Keys, Is.EquivalentTo(new[] { "$ok" }), "a row with no text lets the next fill's text show instead of the key");
    }

    [Test]
    public void ALocaleRowIsReadOnlyForItsLocale()
    {
        byte[] xml = Xml("<key id=\"$a\" value=\"all\"/>\n<key id=\"$b\" value=\"na\" locale=\"NA\"/>\n<key id=\"$c\" value=\"eu\" locale=\"EU\"/>");
        Assert.That(GameStrings.OwnTranslationRows(xml, "NA").Keys, Is.EquivalentTo(new[] { "$a", "$b" }));
        Assert.That(GameStrings.OwnTranslationRows(xml, "eu").Keys, Is.EquivalentTo(new[] { "$a", "$c" }), "the locale compare ignores case");
    }

    [Test]
    public void EveryOwnKeyIsListedInTheTranslationDoc()
    {
        string doc = File.ReadAllText(Path.Combine(RepoRoot(), "docs", "translations.md"));
        var missing = GameStrings.OwnFlashText.Keys.Where(k => !doc.Contains($"| `{k}` |", StringComparison.Ordinal)).ToList();
        Assert.That(missing, Is.Empty, "docs/translations.md lists every key a translation file can fill");
        Assert.That(doc, Does.Contain(GameStrings.OwnTranslationFile));
    }

    // every string folder the data has: each own key resolves to text, never the bare key the Flash translator would show
    [Test]
    [GameData]
    public void EveryOwnKeyHasTextInEveryStringFolder()
    {
        var packs = PackSet.Shared(DataSets.Dir());
        int folders = 0;
        foreach (int language in new[] { 0, 1, 2, 3, 4, 5, 6, 7 })
        {
            string folder = GameOptionLocale.StringDirectory(language);
            if (!packs.List("Xml").Any(e => e.StartsWith($"string/{folder}/korflash.xml", StringComparison.OrdinalIgnoreCase))) continue;
            folders++;
            var map = GameStrings.FlashTable(packs, folder, "");
            foreach (var key in GameStrings.OwnFlashText.Keys)
            {
                Assert.That(map.TryGetValue(key, out var text), $"{folder}: {key} has a row");
                Assert.That(text, Is.Not.Empty.And.Not.EqualTo(key), $"{folder}: {key} has text");
            }
        }
        Assert.That(folders, Is.GreaterThan(0), "the data has a string folder");
    }

    /// <summary>The trade's lock button has the game's word ("finalize" in German and Portuguese, not "lock"): our lines
    /// beside it use the same word.</summary>
    [Test]
    [GameData]
    public void OurTradeLinesSayWhatTheGamesButtonSays([Values("de", "pt")] string folder)
    {
        var map = GameStrings.FlashTable(PackSet.Shared(DataSets.Dir()), folder, "");
        var stems = new[] { "$s_trade_unlock", "$s_trade_lock", "$s_trade_oppenet_lock" }.SelectMany(k => Words(map[k])).Select(w => w[..6]).ToHashSet();
        foreach (var key in new[] { "trade_open", "trade_mine_locked", "trade_both_first", "say_the_other_side_changed_its_offer" })
            Assert.That(Words(map["$s_ms2godot_" + key]).Any(w => stems.Contains(w[..6])), key + ": " + map["$s_ms2godot_" + key]);

        // the words of a line without its picture; what the lines name (the offer) is no answer
        static IEnumerable<string> Words(string line) => System.Text.RegularExpressions.Regex.Matches(System.Text.RegularExpressions.Regex.Replace(line, "<[^>]*>", ""), @"\w{7,}")
            .Select(m => m.Value.ToLowerInvariant()).Where(w => w is not "angebot");
    }

    internal static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MS2Godot.sln")))
            dir = dir.Parent;
        Assert.That(dir, Is.Not.Null, "could not find MS2Godot.sln above test output");
        return dir!.FullName;
    }
}
