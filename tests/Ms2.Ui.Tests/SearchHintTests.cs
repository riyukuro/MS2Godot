using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

[NonParallelizable]   // the language is one for the program
public class SearchHintTests
{
    [TearDown]
    public void English() => OwnWords.Tables = null;

    [Test]
    public void ASentenceTooSmallToReadGivesWayToOneWord()
    {
        OwnWords.Tables = OwnPhoneText.Languages["es"].GetValueOrDefault;
        Assert.That(SearchHint.For("a sentence", 60, 60), Is.EqualTo("a sentence"));
        Assert.That(SearchHint.For("a sentence", 80, 60), Is.EqualTo("a sentence"), "a little smaller");
        Assert.That(SearchHint.For("a sentence", 120, 60), Is.EqualTo("Buscar"));
        Assert.That(SearchHint.For(null, 0, 60), Is.EqualTo("Buscar"), "the game has none");
    }
}
