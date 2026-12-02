using System.Text.RegularExpressions;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Quest.Tests;

/// <summary>
/// Every quest text the client shows has its object words replaced when the quest table loads (FUN_1416e43d0,
/// questuidata.cpp:160-172: name, complete, fame description and manual lines through ReplaceObjectWords, description and
/// summary through ReplaceBoldWords) and the chapter names the same way (questuidata.cpp:702). After that no
/// "$word:argument$" token of the client's object word map is left in a shown text.
/// </summary>
[DataFixture]
public class QuestTextWordsSweepTests
{
    /// <summary>The names of CReservedWordTable::m_mapObject (reservedwordtable.cpp:184-206, the constructor).</summary>
    static readonly string[] ObjectWordNames =
    {
        "$item", "$itemPlural", "$map", "$skill", "$npc", "$npcTitle", "$npcName", "$npcPlural", "$npcNamePlural", "$npcFunction",
        "$pp", "$pp2", "$achieve", "$script", "$dungeonTitle", "$maview", "$externalWeb", "$quest", "$petCollectGroup",
        "$masteryRecipe", "$masteryRecipePlural", "$job",
    };

    static readonly Regex Token = new(@"\$[A-Za-z0-9]+(:[^$]*)?\$", RegexOptions.Compiled);

    /// <summary>
    /// The object-word tokens still in a text, found as FUN_1416fc320 pairs them: from a "$" to the next "$", and the scan goes on
    /// after that closing "$" whether the word was known or not. A token the client's own scan would have replaced is "left".
    /// </summary>
    static IEnumerable<string> Left(string text)
    {
        text ??= "";
        int pos = 0;
        while ((pos = text.IndexOf('$', pos)) != -1)
        {
            int end = text.IndexOf('$', pos + 1);
            if (end == -1) yield break;
            string token = text.Substring(pos, end - pos + 1);
            if (ObjectWordNames.Contains(ReservedWords.TokenName(token), StringComparer.Ordinal)) yield return token;
            pos = end + 1;
        }
    }

    /// <summary>
    /// Word-shaped tokens the client's scan never reads as a word, because an earlier stray "$" in the text pairs with their
    /// opening "$" (a data typo such as "find item:30000054$ that $npc:11000110$ lost"): the client shows them as they are.
    /// </summary>
    static IEnumerable<string> ClientKeeps(string text) =>
        Token.Matches(text ?? "").Select(m => m.Value)
             .Where(t => ObjectWordNames.Contains(ReservedWords.TokenName(t), StringComparer.Ordinal))
             .Except(Left(text));

    static IEnumerable<(string Where, string Text)> ShownTexts(QuestTable t)
    {
        foreach (var d in t.Quests)
        {
            int id = (int)d.Id;
            if (t.Description(id) == null) continue;
            yield return ($"{id} name", t.QuestName(id));
            yield return ($"{id} desc", t.QuestDesc(id));
            yield return ($"{id} complete", t.CompleteText(id));
            yield return ($"{id} fame desc", t.QuestDescFameUI(id));
            for (int i = 0; i < d.Conditions.Count; i++)
            {
                yield return ($"{id} summary {i}", t.QuestSummary(id, i, null));
                yield return ($"{id} condition {i}", t.ConditionText(id, i, null));
            }
        }
        foreach (int c in t.ChapterIds)
            if (t.ChapterText(c) is { } chapter) yield return ($"chapter {c}", chapter.Name);
    }

    [Test]
    [GameData]
    public void NoShownQuestTextKeepsAnObjectWordToken([Values("en", "kr")] string language)
    {
        using var packs = new PackSet(DataSets.Dir());
        if (!packs.Exists("Xml", $"string/{language}/stringcommon.xml")) Assert.Ignore($"no {language} strings");
        var t = QuestTable.Load(packs, new[] { language }, "KR", _ => true);
        int texts = 0, rows = 0;
        var left = new List<string>();
        var kept = new SortedSet<string>(StringComparer.Ordinal);
        var byWord = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var (where, text) in ShownTexts(t))
        {
            texts++;
            foreach (var k in ClientKeeps(text)) kept.Add($"{where}: {k}");
            foreach (var tok in Left(text))
            {
                rows++;
                var name = ReservedWords.TokenName(tok);
                byWord[name] = byWord.GetValueOrDefault(name) + 1;
                if (left.Count < 20) left.Add($"{where}: {tok}");
            }
        }
        TestContext.Out.WriteLine($"{language}: {texts} texts swept, {rows} tokens left: {string.Join(", ", byWord.Select(kv => kv.Key + " x" + kv.Value))}");
        TestContext.Out.WriteLine($"{language}: the client's scan reads these as they are (a stray \"$\" before them): {string.Join("; ", kept)}");
        Assert.That(texts, Is.GreaterThan(0));
        Assert.That(left, Is.Empty, string.Join("\n", left));
    }
}
