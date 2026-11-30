using NUnit.Framework;

namespace Ms2.Quest.Tests;

/// <summary>
/// A quest text field that is a localisation marker takes the first later language's real text: an empty field of a language
/// in between is no text (stringtable.cpp:1102 keeps no empty row), so it does not end the search with "".
/// </summary>
public class QuestTextMarkerTests
{
    [Test]
    public void AnEmptyFieldOfALaterLanguageLeavesTheMarkerForTheNextOne()
    {
        var first = new QuestDescription { Name = "QUESTDESCRIPTION_1_NAME", Desc = "QUESTDESCRIPTION_1_DESC", Manual = new[] { "QUESTDESCRIPTION_1_MANUAL" } };
        var empty = new QuestDescription { Name = "", Desc = "", Manual = System.Array.Empty<string>() };
        var real = new QuestDescription { Name = "name", Desc = "desc", Manual = new[] { "line" } };
        first.FillMarkers(empty);
        first.FillMarkers(real);
        first.ClearMarkers();
        Assert.That(first.Name, Is.EqualTo("name"));
        Assert.That(first.Desc, Is.EqualTo("desc"));
        Assert.That(first.Manual, Is.EqualTo(new[] { "line" }));
    }

    [Test]
    public void AMarkerNoLanguageHasTextForIsEmpty()
    {
        var first = new QuestDescription { Name = "QUESTDESCRIPTION_1_NAME", Manual = new[] { "QUESTDESCRIPTION_1_MANUAL" } };
        first.FillMarkers(new QuestDescription { Name = "QUESTDESCRIPTION_1_NAME:[F]Feature01" });
        first.ClearMarkers();
        Assert.That(first.Name, Is.EqualTo(""));
        Assert.That(first.Manual, Is.Empty);
    }
}
