using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The files of our own texts are public, so no sentence of the game stands in them (docs/translations.md, "Rules for contributed
/// text"). Short words and labels are the same by nature; a sentence of four words is not. Chinese and Japanese put no spaces between
/// words: eight letters there, and ten where kana are among them, of which one is hiragana (without it, it is a name).</summary>
[DataFixture]
public class OwnTextCopyTests
{
    static readonly Regex markup = new("<[^<>]*>"), end = new(@"[\n\u3002\uFF01\uFF1F]|(?<=[.!?:])\s");

    /// <summary>The sentences of a text, without markup, small letters and the signs around them.</summary>
    static IEnumerable<string> Sentences(string text) => end.Split(markup.Replace(text.Replace("\\n", "\n"), " "))
        .Select(s => string.Join(' ', s.Split((char[])null, StringSplitOptions.RemoveEmptyEntries)).Trim(' ', '.', '!', '?', ':', '*', '-', '(', ')', '"', '\u00A1', '\u00BF').ToLowerInvariant());

    static bool IsSentence(string text)
    {
        if (text.Split(' ').Count(w => w.Any(char.IsLetter) && w[0] != '{') >= 4) return true;
        int letters = text.Count(c => c is >= '\u3040' and <= '\u9fff');
        return text.Any(c => c is >= '\u3040' and <= '\u30ff') ? letters >= 10 && text.Any(c => c is >= '\u3040' and <= '\u309f') : letters >= 8;
    }

    [Test, GameData]
    public void NoSentenceOfTheGameStandsInOurFiles([Values("en", "kr", "jp", "cn", "fr", "de", "pt", "es")] string folder)
    {
        var packs = PackSet.Shared(DataSets.Dir());
        var ours = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, text) in OwnTexts.Of(folder).Concat(folder == "en" ? OwnTexts.EnglishCommon : OwnTexts.CommonOf(folder)))
            foreach (string sentence in Sentences(text).Where(IsSentence)) ours.TryAdd(sentence, key);
        Assert.That(ours, Has.Count.GreaterThan(300));

        var copies = new SortedDictionary<string, string>(StringComparer.Ordinal);
        int read = 0;
        // the kr folder of a translated data set is in another language, and a folder can hold rows of any: every one is looked at
        foreach (string file in packs.List("Xml").Where(e => e.StartsWith("string/", StringComparison.OrdinalIgnoreCase) && e.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
        {
            if (Path.GetFileName(file).Equals(GameStrings.OwnTranslationFile, StringComparison.OrdinalIgnoreCase)) continue;
            using var xml = XmlReader.Create(new MemoryStream(packs.Read("Xml", file)), new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore });
            try
            {
                while (xml.Read())
                {
                    if (xml.NodeType != XmlNodeType.Element) continue;
                    string id = xml.GetAttribute("id") ?? xml.GetAttribute("key");
                    for (int i = 0; i < xml.AttributeCount; i++)
                    {
                        xml.MoveToAttribute(i);
                        if (xml.Value.Length < 8) continue;
                        read++;
                        foreach (string sentence in Sentences(xml.Value))
                            if (ours.TryGetValue(sentence, out string key)) copies.TryAdd($"{key}: \"{sentence}\"", $"{file} {id}");
                    }
                }
            }
            catch (XmlException) { }   // a file of the data that is no XML
        }
        Assert.That(read, Is.GreaterThan(10_000), "the game's texts are read");
        if (copies.Count > 0) Assert.Fail($"{folder}: sentences of the game. Say each in other words, or ask for the game's key:\n" + string.Join("\n", copies.Select(c => $"{c.Key} is {c.Value}")));
    }
}
