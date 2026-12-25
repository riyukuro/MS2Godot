using System.Collections.Generic;
using System.Reflection;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The text files were written from the lists that stood in the code: every key and every text is the same, both ways.</summary>
public class OwnTextListsTests
{
    [Test]
    public void TheFilesHaveEveryTextOfTheLists()
    {
        var english = (IReadOnlyDictionary<string, string>)typeof(GameStrings).GetField("OwnFlashTextList", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null);
        Assert.That(OwnTexts.English, Is.EqualTo(english), "en");
        Assert.That(OwnTexts.Of("kr"), Is.EqualTo(OwnKoreanText.Rows), "kr");
        Assert.That(OwnPhoneText.Languages, Has.Count.EqualTo(6));
        foreach (var (folder, rows) in OwnPhoneText.Languages) Assert.That(OwnTexts.Of(folder), Is.EqualTo(rows), folder);
    }
}
