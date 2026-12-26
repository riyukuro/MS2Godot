using System.Linq;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Ui.Accessibility;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The choices of the options window that stand beside the windows and not in the option pages: a choice with a word in it has a row
/// in every language, as the pages' own ones have (OwnWordsTests).</summary>
[NonParallelizable]   // the language is one for the program
public class OwnWordsChoiceTests
{
    [Test]
    public void TheChoicesOfTheAccessibilityPageHaveTheirRows()
    {
        // the quick setup's lists too
        Assert.That(QuickSetupPlan.ModeLabels.Concat(QuickSetupPlan.InputLabels).Where(l => !OwnWords.Has(l)), Is.Empty);
        var labels = TextSizePolicy.Choices.Concat(TtsSpeaker.RateChoices).Select(c => c.Label).Where(l => l.Contains(' ')).ToList();
        Assert.That(labels, Has.Count.GreaterThanOrEqualTo(2));
        Assert.That(labels.Where(l => !OwnWords.Has(l)), Is.Empty, "each needs a row in OwnWordsText and in every Own<Language>Text");
    }

    [TearDown]
    public void English() => OwnWords.Tables = null;

    /// <summary>The Design Lab's buttons are told apart by their words, so no language may have one word for two of them.</summary>
    [TestCase("de"), TestCase("es"), TestCase("pt"), TestCase("fr"), TestCase("jp"), TestCase("cn"), TestCase("kr")]
    public void TheButtonsOfTheDesignLabHaveDifferentWords(string folder)
    {
        OwnWords.Tables = (folder == "kr" ? OwnKoreanText.Rows : OwnPhoneText.Languages[folder]).GetValueOrDefault;
        Assert.That(new[] { GameMakerText.Play, GameMakerText.Rate, GameMakerText.Report, GameMakerText.Withdraw, GameMakerText.Hide, GameMakerText.Unhide }, Is.Unique);
        Assert.That(new[] { GameMakerText.Save, GameMakerText.OpenFile, GameMakerText.Run }, Is.Unique);
    }

    /// <summary>An answer's line is one text: the others are not looked up for it.</summary>
    [Test]
    public void ARefusalOfTheDesignLabLooksUpItsOwnLineOnly()
    {
        int asked = 0;
        OwnWords.Tables = _ => { asked++; return "a row"; };
        Assert.That(GameMakerText.For(new UgdReply(UgdSub.Save, (byte)UgdCode.Cubes, [], 0, false, 0, 0)), Is.EqualTo("a row"));
        Assert.That(asked, Is.EqualTo(1));
    }
}
