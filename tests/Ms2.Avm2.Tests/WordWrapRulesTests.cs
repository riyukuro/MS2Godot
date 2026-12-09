using Ms2.Avm2.Flash;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>WordWrapRules: the formatter's line break points (IsLineBreakOpportunityAt with WWT_All).</summary>
public class WordWrapRulesTests
{
    [Test]
    public void SpacesAndHyphensEndAWord()
    {
        Assert.That(WordWrapRules.Unbreakable("Character Info"), Is.EqualTo(new[] { "Character", "Info" }));
        Assert.That(WordWrapRules.Unbreakable("  Guild  "), Is.EqualTo(new[] { "Guild" }));
        Assert.That(WordWrapRules.Unbreakable("Pet-Info"), Is.EqualTo(new[] { "Pet-", "Info" }));
        Assert.That(WordWrapRules.Unbreakable(""), Is.Empty);
    }

    [Test]
    public void KanaAndKanjiBreakBetweenCharacters()
    {
        // kanji, kana: a break on either side
        Assert.That(WordWrapRules.Unbreakable("\u60C5\u5831\u7BA1\u7406"), Is.EqualTo(new[] { "\u60C5", "\u5831", "\u7BA1", "\u7406" }));
        // a small kana and the long vowel mark may not start a line (CBI_NonStartingChar)
        Assert.That(WordWrapRules.Unbreakable("\u30AD\u30E3\u30E9\u30AF\u30BF\u30FC"), Is.EqualTo(new[] { "\u30AD\u30E3", "\u30E9", "\u30AF", "\u30BF\u30FC" }));
        // an opening bracket may not end one (CBI_NonTerminatingChar), a closing one may not start one
        Assert.That(WordWrapRules.Unbreakable("\u300C\u60C5\u300D\u5831"), Is.EqualTo(new[] { "\u300C\u60C5\u300D", "\u5831" }));
        // a Latin word next to a kanji breaks at the kanji
        Assert.That(WordWrapRules.Unbreakable("PvP\u60C5"), Is.EqualTo(new[] { "PvP", "\u60C5" }));
    }

    [Test]
    public void HangulWrapsByWords()
    {
        // WWT_NoHangulWrap: syllables, jamo and compatibility jamo are not Asian characters to the break rule
        Assert.That(WordWrapRules.IsAsian('\uCE90'), Is.False);
        Assert.That(WordWrapRules.IsAsian('\u1100'), Is.False);
        Assert.That(WordWrapRules.IsAsian('\u3131'), Is.False);
        Assert.That(WordWrapRules.IsAsian('\u60C5'), Is.True);
        Assert.That(WordWrapRules.IsAsian('\uFF21'), Is.True);
        Assert.That(WordWrapRules.Unbreakable("\uCE90\uB9AD\uD130\uC815\uBCF4 \uAC00\uBC29"), Is.EqualTo(new[] { "\uCE90\uB9AD\uD130\uC815\uBCF4", "\uAC00\uBC29" }));
    }

    [Test]
    public void TheIdeographicSpaceIsWhiteSpace()
    {
        Assert.That(WordWrapRules.Unbreakable("A\u3000B"), Is.EqualTo(new[] { "A", "B" }));
        Assert.That(WordWrapRules.IsBreakOpportunity('\0', 'A'), Is.False);
    }
}
