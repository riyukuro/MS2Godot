using System.Linq;
using Ms2.Formats.World;
using Ms2.Ui.Accessibility;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The choices of the options window that stand beside the windows and not in the option pages: a choice with a word in it has a row
/// in every language, as the pages' own ones have (OwnWordsTests).</summary>
public class OwnWordsChoiceTests
{
    [Test]
    public void TheChoicesOfTheAccessibilityPageHaveTheirRows()
    {
        var labels = TextSizePolicy.Choices.Concat(TtsSpeaker.RateChoices).Select(c => c.Label).Where(l => l.Contains(' ')).ToList();
        Assert.That(labels, Has.Count.GreaterThanOrEqualTo(2));
        Assert.That(labels.Where(l => !OwnWords.Has(l)), Is.Empty, "each needs a row in OwnWordsText and in every Own<Language>Text");
    }
}
